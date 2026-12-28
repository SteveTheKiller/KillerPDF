<p align="center">
  <a href="https://killerpdf.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="KillerPDF: Free Open-Source PDF Editor for Windows, Linux, and Android">
  </picture></a>
</p>

# KillerPDF 2.0

KillerPDF is a free, open-source PDF editor for Windows, Linux, and Android. Read, annotate, edit, organize, sign, redact and convert documents in one app, locally and without an account. Version 2.0 runs on KillerPDF's own PDF engine for rendering, text extraction, editing and document processing.

<p>
  <a href="docs/readme-sidebar-top.png"><img src="docs/readme-sidebar-top.png" width="53.7%" align="right" alt="The page strip docked across the top of a portrait window with the Greed theme and a text-only toolbar"></a>
  <a href="docs/readme-two-page.png"><img src="docs/readme-two-page.png" width="40%" alt="A six-page guide in Two-Page Continuous view with the Light theme, large toolbar icons and the page strip two columns wide on the right"></a>
  <a href="docs/readme-markup.png"><img src="docs/readme-markup.png" width="40%" alt="A handwritten-style text box added to a page with the Document Tools panel open on the left and toolbar labels beside the icons"></a>
  <a href="docs/readme-compare.png"><img src="docs/readme-compare.png" width="40%" alt="Two versions of a guide compared side by side in the Black theme, with the changed photo outlined in both panes and labels under the toolbar icons"></a>
</p>
<br clear="right">

## What you can do

- Read documents in tabs or split panes, search text, follow bookmarks, and inspect comments, attachments, layers and signatures. Dock the sidebar on any side of the window, put the tabs at the top or the bottom, drag a tab into another KillerPDF window, and bring back your open tabs at launch.
- Read EPUB books and DjVu scans without converting them first, and turn either into a PDF when you want one.
- Add text, drawings, highlights, shapes, stamps, images, measurements and reusable signatures. Edit a page's own text line by line or by paragraph, or change matching text everywhere with Find and Replace. Select, move and resize the pictures in a PDF, or lift part of a scan out with Extract Image.
- Merge files in the order you choose, split, extract, reorder, rotate, crop, resize and straighten pages. Compare two documents side by side with the changes marked.
- Run OCR on scans, review the recognized words, and save searchable copies or convert a scan into real text.
- Export to Word, Excel, PowerPoint, HTML, Markdown, text, JSON, EPUB or page images, and review detected tables before they go to XLSX or CSV. Convert Word and Excel files to PDF.
- Create and fill forms, recognize fields, flatten forms, and exchange form data and comments through FDF or XFDF.
- Redact by area, text search or sensitive-data pattern, verify the result, and save a separate redacted copy.
- Protect copies with passwords or certificate recipients. Sign PDFs with a visible signature you drag into place on the page, certify or lock them, and inspect signature integrity, certificate chains, timestamps and later changes.
- Comment under your user name, another name, or no name at all.
- Check documents with Preflight, including PDF/UA-1 and PDF/UA-2 accessibility checks. Repeat work with guided tasks, macros, watched folders, data merge and the command line.
- View pages color-managed on monitors with a color profile, proof a document against a printer profile, and print with a printer profile.
- Preview PDFs in File Explorer and classic Outlook with an installed copy, with scrolling, zoom and a button that opens the file in KillerPDF.
- Choose from 14 themes and 28 interface languages, including Arabic, Hebrew, Persian and Urdu right to left, customize shortcuts and right-click cards, and scale the whole interface.

Source-text and paragraph editing work on supported layouts and fonts; scanned pages need OCR first. Exported Office files can change layout, so review them before sharing. Signature reports tell failed checks apart from evidence that is unavailable or has not been checked.

## Get KillerPDF

