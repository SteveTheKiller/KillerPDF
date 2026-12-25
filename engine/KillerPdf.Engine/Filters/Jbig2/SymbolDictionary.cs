// Derived from Apache PDFBox JBIG2 ImageIO Plugin and its C# port.
// Modified for the KillerPDF engine.

namespace KillerPdf.Engine.Filters.Jbig2
{
    using System;
    using System.Collections.Generic;
    
    /// <summary>
    /// This class represents the data of segment type "Symbol dictionary". Parsing is described in
    /// 7.4.2.1.1 - 7.4.1.1.5 and decoding procedure is described in 6.5.
    /// </summary>
    internal sealed class SymbolDictionary : IJbigDictionary
    {
        private readonly SubInputStream subInputStream;

        // Symbol dictionary flags, 7.4.2.1.1
        private short sdrTemplate;
        private byte sdTemplate;
        private bool isCodingContextRetained;
        private bool isCodingContextUsed;
        private short sdHuffAggInstanceSelection;
        private short sdHuffBMSizeSelection;
        private short sdHuffDecodeWidthSelection;
        private short sdHuffDecodeHeightSelection;
        private bool useRefinementAggregation;
        private bool isHuffmanEncoded;

        // Symbol dictionary AT flags, 7.4.2.1.2
        private short[] sdATX = [];
        private short[] sdATY = [];

        // Symbol dictionary refinement AT flags, 7.4.2.1.3
        private short[] sdrATX = [];
        private short[] sdrATY = [];

        // Number of exported symbols, 7.4.2.1.4
        private int amountOfExportSymbolss;

        // Number of new symbols, 7.4.2.1.5
        private int amountOfNewSymbols;

        // Further parameters
        private readonly SegmentHeader segmentHeader;
        private int amountOfImportedSymbolss;
        private readonly List<Jbig2Bitmap> importSymbols = [];
        private int amountOfDecodedSymbols;

        // The pixels of the symbols begun after the coded data ended
        private long madeUpPixels;
        private Jbig2Bitmap[] newSymbols = [];

        // User-supplied tables
        private HuffmanTable? dhTable;
        private HuffmanTable? dwTable;
        private HuffmanTable? bmSizeTable;
        private HuffmanTable? aggInstTable;

        // Return value of that segment
        private List<Jbig2Bitmap>? exportSymbols;

        // The imported symbols, and after them the new ones as they are decoded, 6.5.8.2.4
        private readonly List<Jbig2Bitmap> sbSymbols = [];

        // Only set where they are used: a Huffman coded dictionary has no arithmetic decoder, for example
        private ArithmeticDecoder? arithmeticDecoder;
        private ArithmeticIntegerDecoder? iDecoder;

        private TextRegion? textRegion;
        private GenericRegion? genericRegion;
        private GenericRefinementRegion? genericRefinementRegion;
        private CX? cx;

        private CX? cxIADH;
        private CX? cxIADW;
        private CX? cxIAAI;
        private CX? cxIAEX;
        private CX? cxIARDX;
        private CX? cxIARDY;
        private CX? cxIADT;

        internal CX? cxIAID;
        private int sbSymCodeLen;
        private SymbolDictionary? lastSymbolDictionary;

        public SymbolDictionary(SubInputStream subInputStream, SegmentHeader segmentHeader)
        {
            this.subInputStream = subInputStream;
            this.segmentHeader = segmentHeader;
            ParseHeader();
        }

        private void ParseHeader()
        {
            ReadRegionFlags();
            SetAtPixels();
            SetRefinementAtPixels();
            ReadAmountOfExportedSymbols();
            ReadAmountOfNewSymbols();
            RetrieveImportSymbols();
            sbSymbols.AddRange(importSymbols);

            bool isContextAvailable = false;
            SegmentHeader[] rtSegments = segmentHeader.RtSegments;
            for (int i = rtSegments.Length - 1; i >= 0; i--)
            {
                if (rtSegments[i].SegmentType == 0)
                {
                    lastSymbolDictionary = (SymbolDictionary)rtSegments[i].GetSegmentData();
                    if (isCodingContextUsed && lastSymbolDictionary.isCodingContextRetained)
                    {
                        ValidateContextValues(lastSymbolDictionary);
                        isContextAvailable = true;
                    }
                    break;
                }
            }

            if (isCodingContextUsed && !isContextAvailable)
            {
                throw new InvalidOperationException(lastSymbolDictionary is null
                    ? "Coding context reuse requested without a referred symbol dictionary."
                    : "Coding context reuse requested from a dictionary that did not retain it.");
            }

            CheckInput();
        }

