using System.Text;
using Avalonia.Controls;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Filters;
using KillerPdf.Engine.Objects;
using KillerPdf.Engine.Signing;
using KillerPdf.Engine.Writing;
using Xunit;

namespace KillerPDF.Screens.Tests
{
    /// <summary>What is deleted or changed on the phone must be gone from the file it saves, also from a file
    /// opened with a password. Until then Undo brings it back.</summary>
    public sealed class RemovedContentTests
    {
        private const string Old = "GONEMARKER";

        public static TheoryData<string, bool> Edits
        {
            get
            {
                var data = new TheoryData<string, bool>();
                foreach (string kind in new[] { "attachment", "field", "field value", "bookmark", "comment", "comment text", "page" })
                    foreach (bool locked in new[] { false, true }) data.Add(kind, locked);
                return data;
            }
        }

        [Theory]
        [MemberData(nameof(Edits))]
        public Task WhatIsTakenOutLeavesTheFile(string kind, bool locked) => Phone.Run(async phone =>
        {
            byte[] source = Source();
            if (locked) source = PdfDocumentEncryptionWriter.EncryptWithPasswords(PdfDocument.Open(source), Fixtures.Locked);
            await Open(phone, source, locked);
            var viewer = phone.App.Viewer!;
            Assert.True(Holds(phone.App.Reading!.File.Document));

            await viewer.Change(file => Edit(file, kind));
            await phone.Done();

            var changed = phone.App.Reading.File;
            Assert.Equal(locked, changed.Document.IsEncrypted);
            Assert.False(Holds(changed.Document));
            Assert.Equal(2, Encoding.Latin1.GetString(changed.Bytes).Split("%%EOF").Length);
            Assert.False(phone.Shows(phone.App.Kit.W["Removed_Stays"]));

            viewer.Undo();
            await viewer.Marking;
            await phone.Done();
            Assert.True(Holds(phone.App.Reading.File.Document));

            byte[] Source()
            {
                var words = new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica, 12).MoveText(20, 100).ShowLatin1Text(Old).EndText();
                var document = PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().AddPage(200, 200, kind == "page" ? words : new PdfContentStreamBuilder()).Build());
                var editor = new PdfIncrementalPageEditor(document);
                return kind switch
                {
                    "attachment" => editor.AddAttachment("a.txt", Encoding.ASCII.GetBytes("x " + Old)).Build(),
                    "field" or "field value" => editor.AddTextField(0, "f", 20, 20, 100, 20, Old, defaultValue: "").Build(),
                    "bookmark" or "page" => editor.AddBookmark("kept", 0).AddBookmark(Old, 1).Build(),
                    _ => new PdfIncrementalAnnotationEditor(document).AddTextNote(0, 50, 50, Old).Build(),
                };
            }
        });

        [Fact]
        public Task ASignedFileKeepsItAndThePhoneSaysSo() => Phone.Run(async phone =>
        {
            byte[] signed = PdfDetachedSignatureWriter.Sign(PdfDocument.Open(new PdfIncrementalPageEditor(
                    PdfDocument.Open(new PdfDocumentBuilder().AddBlankPage().Build())).AddBookmark("kept", 0).AddBookmark(Old, 0).Build()),
                _ => [0x30, 0x00], new PdfSignatureOptions { ReservedSignatureSize = 16 });
            await Open(phone, signed, false);

            await phone.App.Viewer!.Change(file => Edit(file, "bookmark"));
            await phone.Done();
            phone.Settle();

            Assert.True(phone.App.Reading!.File.Bytes.AsSpan(0, signed.Length).SequenceEqual(signed));
            Assert.True(phone.Shows(phone.App.Kit.W["Removed_Stays"]));
        });

        private static byte[] Edit(PdfFile file, string kind)
        {
            var editor = new PdfIncrementalPageEditor(file.Document);
            switch (kind)
            {
                case "attachment": return editor.RemoveAttachmentByKey(PdfAttachmentReader.Read(file.Document)[0].AttachmentKey!).Build();
                case "field": return editor.RemoveFormField("f").Build();
                case "field value": return editor.SetTextFieldValue("f", "new").Build();
                case "page": return editor.RemovePage(1).ClearBookmarks().Build();
                case "bookmark": return OutlineEditing.Write(file.Document, [.. PdfBookmarkReader.Read(file.Document).Take(1)]);
                case "comment": return Marks.RemoveComment(file, PdfCommentReader.Read(file.Document)[0]);
                default: return Marks.Comment(file, PdfCommentReader.Read(file.Document)[0], "new");
            }
        }

        private static async Task Open(Phone phone, byte[] bytes, bool locked)
        {
            var disk = new Disk("Old.pdf", bytes, "key-old");
            if (!locked) await phone.Open(disk.Picked);
            else
            {
                phone.Host.Next = disk.Picked;
                phone.Settle();
                phone.Tap(phone.App.Kit.W.Name("TT_Open"));
                for (int i = 0; i < 200 && phone.Named("Password") is not TextBox; i++) { await Task.Delay(25); phone.Settle(); }
                ((TextBox)phone.Named("Password")!).Text = "owner-hunter2";
                phone.Tap(phone.App.Kit.W["Btn_Open"]);
                await phone.Done();
            }
            phone.Settle();
        }

        // Every object the file lists, reachable or not, with its password taken off and its streams unpacked.
        private static bool Holds(PdfDocument document)
        {
            byte[][] forms = [Encoding.ASCII.GetBytes(Old), Encoding.BigEndianUnicode.GetBytes(Old),
                Encoding.ASCII.GetBytes(Convert.ToHexString(Encoding.ASCII.GetBytes(Old)))];
            return document.CrossReferences.Keys.Where(number => number > 0).Any(number => In(document.Resolve(number)));

            bool In(PdfObject value) => value switch
            {
                PdfString text => Has(text.Bytes.Span),
                PdfStream stream => In(stream.Dictionary) || Has(PdfStreamDecoder.Decode(stream)),
                PdfDictionary dictionary => dictionary.Any(entry => In(entry.Value)),
                PdfArray array => array.Any(In),
                _ => false,
            };
            bool Has(ReadOnlySpan<byte> data)
            {
                foreach (byte[] form in forms) if (data.IndexOf(form) >= 0) return true;
                return false;
            }
        }
    }
}