Downloads and the [user guide](https://killerpdf.net/help) are at [killerpdf.net](https://killerpdf.net). Install it, run the portable package, or get it from the Microsoft Store, Chocolatey or WinGet. The [release assets](https://github.com/SteveTheKiller/KillerPDF/releases) include every package and the source archives. KillerPDF needs Windows 10 or later, a 64-bit Linux distribution, or a 64-bit phone or tablet with Android 10 or later. OCR language models download separately from inside the app.

### Linux

The Linux build is a 64-bit app that carries its own .NET runtime. Add the Killer Tools repository once, and KillerPDF installs and updates with the rest of your system.

On Ubuntu and Debian, with apt:

```sh
sudo wget -nv -NP /usr/share/keyrings https://packages.killertools.net/killertools.gpg
sudo wget -nv -NP /etc/apt/sources.list.d https://packages.killertools.net/killertools.sources
sudo apt update
sudo apt install killerpdf
```

On Fedora, with dnf:

```sh
sudo curl -fsSL -o /etc/yum.repos.d/killertools.repo https://packages.killertools.net/killertools.repo
sudo dnf install killerpdf
```

On openSUSE Leap 16 or Tumbleweed, with zypper:

```sh
sudo zypper addrepo -f https://packages.killertools.net/killertools.repo
sudo zypper --gpg-auto-import-keys refresh killertools
sudo zypper install killerpdf
```

You can also download a package from the [latest release](https://github.com/SteveTheKiller/KillerPDF/releases/latest) and install it from the folder you saved it in. Use the .deb on Ubuntu 22.04, Debian 12 and newer with `sudo apt install ./KillerPDF-linux-amd64.deb`, or the .rpm on Fedora with `sudo dnf install ./KillerPDF-linux-x86_64.rpm` and on openSUSE Leap 16 with `sudo zypper install --allow-unsigned-rpm ./KillerPDF-linux-x86_64.rpm`. On any other distribution, unpack the .tar.gz and run `KillerPDF` from its folder, or download the one-file [AppImage](https://github.com/SteveTheKiller/KillerPDF/releases/latest/download/KillerPDF-x86_64.AppImage), make it executable with `chmod +x KillerPDF-x86_64.AppImage` and run it. The AppImage and the .tar.gz need no installing.

The packages put the app in /usr/lib/killerpdf, add a `killerpdf` command and add a menu entry and an icon. They run no scripts when they are installed or removed. Remove one with `sudo apt remove killerpdf`, `sudo dnf remove killerpdf` or `sudo zypper remove killerpdf`.

The Linux build has the same tools, themes, languages, shortcuts and command line as the Windows one. Printing goes through CUPS, scanning through SANE, and OCR uses the Tesseract that comes with every package. Signing uses the certificates Firefox, Chrome and Thunderbird keep, or a smart card. When the desktop's high contrast setting is on, the Black theme stands in for the system's colors, with grain off, and your own theme comes back when it is turned off.

Installed from the Killer Tools repository, KillerPDF updates with the rest of the system. A copy you downloaded checks for a new version on its own: the AppImage downloads it, checks it against the release's signed SHA256SUMS.txt and replaces itself, a .deb or .rpm shows the upgrade command to copy, and a .tar.gz opens the release page.

### Android

Download [KillerPDF.apk](https://github.com/SteveTheKiller/KillerPDF/releases/latest/download/KillerPDF.apk) on the phone and open it. Android asks once to allow installs from the app you downloaded it with. The app doesn't check for updates, so install a newer .apk over the old one.

The Android version opens one PDF at a time and has the same tools as the Windows one except split view, tabs and comparison. The camera scans pages, printing goes through Android's print service, and signing uses a certificate from the phone or a `.pfx` file. Save writes over the file it came from where Android allows it, and Save As makes a copy where it doesn't.

## Build and test

Use Windows and the .NET SDK selected by [global.json](global.json).

```powershell
dotnet restore KillerPDF.csproj
dotnet build KillerPDF.csproj -c Release
dotnet test engine/KillerPdf.Engine.Tests/KillerPdf.Engine.Tests.csproj
dotnet test KillerPDF.Tests/KillerPDF.Tests.csproj
```

A few app tests open WPF windows. Run them on an unlocked desktop and follow the prerequisites in the [UI smoke guide](tests/KillerPDF.UiSmoke/README.md). Build and test one checkout at a time.

- [Application changelog](CHANGELOG.md)
- [Contributing](CONTRIBUTING.md)
- [Engine documentation](engine/README.md)
- [Engine changelog](engine/CHANGELOG.md)
- [Translation guide](TRANSLATING.md)

## License

KillerPDF is licensed under GPLv3. See [LICENSE](LICENSE) and the [corresponding-source archive](https://github.com/SteveTheKiller/KillerPDF/releases/download/v2.0.1/KillerPDF-2.0.1-src.zip). Third-party licenses and notices ship in the application payload.