        private void ReadRegionFlags()
        {
            // Bit 13-15
            subInputStream.ReadBits(3); // Dirty read... reserved bits must be 0

            // Bit 12
            sdrTemplate = (short)subInputStream.ReadBit();

            // Bit 10-11
            sdTemplate = (byte)(subInputStream.ReadBits(2) & 0xf);

            // Bit 9
            if (subInputStream.ReadBit() == 1)
            {
                isCodingContextRetained = true;
            }

            // Bit 8
            if (subInputStream.ReadBit() == 1)
            {
                isCodingContextUsed = true;
            }

            // Bit 7
            sdHuffAggInstanceSelection = (short)subInputStream.ReadBit();

            // Bit 6
            sdHuffBMSizeSelection = (short)subInputStream.ReadBit();

            // Bit 4-5
            sdHuffDecodeWidthSelection = (short)(subInputStream.ReadBits(2) & 0xf);

            // Bit 2-3
            sdHuffDecodeHeightSelection = (short)(subInputStream.ReadBits(2) & 0xf);

            // Bit 1
            if (subInputStream.ReadBit() == 1)
            {
                useRefinementAggregation = true;
            }

            // Bit 0
            if (subInputStream.ReadBit() == 1)
            {
                isHuffmanEncoded = true;
            }
        }

        private void SetAtPixels()
        {
            if (isHuffmanEncoded)
            {
                return;
            }

            ReadAtPixels(sdTemplate == 0 ? 4 : 1);
        }

        private void SetRefinementAtPixels()
        {
            if (useRefinementAggregation && sdrTemplate == 0)
            {
                ReadRefinementAtPixels(2);
            }
        }

        private void ReadAtPixels(int amountOfPixels)
        {
            sdATX = new short[amountOfPixels];
            sdATY = new short[amountOfPixels];

            for (int i = 0; i < amountOfPixels; i++)
            {
                sdATX[i] = (sbyte)subInputStream.ReadByte();
                sdATY[i] = (sbyte)subInputStream.ReadByte();
            }
        }

        private void ReadRefinementAtPixels(int amountOfAtPixels)
        {
            sdrATX = new short[amountOfAtPixels];
            sdrATY = new short[amountOfAtPixels];

            for (int i = 0; i < amountOfAtPixels; i++)
            {
                sdrATX[i] = (sbyte)subInputStream.ReadByte();
                sdrATY[i] = (sbyte)subInputStream.ReadByte();
            }
        }

        private void ReadAmountOfExportedSymbols()
        {
            amountOfExportSymbolss = (int)subInputStream.ReadBits(32);
        }

        private void ReadAmountOfNewSymbols()
        {
            amountOfNewSymbols = (int)subInputStream.ReadBits(32);
        }

        private static CX AdoptRetainedCodingContexts(SymbolDictionary? sd)
        {
            return (sd?.cx ?? throw new Jbig2Exception("The JBIG2 symbol dictionary to continue from kept no coding contexts.")).Copy();
        }

        private void ValidateContextValues(SymbolDictionary sd)
        {
            if (isHuffmanEncoded != sd.isHuffmanEncoded
                || useRefinementAggregation != sd.useRefinementAggregation
                || sdTemplate != sd.sdTemplate
                || sdrTemplate != sd.sdrTemplate
                || !ArraysEqual(sdATX, sd.sdATX)
                || !ArraysEqual(sdATY, sd.sdATY)
                || !ArraysEqual(sdrATX, sd.sdrATX)
                || !ArraysEqual(sdrATY, sd.sdrATY))
            {
                throw new InvalidOperationException("Reused JBIG2 symbol dictionary contexts have incompatible settings.");
            }
        }

