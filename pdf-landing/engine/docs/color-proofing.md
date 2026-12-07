# Color and proofing

Render pages in float32 with ICC color management, proof them for a printer, and choose the profile that untagged CMYK assumes.

## Render with float32 precision and color management

`PdfPageRenderer.RenderFrame` and `RenderFrameRegion` render a page into a `PdfRenderedFrame`: tightly packed float32 RGBA with straight alpha and a top-left origin. RGB channels are relative to document white at one, with no implied absolute luminance, and finite values outside zero through one are kept until you convert the frame for output.

```csharp
using KillerPdf.Engine.ColorManagement;
using KillerPdf.Engine.Rendering;

var renderer = new PdfPageRenderer(document);
PdfRenderedFrame frame = renderer.RenderFrame(0, new PdfRenderOptions(1024, 768));

byte[] srgb = frame.ToSrgbBgra32();

PdfColorProfile monitor = PdfColorProfile.Load(File.ReadAllBytes("monitor.icc"));
byte[] display = frame.ToDisplayBgra32(monitor);

Half[] half = frame.ToPremultipliedLinearHalfRgba();
```

A frame converts to sRGB bytes, to bytes in an RGB monitor profile, or to premultiplied linear half-precision values. `ToDisplayBgra32` needs a monitor profile with an actual relative colorimetric reverse transform. Its output channels are monitor device values, not sRGB, so use it only when your application owns monitor conversion.

The float renderer does not approximate. A page that uses a feature it cannot draw with full precision throws `NotSupportedException` instead of returning quantized pixels, so catch that exception and fall back to `PdfPageRenderer.Render` when a bounded BGRA32 image is enough.

Color in float frames follows these rules:

- Untagged DeviceCMYK converts through the render's working CMYK profile. Tagged CMYK, a resource `DefaultCMYK`, and a usable document output intent take priority over it.
- Float frames and printer proofs simulate overprint. A page of unprofiled DeviceCMYK fills and strokes keeps native ink plates for overprint modes 0 and 1, opacity, and proofing. A printer proof of any other overprint page composes its inks, spot plates included, and converts the composed ink. A float render that is not a proof refuses other overprinted paint.

## Proof for a printer

Soft proofing shows how a page looks on a printer by converting each color through the printer's ICC profile. Set `PdfRenderOptions.Proof` and render a float frame.

```csharp
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.ColorManagement;
using KillerPdf.Engine.Rendering;

PdfColorProfile printer = PdfColorProfile.Load(File.ReadAllBytes("printer.icc"));
var settings = new PdfDocumentProofSettings(
    enabled: true,
    printerProfile: printer,
    options: new PdfProofOptions
    {
        RenderingIntent = PdfRenderingIntent.RelativeColorimetric,
        BlackPointCompensation = true,
        SimulatePaper = false,
        SimulateBlack = false
    },
    gamutWarnings: true);

var proofOptions = new PdfRenderOptions(1024, 768) { Proof = settings };
PdfRenderedFrame proof = renderer.RenderFrame(0, proofOptions);
```

`PdfProofOptions` selects the conversion:

- `RenderingIntent` is `Perceptual`, `RelativeColorimetric`, `Saturation`, or `AbsoluteColorimetric`. The default is `RelativeColorimetric`.
- `BlackPointCompensation` defaults to true.
- `SimulatePaper` simulates the printer's paper. It defaults to false.
- `SimulateBlack` preserves the printer's black instead of normalizing it. It defaults to false. With `SimulatePaper` on and `SimulateBlack` off, the proof keeps the paper tint and maps printer black to display black. That is a viewing aid and not an ICC rendering intent.

A proof request that the engine cannot honor throws `NotSupportedException`. The printer profile must be an output (`prtr`) profile with actual colorimetric tables in both directions. The selected intent needs an actual inverse table, not a fallback to another intent. Absolute colorimetric and paper simulation also need a profile with a valid media white point. Proofing is refused when `ForPrinting` is set, and byte rendering does not apply it. EPUB and DjVu frames from `PdfReadSnapshot` accept the same proof settings.

## Warn about out-of-gamut colors

With `gamutWarnings` on, the frame carries a separate `PdfGamutWarningMask` that classifies each pixel as `Inside`, `Boundary`, `Outside`, or `NotEvaluated` without changing the color pixels. A fully transparent pixel is not evaluated.

```csharp
PdfGamutWarningMask? mask = proof.PrinterGamutWarnings;
Console.WriteLine(mask?.WarningPixelCount);

PdfRenderedFrame marked = proof.WithGamutWarningsMarked();
byte[] pixels = marked.ToSrgbBgra32();
```

`WithGamutWarningsMarked` returns a copy with the `Outside` pixels painted flat neutral gray (sRGB 128 of 255). It keeps alpha, every other pixel, and the mask, and it returns the same frame when nothing is outside. The marked copy is for viewing and must not be used as output. The check measures the printer tables' own round-trip error, so a table-based CMYK profile does not warn about colors it can print, and it follows the proof's black-point compensation. `PdfPrinterGamutCheck` classifies individual D50 XYZ colors against a printer profile.

`PdfProofPreset` captures a proof's choices as a named, immutable preset that refers to the profile by its SHA256 content digest. It does not contain the profile. `ToJson` and `FromJson` save and load it, and `ResolveProfile` combines a preset with a profile you load, which must match the digest. `PdfLogicalDocument.Proof` holds the proof settings of a document, and `PdfDocumentProofView.ComparisonOverride` lets one view compare with different settings.

## Choose the working CMYK profile

Untagged DeviceCMYK needs an assumed profile. The engine bundles `CGATS001Compat-v2-micro`, a CC0 profile for CGATS TR 001 (North American web printing). `PdfCmykViewingDefault.LoadProfile` returns an owned copy of it. This is an assumption for viewing and is not a printer profile selection.

```csharp
PdfColorProfile workingCmyk = PdfColorProfile.Load(File.ReadAllBytes("working-cmyk.icc"));
var options = new PdfRenderOptions(1024, 768) { WorkingCmykProfile = workingCmyk };
PdfRenderedFrame frame = renderer.RenderFrame(0, options);

Console.WriteLine(frame.AssumedCmykProfileSha256);
foreach (string note in frame.Diagnostics)
    Console.WriteLine(note);
```

The replacement must be a CMYK profile with a perceptual or relative colorimetric forward table, or the property setter throws. The renderer uses the perceptual table when the profile has one. A frame reports the SHA256 of the profile it assumed in `AssumedCmykProfileSha256`, which is null when the page painted no untagged CMYK, and describes the assumption in `Diagnostics`.

`PdfColorProfile.Load` reads ICC version 2 and 4 input, display, output, and color-space profiles of up to 32 MiB without touching external resources. `GetTransformSelection` reports which table an intent and direction will use, and whether it falls back to another intent. `ToXyz`, `FromXyz`, and `ConvertTo` convert color components through D50 XYZ.

## Know the color limits

HDR output and physical color accuracy are still in progress. The engine does not claim either. A float frame is relative to document white, and its numbers are not measured luminance. `ToPremultipliedLinearHalfRgba` copies a linear frame to half-precision values for a host that presents them. It does not make a render HDR.