        private static bool ArraysEqual(short[] left, short[] right)
        {
            if (ReferenceEquals(left, right))
            {
                return true;
            }

            if (left.Length != right.Length)
            {
                return false;
            }

            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] != right[i])
                {
                    return false;
                }
            }

            return true;
        }

        private void CheckInput()
        {
            if (isHuffmanEncoded)
            {
                sdTemplate = 0;

                if (!useRefinementAggregation)
                {
                    if (isCodingContextRetained)
                    {
                        isCodingContextRetained = false;
                    }

                    if (isCodingContextUsed)
                    {
                        isCodingContextUsed = false;
                    }
                }
            }
            else
            {
                sdHuffBMSizeSelection = 0;
                sdHuffDecodeWidthSelection = 0;
                sdHuffDecodeHeightSelection = 0;
            }

            if (!useRefinementAggregation)
            {
                sdrTemplate = 0;
            }

            if (!isHuffmanEncoded || !useRefinementAggregation)
            {
                sdHuffAggInstanceSelection = 0;
            }
        }

        /// <summary>
        /// 6.5.5 Decoding the symbol dictionary.
        /// </summary>
        /// <returns>List of decoded symbol bitmaps.</returns>
        public List<Jbig2Bitmap> GetDictionary()
        {
            if (exportSymbols is null)
            {
                if (useRefinementAggregation)
                {
                    sbSymCodeLen = GetSbSymCodeLen();
                }

                if (!isHuffmanEncoded || useRefinementAggregation)
                {
                    if (isCodingContextUsed)
                    {
                        cx = AdoptRetainedCodingContexts(lastSymbolDictionary);
                    }
                    else
                    {
                        cx = new CX(65536, 1);
                    }
                }

                if (!isHuffmanEncoded)
                {
                    SetCodingStatistics();
                }

                // 6.5.5 1)
                Jbig2Bitmap.ReserveAuxiliary(32L + (long)amountOfNewSymbols * IntPtr.Size);
                newSymbols = new Jbig2Bitmap[amountOfNewSymbols];

                // 6.5.5 2)
                int[] newSymbolsWidths = [];
                if (isHuffmanEncoded && !useRefinementAggregation)
                {
                    Jbig2Bitmap.ReserveAuxiliary(32L + (long)amountOfNewSymbols * sizeof(int));
                    newSymbolsWidths = new int[amountOfNewSymbols];
                }

                // 6.5.5 3)
                int heightClassHeight = 0;
                int emptyHeightClasses = 0;
                amountOfDecodedSymbols = 0;

                // 6.5.5 4 a)
                while (amountOfDecodedSymbols < amountOfNewSymbols)
                {
                    // 6.5.5 4 b)
                    heightClassHeight += (int)DecodeHeightClassDeltaHeight();
                    int symbolWidth = 0;
                    int totalWidth = 0;
                    int heightClassFirstSymbolIndex = amountOfDecodedSymbols;

                    // 6.5.5 4 c)

                    // Repeat until OOB - OOB sends a break;
                    while (true)
                    {
                        // 4 c) i)
                        long differenceWidth = DecodeDifferenceWidth();

                        // If result is OOB (out-of-band), then all the symbols in this height
                        // class has been decoded; proceed to step 4 d). Also exit, if the
                        // expected number of symbols have been decoded.
                        // The latter exit condition guards against pathological cases where
                        // a symbol's DW never contains OOB and thus never terminates.
                        if (differenceWidth == long.MaxValue || amountOfDecodedSymbols >= amountOfNewSymbols)
                        {
                            break;
                        }

                        symbolWidth += (int)differenceWidth;
                        totalWidth += symbolWidth;

                        // 4 c) ii)
                        if (!isHuffmanEncoded || useRefinementAggregation)
                        {
                            StopIfTooLarge(symbolWidth, heightClassHeight);
                            if (!useRefinementAggregation)
                            {
                                // 6.5.8.1 - Direct coded
                                DecodeDirectlyThroughGenericRegion(symbolWidth, heightClassHeight);
                            }
                            else
                            {
                                // 6.5.8.2 - Refinement/Aggregate-coded
                                DecodeAggregate(symbolWidth, heightClassHeight);
                            }
                        }
                        else if (isHuffmanEncoded && !useRefinementAggregation)
                        {
                            // 4 c) iii)
                            newSymbolsWidths[amountOfDecodedSymbols] = symbolWidth;
                        }
                        amountOfDecodedSymbols++;
                    }

                    emptyHeightClasses = amountOfDecodedSymbols == heightClassFirstSymbolIndex ? emptyHeightClasses + 1 : 0;
                    StopIfEndless(emptyHeightClasses);

                    // 6.5.5 4 d)
                    if (isHuffmanEncoded && !useRefinementAggregation)
                    {
                        // 6.5.9
                        long bmSize;
                        if (sdHuffBMSizeSelection == 0)
                        {
                            bmSize = StandardTables.GetTable(1).Decode(subInputStream);
                        }
                        else
                        {
                            bmSize = HuffDecodeBmSize();
                        }

                        subInputStream.SkipBits();

                        Jbig2Bitmap heightClassCollectiveBitmap =
                            DecodeHeightClassCollectiveBitmap(bmSize, heightClassHeight, totalWidth);

                        subInputStream.SkipBits();
                        DecodeHeightClassBitmap(heightClassCollectiveBitmap,
                            heightClassFirstSymbolIndex, heightClassHeight, newSymbolsWidths);
                    }
                }

                // 5)
                // 6.5.10 1) - 5)

                int[] exFlags = GetToExportFlags();

                // 6.5.10 6) - 8)
                exportSymbols = ChooseExportedSymbols(exFlags);
            }

            return exportSymbols;
        }

        private void SetCodingStatistics()
        {
            cxIADT ??= new CX(512, 1);

            cxIADH ??= new CX(512, 1);

            cxIADW ??= new CX(512, 1);

            cxIAAI ??= new CX(512, 1);

            cxIAEX ??= new CX(512, 1);

            if (useRefinementAggregation && cxIAID is null)
            {
                cxIAID = new CX(1 << sbSymCodeLen, 1);
                cxIARDX = new CX(512, 1);
                cxIARDY = new CX(512, 1);
            }

            arithmeticDecoder = new ArithmeticDecoder(subInputStream);
            iDecoder = new ArithmeticIntegerDecoder(arithmeticDecoder);
        }

        /// <summary>Reads one number with the statistics that <see cref="SetCodingStatistics"/> has made ready.</summary>
        private long DecodeInteger(CX? context)
        {
            return iDecoder is not null && context is not null
                ? iDecoder.Decode(context)
                : throw new Jbig2Exception("The JBIG2 symbol dictionary has no arithmetic decoder.");
        }

        private void DecodeHeightClassBitmap(Jbig2Bitmap heightClassCollectiveBitmap,
                int heightClassFirstSymbol, int heightClassHeight, int[] newSymbolsWidths)
        {
            // Each symbol starts where the previous one ended. A running sum keeps this linear;
            // re-adding every earlier width per symbol was quadratic in the class size (BF-E007).
            int startColumn = 0;
            for (int i = heightClassFirstSymbol; i < amountOfDecodedSymbols; i++)
            {
                if (i > heightClassFirstSymbol)
                    startColumn = checked(startColumn + newSymbolsWidths[i - 1]);

                var roi = new Jbig2Rectangle(startColumn, 0, newSymbolsWidths[i], heightClassHeight);
                var symbolBitmap = Jbig2Bitmaps.Extract(roi, heightClassCollectiveBitmap);
                newSymbols[i] = symbolBitmap;
                Jbig2Bitmap.ReserveAuxiliary(2 * IntPtr.Size);
                sbSymbols.Add(symbolBitmap);
            }
        }

        private void DecodeAggregate(int symbolWidth, int heightClassHeight)
        {
            // 6.5.8.2 1)
            // 6.5.8.2.1 - Number of symbol instances in aggregation
            long amountOfRefinementAggregationInstances;
            if (isHuffmanEncoded)
            {
                amountOfRefinementAggregationInstances = HuffDecodeRefAggNInst();
            }
            else
            {
                amountOfRefinementAggregationInstances = DecodeInteger(cxIAAI);
            }

            if (amountOfRefinementAggregationInstances > 1)
            {
                // 6.5.8.2 2)
                DecodeThroughTextRegion(symbolWidth, heightClassHeight,
                        amountOfRefinementAggregationInstances);
            }
            else if (amountOfRefinementAggregationInstances == 1)
            {
                // 6.5.8.2 3) refers to 6.5.8.2.2
                DecodeRefinedSymbol(symbolWidth, heightClassHeight);
            }
        }

        private long HuffDecodeRefAggNInst()
        {
            if (sdHuffAggInstanceSelection == 0)
            {
                return StandardTables.GetTable(1).Decode(subInputStream);
            }

            if (sdHuffAggInstanceSelection == 1)
            {
                if (aggInstTable is null)
                {
                    int aggregationInstanceNumber = 0;

                    if (sdHuffDecodeHeightSelection == 3)
                    {
                        aggregationInstanceNumber++;
                    }
                    if (sdHuffDecodeWidthSelection == 3)
                    {
                        aggregationInstanceNumber++;
                    }
                    if (sdHuffBMSizeSelection == 3)
                    {
                        aggregationInstanceNumber++;
                    }

                    aggInstTable = GetUserTable(aggregationInstanceNumber);
                }
                return aggInstTable.Decode(subInputStream);
            }
            return 0;
        }

        private void DecodeThroughTextRegion(int symbolWidth, int heightClassHeight,
                long amountOfRefinementAggregationInstances)
        {
            if (textRegion is null)
            {
                textRegion = new TextRegion(subInputStream);

                textRegion.SetContexts(cx, // default context
                        new CX(512, 1), // IADT
                        new CX(512, 1), // IAFS
                        new CX(512, 1), // IADS
                        new CX(512, 1), // IAIT
                        cxIAID, // IAID
                        new CX(512, 1), // IARDW
                        new CX(512, 1), // IARDH
                        new CX(512, 1), // IARDX
                        new CX(512, 1) // IARDY
                );
            }

            // 6.5.8.2 2) Parameters set according to Table 17, page 36
            textRegion.SetParameters(arithmeticDecoder, iDecoder, isHuffmanEncoded, true, symbolWidth,
                    heightClassHeight, amountOfRefinementAggregationInstances, 1,
                    amountOfImportedSymbolss + amountOfDecodedSymbols, 0, 0, 0, 1, 0, 0, 0,
                    0, 0, 0, 0, 0, 0, sdrTemplate, sdrATX, sdrATY, sbSymbols, sbSymCodeLen);

            AddSymbol(textRegion);
        }

        private void DecodeRefinedSymbol(int symbolWidth, int heightClassHeight)
        {
            int id;
            int rdx;
            int rdy;
            long symInRefSize = 0;
            long streamPosition0 = 0;
            if (isHuffmanEncoded)
            {
                // 2) - 4)
                id = (int)subInputStream.ReadBits(sbSymCodeLen);
                rdx = (int)StandardTables.GetTable(15).Decode(subInputStream);
                rdy = (int)StandardTables.GetTable(15).Decode(subInputStream);

                // 5) a)
                symInRefSize = StandardTables.GetTable(1).Decode(subInputStream);

                // 5) b) - Skip over remaining bits
                subInputStream.SkipBits();
                streamPosition0 = subInputStream.Position;
            }
            else
            {
                // 2) - 4)
                id = iDecoder is not null && cxIAID is not null
                    ? iDecoder.DecodeIAID(cxIAID, sbSymCodeLen)
                    : throw new Jbig2Exception("The JBIG2 symbol dictionary has no arithmetic decoder.");
                rdx = (int)DecodeInteger(cxIARDX);
                rdy = (int)DecodeInteger(cxIARDY);
            }

            // 6)
            Jbig2Bitmap ibo = sbSymbols[id];
            DecodeNewSymbols(symbolWidth, heightClassHeight, ibo, rdx, rdy);

            // 7)
            if (isHuffmanEncoded)
            {
                if (subInputStream.Position > streamPosition0 + symInRefSize)
                {
                    throw new InvalidOperationException(
                        $"Refinement bitmap bytes expected: {symInRefSize}, bytes read: {subInputStream.Position - streamPosition0}.");
                }

                subInputStream.Seek(streamPosition0 + symInRefSize);
            }
        }

        private void DecodeNewSymbols(int symWidth, int hcHeight, Jbig2Bitmap ibo, int rdx, int rdy)
        {
            if (genericRefinementRegion is null)
            {
                genericRefinementRegion = new GenericRefinementRegion(subInputStream);

                arithmeticDecoder ??= new ArithmeticDecoder(subInputStream);

                cx ??= new CX(65536, 1);
            }

            // Parameters as shown in Table 18, page 36
            genericRefinementRegion.SetParameters(cx, arithmeticDecoder, sdrTemplate, symWidth,
                    hcHeight, ibo, rdx, rdy, false, sdrATX, sdrATY);

            AddSymbol(genericRefinementRegion);
        }

        private void DecodeDirectlyThroughGenericRegion(int symWidth, int hcHeight)
        {
            genericRegion ??= new GenericRegion(subInputStream);

            // Parameters set according to Table 16, page 35
            genericRegion.SetParameters(false, sdTemplate, false, false, sdATX, sdATY, symWidth,
                    hcHeight, cx, arithmeticDecoder);

            AddSymbol(genericRegion);
        }

        private void AddSymbol(IRegion region)
        {
            Jbig2Bitmap symbol = region.GetRegionBitmap();
            newSymbols[amountOfDecodedSymbols] = symbol;
            Jbig2Bitmap.ReserveAuxiliary(2 * IntPtr.Size);
            sbSymbols.Add(symbol);
        }

        private long DecodeDifferenceWidth()
        {
            if (isHuffmanEncoded)
            {
                switch (sdHuffDecodeWidthSelection)
                {
                    case 0:
                        return StandardTables.GetTable(2).Decode(subInputStream);

                    case 1:
                        return StandardTables.GetTable(3).Decode(subInputStream);

                    case 3:
                        if (dwTable is null)
                        {
                            int dwNr = 0;

                            if (sdHuffDecodeHeightSelection == 3)
                            {
                                dwNr++;
                            }
                            dwTable = GetUserTable(dwNr);
                        }

                        return dwTable.Decode(subInputStream);
                }
            }
            else
            {
                return DecodeInteger(cxIADW);
            }
            return 0;
        }

        private long DecodeHeightClassDeltaHeight()
        {
            if (isHuffmanEncoded)
            {
                return DecodeHeightClassDeltaHeightWithHuffman();
            }
            else
            {
                return DecodeInteger(cxIADH);
            }
        }


        /// <summary>
        /// 6.5.6 if isHuffmanEncoded,
        /// </summary>
        /// <returns>Result of decoding HCDH</returns>
        private long DecodeHeightClassDeltaHeightWithHuffman()
        {
            switch (sdHuffDecodeHeightSelection)
            {
                case 0:
                    return StandardTables.GetTable(4).Decode(subInputStream);

                case 1:
                    return StandardTables.GetTable(5).Decode(subInputStream);

                case 3:
                    dhTable ??= GetUserTable(0);
                    return dhTable.Decode(subInputStream);
            }

            return 0;
        }

        private Jbig2Bitmap DecodeHeightClassCollectiveBitmap(long bmSize,
                int heightClassHeight, int totalWidth)
        {
            if (bmSize == 0)
            {
                Jbig2Bitmap heightClassCollectiveBitmap = new(totalWidth, heightClassHeight);

                for (int i = 0; i < heightClassCollectiveBitmap.ByteArray.Length; i++)
                {
                    heightClassCollectiveBitmap.SetByte(i, subInputStream.ReadByte());
                }

                return heightClassCollectiveBitmap;
            }
            else
            {
                genericRegion ??= new GenericRegion(subInputStream);

                genericRegion.SetParameters(true, subInputStream.Position, bmSize,
                        heightClassHeight, totalWidth);

                return genericRegion.GetRegionBitmap();
            }
        }

        private List<Jbig2Bitmap> ChooseExportedSymbols(int[] toExportFlags)
        {
            Jbig2Bitmap.ReserveAuxiliary(64L + (long)amountOfExportSymbolss * IntPtr.Size);
            var chosen = new List<Jbig2Bitmap>(amountOfExportSymbolss);

            for (int i = 0; i < amountOfImportedSymbolss + amountOfNewSymbols; i++)
            {
                if (toExportFlags[i] == 1)
                {
                    if (i < amountOfImportedSymbolss)
                    {
                        chosen.Add(importSymbols[i]);
                    }
                    else
                    {
                        chosen.Add(newSymbols[i - amountOfImportedSymbolss]);
                    }
                }
            }

            return chosen;
        }

        /// <summary>
        /// Arithmetic coded data never runs out, so a damaged dictionary can go on in steps that bring no symbol. One such
        /// step after another is pointless in a real file, and this many of them in a row are never going to end.
        /// </summary>
        private static void StopIfEndless(int emptyStepsInARow)
        {
            if (emptyStepsInARow > 1000)
            {
                throw new Jbig2Exception("The JBIG2 symbol dictionary never reaches its last symbol.");
            }
        }

        /// <summary>
        /// A damaged dictionary can name symbols of many million pixels, and making them up took up to half a minute before the
        /// memory limit refused the picture. A scan can hold its whole page as one symbol, so a large one isn't wrong by
        /// itself. But a real dictionary has no large symbol left when its coded data has ended.
        /// </summary>
        private void StopIfTooLarge(int width, int height)
        {
            long pixels = (long)width * height;
            if (arithmeticDecoder is { DataEnded: true }) madeUpPixels += pixels;
            if (madeUpPixels > 1_000_000 || pixels > Jbig2Bitmap.LargestPart)
            {
                throw new Jbig2Exception("The JBIG2 symbol dictionary has symbols larger than a picture can use.");
            }
        }

        private int[] GetToExportFlags()
        {
            int currentExportFlag = 0;
            Jbig2Bitmap.ReserveAuxiliary(32L + ((long)amountOfImportedSymbolss + amountOfNewSymbols) * sizeof(int));
            int[] exportFlags = new int[amountOfImportedSymbolss + amountOfNewSymbols];

            int emptyRuns = 0;
            long exRunLength;
            for (int exportIndex = 0; exportIndex < amountOfImportedSymbolss
                    + amountOfNewSymbols; exportIndex += (int)exRunLength)
            {
                if (isHuffmanEncoded)
                {
                    exRunLength = StandardTables.GetTable(1).Decode(subInputStream);
                }
                else
                {
                    exRunLength = DecodeInteger(cxIAEX);
                }

                if (exRunLength == 0)
                {
                    StopIfEndless(++emptyRuns);
                }
                else
                {
                    emptyRuns = 0;
                    if (exRunLength < 0 || exRunLength > exportFlags.Length - exportIndex)
                    {
                        throw new InvalidOperationException("JBIG2 symbol export flags exceed the dictionary symbol count.");
                    }

                    for (int index = exportIndex; index < exportIndex + (int)exRunLength; index++)
                    {
                        exportFlags[index] = currentExportFlag;
                    }
                }

                currentExportFlag = currentExportFlag == 0 ? 1 : 0;
            }

            return exportFlags;
        }

        private long HuffDecodeBmSize()
        {
            if (bmSizeTable is null)
            {
                int bmNr = 0;

                if (sdHuffDecodeHeightSelection == 3)
                {
                    bmNr++;
                }

                if (sdHuffDecodeWidthSelection == 3)
                {
                    bmNr++;
                }

                bmSizeTable = GetUserTable(bmNr);
            }
            return bmSizeTable.Decode(subInputStream);
        }

        /// <summary>
        /// 6.5.8.2.3 - Setting SBSYMCODES and SBSYMCODELEN
        /// </summary>
        /// <returns>Result of computing SBSYMCODELEN</returns>
        private int GetSbSymCodeLen()
        {
            if (isHuffmanEncoded)
            {
                return Math.Max(
                        (int)Math.Ceiling(
                                Math.Log(amountOfImportedSymbolss + amountOfNewSymbols) / Math.Log(2)),
                        1);
            }
            return (int)Math.Ceiling(Math.Log(amountOfImportedSymbolss + amountOfNewSymbols) / Math.Log(2));
        }


        /// <summary>
        /// Concatenates symbols from all referred-to segments.
        /// </summary>
        private void RetrieveImportSymbols()
        {
            foreach (SegmentHeader referredToSegmentHeader in segmentHeader.RtSegments)
            {
                if (referredToSegmentHeader.SegmentType == 0)
                {
                    var sd = (SymbolDictionary)referredToSegmentHeader.GetSegmentData();
                    var imported = sd.GetDictionary();
                    Jbig2Bitmap.ReserveAuxiliary(64L + (long)imported.Count * IntPtr.Size * 4);
                    importSymbols.AddRange(imported);
                    amountOfImportedSymbolss += sd.amountOfExportSymbolss;
                }
            }
        }

        private EncodedTable GetUserTable(int tablePosition)
        {
            int tableCounter = 0;

            foreach (SegmentHeader referredToSegmentHeader in segmentHeader.RtSegments)
            {
                if (referredToSegmentHeader.SegmentType == 53)
                {
                    if (tableCounter == tablePosition)
                    {
                        Table t = (Table)referredToSegmentHeader.GetSegmentData();
                        return new EncodedTable(t);
                    }

                    tableCounter++;
                }
            }
            throw new Jbig2Exception("The JBIG2 symbol dictionary uses a Huffman table that the file does not have.");
        }
    }
}
