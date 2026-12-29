# KillerPDF Changelog

All notable changes to KillerPDF are documented here.

Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.2] - Unreleased

2.0.2 lets you drag a visible signature into place on the page, certify or lock a PDF when you sign it, and redact tables without turning the page into an image.

### Security

- A PDF made to cause harm can no longer crash KillerPDF or keep a page drawing forever with the color functions in it. A page whose functions ask for too much work shows without what they paint.
- An EPUB, PDF form, Word or Excel file made to cause harm can no longer make KillerPDF hang or crash.
- On Linux, other accounts on the same computer can no longer get at a PDF KillerPDF is working on, such as a protected one while it's optimized, or at the pages of a scan. (Thanks Mitch Ehricke, Anvil Point Security, for this and the entry above)
- On Windows and Linux, editing a line or a paragraph, or replacing text, can no longer push words out from under a redaction mark you haven't applied yet. Text under a mark stays as it is until you remove the mark.
- On Linux, a password box no longer opens an input method's list of characters, where the password could be read. One in Chinese or Japanese is pasted, as on Windows.
- On Windows, an update takes the name of its signer from the same check that proved the signature, instead of reading the file a second time. It also refuses a checksum list that is far too long to be one.
- On Android, Clear all Data also deletes the app's copy of the certificate file you signed with.

### Fixed

- On Windows, setup and in-app updates no longer stop with "The requested installation folder is invalid" because of an extra, missing or changed file in KillerPDF's folder: your files stay and damaged KillerPDF files are replaced (#577). Setup also closes a KillerPDF that got stuck without a window, and says why when it can't install for everyone instead of showing only a number like 1618. After an update, KillerPDF opens again on a computer with both `HTTP_PROXY` and `http_proxy` set.
- What you delete or change in a PDF, such as a page, a comment, a picture, an attachment, a bookmark, a form answer or the author's name, is gone from the file you save, where another program could still read it before. A signed PDF keeps it as long as it keeps its signature, and KillerPDF tells you so.
- Changing a PDF's properties names KillerPDF as its producer, and `--producer` sets another name.
- Saving no longer replaces a file that another program changed while KillerPDF was still working on the save, or that is newer than the open copy when you pick it again in Save As: KillerPDF asks first. The Android app asks too, which it never did. A file that only got a new date, for example from a backup, no longer counts as changed.
- On Windows and Linux, opening a file again after another program changed it shows the new version, in the same tab and at the same page and zoom, instead of the old one. When the file changes while it's open, a bar over the page says so and offers Reload. With unsaved changes, KillerPDF asks first and keeps them unless you choose Reload.
- Editing, moving or replacing text on a page no longer makes the file many times bigger or leaves the old words behind in it, where another program could read them. Deleting pages or comments keeps a compact PDF compact too (#586).
- Extracting, splitting or merging pages of a tagged PDF, such as one saved by Excel, no longer fails because another page has a link in it, and a page you delete no longer stays hidden in the file because of its links (#590).
- Inserting a table of contents works in a tagged PDF, which was refused before, and screen readers read it first. In a PDF/UA-2 document, bookmarks and links that lead to a heading instead of a page open the right page.
- A link you add to a tagged PDF is tagged as a link, so an accessible document stays valid PDF/UA.
- A table of contents prints titles in Central European letters, Cyrillic, Greek, Hebrew, Arabic, Hindi, Chinese, Japanese and Korean, which came out as question marks. If no font on the computer or phone has a character, KillerPDF names it. The page numbers line up at the right margin.
- On Windows and Linux, when a page can't take the line you edited, your text goes on top of the old line instead of being lost.
- On Windows, when KillerPDF is installed both for you and for everyone, uninstalling one copy leaves your settings, and the other copy's shortcuts and file types, alone. When setup or KillerPDF itself removes the second copy, its desktop icon opens the copy that stays instead of disappearing.
- On Windows, uninstalling KillerPDF no longer leaves the program and its folder behind when the last message stays open for a while.
- Opening a PDF always gets you a window, even when a KillerPDF that stopped responding is still running: the file opens in a window of its own, and the footer says so. When KillerPDF gets stuck after you close its last window, it ends by itself (#587).
- Converting a Word or Excel file no longer leaves out Lao, Khmer, and Chinese and Japanese punctuation, or writes Arabic and Hebrew backwards. Arabic letters join, and the marks of Hindi, Thai, Lao and Khmer stand where they belong. If no font on the computer has a character, the app and the `convert-office` command name it.
- An EPUB chapter with an emoji or with Chinese, Japanese or Korean text opens and converts to PDF. Before, one such character put a notice in place of the whole chapter. Emoji show in one color, on Linux only with a font that has them as outlines, such as Symbola. Chapters in Arabic, Hebrew, Hindi or Thai still get the notice.
- PDFs from Aspose.Words, such as Vietnamese Word documents, show their words in their own font instead of wrong letters. A font whose table for searching and copying text can't be read still draws the page (#583).
- Text on a page with a mesh gradient, a kind of shading some drawing programs write, can be read, searched and copied (#585) (Thanks @Claniel)
- A PDF whose layers leave out an optional detail merges, inserts and extracts instead of stopping with a message about `/ViewState`. Merge PDFs lists an open document you haven't saved yet as "Untitled" or under its suggested name, instead of a temporary file's name.
- A PDF opens however deep its pages are nested, instead of being refused past 256 levels, and long color functions draw. A damaged color or gradient no longer leaves the whole page blank: the rest shows, and the footer says in your language that part of the page is missing.
- A damaged black and white scan no longer keeps its page loading for half a minute or forever, or shows one time and stays blank the next. An intact one no longer comes out blank in rare cases, when it was one of several pages KillerPDF read at once just after it started.
- On Linux, a photo saved as a TIFF with JPEG compression becomes a PDF instead of being refused, and a fax saved as a TIFF is no longer garbled in some cases.
- On Windows, the arrow keys keep turning pages after a click on the page, and Page Up and Page Down turn both pages in Two Page view instead of one. Once a menu, a list such as the footer's zoom levels, or a tooltip had opened, KillerPDF acted as if a screen reader was running and moved a reading position in the text instead (#582). With a real screen reader, Page Up and Page Down now turn both pages too.
- Redacting text no longer asks to turn the page into an image because of a plain page background or a table's straight lines, frames and shaded rows, which are cut at the edge of the marked area. When a page still needs an image, the question and the `redact` command name what's in the way, and clearing an area for a stamp on Android asks too instead of failing (#576).
- An intact signature is no longer called "Invalid" because its certificate isn't trusted, was revoked or isn't valid yet. The signatures panel, the report and the command line say which it is.
- On the command line, `document-info`, `search-text` and every other command that reports on a PDF ask for the password when a PDF needs one, and take it with `--password`. Before, they printed unreadable characters as if they were the title or the text.
- Recognize form fields names a field after the words beside it instead of a heading above it, and gives checkboxes next to each other their own names instead of one for both. `recognize-fields --json` says kinds and choices in words too, and whether the fields can be added.
- On the command line, `set-bookmarks` says which part of a bookmark file is wrong, and its help shows the format. `attachments --json` gives an attachment's relationship as a word instead of a number, and `ocr`, `scan-to-text` and `fix-orientation` print each page once, without the text recognition's own notes in between.
- On Android, touching a radio button in a form picks it. Before, nothing happened. In Arabic, Hebrew, Persian and Urdu, a phone on its side no longer has buttons under its camera. A tap that fails, for example because the phone is full, says what went wrong, and a screen reader says which item of a list is chosen.
- On Windows and Linux, KillerPDF still finds a new version when GitHub refuses the check because too many came from the same network. On Windows, the portable version doesn't update while something else is installing to its folder.
- On Linux, the update command KillerPDF shows works on a new Ubuntu, which has no curl, and openSUSE keeps finding the versions after it.
- The file picker no longer downloads pictures that OneDrive keeps online on Windows, and no longer opens an error window over a very thin or very large picture on Linux. On both, phone photos are the right way up.
- On Windows, the file picker lists your pinned folders and drives as soon as it opens. One slow network drive kept the list empty for 8 seconds and then left most of it out. On Linux, folders bookmarked in KDE, network drives wherever they are mounted, and shares opened in the file manager are listed too.
- On Windows and Linux, Enter answers Cancel or No when KillerPDF asks before it deletes or replaces something you can't bring back, such as a macro, a certificate, all your data, or files a batch is about to overwrite. A frame marks that button.
- On Windows and Linux, closing KillerPDF in the Trash Polka theme also ends the copy of it that draws the theme's pictures, instead of leaving it running without a window until it's done.
- Screen readers announce messages such as why a PDF is read-only, and the results in dialogs such as Export table and Guided tasks. On Linux, they also name every control and button and read the page line by line. On Windows and Linux, Tab moves over the lit keys of the keyboard map (F1) and says what each one does, which took a mouse before.
- On Windows, a fast spin of the mouse wheel scrolls pages, lists and dialogs the whole way, instead of losing turns while KillerPDF is busy.
- On Windows and Linux, a window you made larger keeps that size when you close it maximized or minimized. On Linux, the window always fits the screen and comes back from the tray maximized or full screen as it was. On Windows, moving a maximized window with Win+Shift+an arrow key fits it to the monitor it lands on.
- On Linux, menus open beside their buttons in Arabic, Hebrew, Persian and Urdu instead of off the edge of the window, and drop-downs open on the first click. Dragging a box over pages in the page list no longer makes the document jump.
- On Linux, after you change the app size, moving the sidebar, picking another theme and leaving full screen work again, and a second window opens when the sidebar is at the top or bottom. The pictures for Top and Bottom on the sidebar's card are no longer swapped.
- On Linux, picking Black while the desktop asks for high contrast saves it. The default viewer offer no longer mentions Windows Settings, and New Window in the dock icon's menu is in your language.
- Longer messages keep their paragraphs and a visible signature's text its four lines, instead of running together. Small boxes in the signing and print windows no longer cut off the bottom of letters, and the word "Sign" on an empty signature field is large enough to read.
- With a Windows contrast theme, the name of a chosen option in the app's menus takes the contrast text color. It could be nearly invisible in the accent color. On Linux, letters no longer have colored edges.
- On Windows, selected words in a text box can be read in the 98SE theme, where the selection hid them, and stand out more in the other themes. On Linux, they can be read in the dark themes, where the selection was so strong that it hid them. On both, selected words on a page and in a form keep their own color.
- A second click on the theme or language icon, or on the file picker's sort button, closes its menu instead of opening it again. So does a second right-click on the sidebar's icons.
- On Windows and Linux, moving with the keyboard no longer draws a focus frame around the whole page, a list or a table. On Windows, closing About no longer leaves an empty one over the window.
- On Windows and Linux, `--lang-file` loads a translation file that still has texts KillerPDF no longer uses, and says which ones it left out, instead of refusing the whole file. On Linux, KillerPDF starts with that option even when the system can't watch any more files for changes.
- On Linux desktops without transparency effects, menus, tooltips and dialogs no longer have a white box around them. On every Linux desktop, the page area casts its shadow on the footer and the open tab curves out into the page, as on Windows.
- On Linux, icon buttons in windows such as Customize Shortcuts and Comments no longer stand on a gray square.
- The violet shortcut group is lighter in most dark themes, where it was hard to read. The red of delete buttons, errors and a card's X is lighter there too, and darker in Light and 98SE.
- On Windows and Linux, the main button of a dialog is filled with the accent color, buttons that delete something or replace another file are red, and the others, such as Cancel, are solid gray without an outline. Every button stands out from what's behind it and changes under the mouse, in every theme.
- On Windows and Linux, the 98SE theme's window border is even on every side, its footer is lower, and its tabs and window buttons are sharp at every app size. On Linux, its drop-downs, sliders and scroll arrows look like Windows 98's.
- On Windows and Linux, no line runs between the open tab and the page or down through the tab's foot.

### Changed

- In the Hand tool, a click follows links, fills in forms and picks marks, and a double-click copies a word, so it works for reading without changing tools. App Settings chooses whether PDFs open with Select or Hand (#574).
- On Windows and Linux, the file picker, the recent files and the lists of open documents show Killer icons for folders, drives and common file types, drawn in pixels in the 98SE theme. A switch in the theme menu brings back your system's own.
- On Windows and Linux, about 45 icons show better what they do, such as a trash can for Delete Pages, a black box for Redact, a broom for Clean up, and four corners for Full Screen. Right-click cards you arranged yourself keep their places. On Linux, the icons are now the same pictures as on Windows.
- The Light theme's accent colors are highlighter inks. Buttons, switches and selected rows are filled with the ink, headings, the open tab's name and the app's name stand on a marker stroke, and links, icons and small text are dark, so every accent is easy to read. Text boxes and drop-downs are paler than the window around them.
- On Android, the answer that deletes or doesn't save something is a red trash can alone at one side of the card, with the others at the far side, and holding an icon shows its word. In 98SE, menus and questions no longer have a shadow.
- On Windows and Linux, the title bar and the footer grow and shrink with the app size, with everything in them, from the icon and the window's buttons to the version and the resize corner. So does every dialog and tooltip, as far as your screen has room for it. On Windows, letters are sharp again when you go back to 100%. In the 98SE theme, a maximized window shows Windows 98's Restore mark.
- One soft shadow runs around the page and its open tab, and it is lighter in the Light theme.
- The app icon is redrawn as a redacted page in a signed folder. On Windows, PDFs, EPUB books and DjVu documents that open with KillerPDF have new icons of their own. In a picture's menu, Flip Horizontal and Flip Vertical show a picture and its mirror image instead of arrows.
- On Linux, the arrow keys size and move the window after you pick Size or Move in the window's menu (Alt+Space), as on Windows. Before, only the mouse could. On Wayland, moving still takes the mouse.
- On Linux, scrolling follows KDE's wheel setting, and drags start at the distance set on the desktop. The tray menu has pictures, and the KillerPDF name has the same raised lettering as on Windows.
- Film Grain works in the 98SE theme too. It's on the white areas, such as the sidebar and the text boxes, and the gray surfaces stay clean.
- German wording is clearer in several places (#579) (Thanks @Mr-Update)
- The Trash Polka theme's name is translated in Arabic, Hebrew, Hindi, Indonesian, Persian and Urdu, and so are the other theme names in Persian.

### Added

- A visible signature is dragged into place and resized on the page, and shows there as it will look before you sign. A handwritten signature you saved can go inside it, and its text, size and handwriting can be saved as a look for next time (#581).
- Signing can certify a PDF and set what may still change: nothing, filling in forms and signing, or comments as well. A regular signature can lock the document instead, and the command line has `--certify` and `--lock` (#580).
- On Windows and Linux, Customize Toolbar also lists the commands from the Open, Save and OCR menus and a page's right-click menu, such as Scan, Save As, OCR Region and Make Searchable PDF. Put any of them on the toolbar or in the More menu as a button of its own (#588).
- App Settings sets the name on new comments and replies: your user name, another name, or no author at all. On Android, comments have no author until you set a name (#573).
- On Windows and Linux, the sidebar's right-click card has Autohide rail: a collapsed sidebar's icons slide out of the window and come back over the page when the mouse rests at that edge.
- On Windows and Linux, App Settings has an Animations switch. With it off, menus, the sidebar and dialogs appear at once. With it on, dialogs, Find and notices fade in as well, and a tab you close fades out before the others slide over.
- On Android, About links to the privacy policy.

## [2.0.1] - 2026-12-21

2.0.1 fixes updating from inside the app on Windows and brings the Linux build level with it: in-app updates with signed AppImage updates, file manager thumbnails and right-click actions, and smart card signing. A comment now shows when you rest the pointer on it.

### Security

- On Android, a redaction now offers to remove comments, attached files, form data, hidden layers, scripts, links and bookmarks, as on Windows. It saves the result as a new file and warns when a redacted word is still somewhere in it.
- On Linux, working copies a crash left behind, some of them decrypted, are deleted when KillerPDF next starts, as on Windows, instead of waiting for a clean exit.
- On Linux, the AppImage updates itself only when the release's checksum list carries the Killer Tools package key's signature, the key that signs packages.killertools.net, as the Windows app checks its publisher's signature. The signed list names its release, so an older one can't take the AppImage back a version.

### Fixed

- Updating from inside KillerPDF no longer stops with "The requested installation folder is invalid" when a virus scanner is still checking the small test file the app makes in its folder just before the update starts (#577).
- Scrolling over a page on Linux no longer opens an error window (#575).
- On Linux, an AppImage whose update can't take its place reopens as it was and offers the release page, instead of staying closed and leaving the download hidden beside it.
- On Linux, Chinese, Japanese and Korean text in a PDF that doesn't include its font is drawn with the system's own CJK fonts, such as Noto CJK, instead of the page failing to render, and typed text uses the face for its own language.
- On Linux, command line tools treat Report.pdf and report.pdf as the two files they are, so one can be written beside the other.
- Command line tools refuse an output that is one of their inputs under another name, such as a hard link or a path through a folder link, instead of writing over the file they are reading.
- Redacting next to text drawn as outlines, as some PDF printers do with fonts they can't embed, no longer asks to turn the page into an image: letters beside the box are measured by their real shape, and outlined letters inside the box are removed on their own (#576). The command line says "Page 1 requires" for one page.
- `merge` with a single PDF writes a copy of it instead of failing with an internal error.
- On Linux, `--lang-file` loads a translation file for testing, as on Windows, instead of being ignored.
- On Linux, turning film grain off lasts past a restart instead of coming back every time the app opens.
- On Linux, right-clicking a text box, or pressing the Menu key or Shift+F10 in one, opens Cut, Copy, Paste and Select All, as on Windows, instead of the menu of whatever is behind the box.
- On Linux, `killerpdf -- file.pdf` opens the file instead of printing the help.
- On Linux, Ctrl+Shift+X opens Guided tasks and Ctrl+Shift+M opens Macros, instead of doing nothing or cutting a selected picture.
- On Linux, a PDF encrypted for a smart card's certificate opens after you type the card's PIN, and the key never leaves the card. When no certificate can open it, the message no longer mentions a Windows certificate store.
- `protect --recipients` with one certificate says "for 1 certificate holder".
- On Linux, printing without the CUPS commands installed says which package to install, instead of "No printer is available."
- On Linux, Print on both sides works on printers whose driver gives it another name, and on driverless printers.
- On Linux, Page Up and Page Down move a whole spread in Two-Page view, as on Windows.
- On Linux, holding Ctrl+Z, Ctrl+Y, a rotate shortcut or Ctrl+Shift+T no longer repeats it.
- On Linux, F3 with Find closed opens it, as on Windows.
- On Linux, the Menu key or Shift+F10 in the page list opens the thumbnail's card instead of the page menu.
- On Linux, the .deb and .rpm include a `killerpdf` man page with the command line's help.
- On Linux, the tar.gz's menu script also adds the `killerpdf` command to `~/.local/bin`, as the packages add it to `/usr/bin`.
- On Linux, color DjVu photo pages convert to JPEG as on Windows instead of much larger lossless images.
- On Linux, fonts in folders added through fontconfig can be used when saving.
- On Linux, signature checks trust certificate authorities added in Chrome, Firefox or Thunderbird for email or code signing, as Windows trusts its added roots.
- On Linux, a crash during a command line run writes a crash log and names it, as on Windows.
- On Linux, `--sign` help names the NSS store and smart cards instead of the Windows store, and a script can pipe a locked store's password or a card's PIN on standard input.
- On Linux, Open containing folder selects the file in the file manager, as on Windows.
- On Linux, Ctrl with the + or - key zooms on keyboard layouts that put + elsewhere, such as Japanese.
- On Linux, sidebar panel buttons with nothing to show stay in place and dim, as on Windows, instead of disappearing.
- On Linux, the color-managed printing note says CUPS already skips its own color correction, and only asks you to turn off a printer driver's own correction.
- On Linux, the scan window offers paper size, brightness and contrast when the scanner has them, as the Windows scanner window does.
- On Linux, a bookmark title too long for its column in a top or bottom sidebar ends in an ellipsis and scrolls into view while you hover it, as on Windows, instead of running into the next column.
- On Linux, logging out or ending the app with a plain kill asks about unsaved changes, as a Windows logout does, instead of losing them.
- On Linux, Ctrl with the wheel zooms. Shift with the wheel, a wheel tilted sideways and a sideways touchpad swipe move the page across.
- The Find bar moves below a tool's options instead of hiding behind them, and stays whole when the window gets narrower.
- The font bar under a form field moves left to stay whole in a narrow window, instead of losing its italic, strikethrough, underline and color buttons past the edge. In right-to-left languages it opens under the field, not beside it.
- On Linux, the open tab joins the page area without a line or a dark edge, the tab bar and sidebar have the theme's grain, dialogs have round corners, and Trash Polka's artwork shows in every dialog and menu. Text boxes in dialogs center their text, and dim while their option is off.
- On Android, a touch on a link opens it: a web or mail address in its own app, a link to a page in the document. The eraser and the comment list leave links alone.
- On Android, a touch on a signature or initials field lets you choose or draw a signature and puts it in the field.
- Counts say "1 match on 1 page" instead of "1 matches on 1 pages": search results on Windows, Linux and Android, page counts on Android, in every language that makes the difference, and every count the command line prints.
- On Android, messages appear above the page counter instead of covering it.
- On Android, a form's totals update when a field they count changes, as on Windows.
- Protect Document no longer cuts off the left edge of the Passwords and Certificate recipients buttons.

### Changed

- Protect Document puts Passwords and Certificate recipients side by side, with Allow and Save protected copy as below them, so the window is shorter.
- Right-clicking a text box, or pressing the Menu key or Shift+F10 in one, opens a card of Cut, Copy and Paste over Undo, Redo and Select All with their shortcuts, like the app's other menus, instead of a plain list. Password boxes and read-only boxes use it too, and each tile dims while it has nothing to do.
- `killerpdf verify` works on Linux: every package lists its files, and the command names any that changed, went missing or were added.
- On Linux, reading scanned pages works out of the box: every package brings its own Tesseract instead of needing the distribution's.
- On Linux, the file window shows the desktop's own icons for files, folders and disks, and lists disks by their volume names, with an unnamed system disk as Local Disk, as Windows names one.
- The keyboard focus outline is easier to see: an accent ring with a black edge outside and a white edge inside, like Windows 11, crisp on white paper, a dark page and every theme. 98SE keeps its dotted outline. A click hides it, it now shows on Linux too, and the footer makes room for it around the zoom box.

### Added

- Resting the pointer on a commented highlight, or on a comment's note on the page, shows the comment with its author and replies in a tooltip (#573).
- On Linux, older .doc and .xls files convert to PDF through LibreOffice, as Windows converts them through Word or Excel. LibreOffice works out of sight and leaves your own settings alone, and a message names LibreOffice Writer or Calc when it is not installed.
- On Linux, KillerPDF checks for a new version as on Windows. The AppImage downloads it, checks it against the release's SHA256SUMS.txt and swaps itself, a .deb or .rpm shows the upgrade command to copy, and a .tar.gz opens the release page.
- On Linux, right-clicking pictures in Dolphin, Nemo or Caja offers Save as KillerPDF, and right-clicking a PDF offers Print with KillerPDF. The .deb, .rpm and tarball add them without changing which app opens a file. GNOME Files gets the same two entries from a new App Settings switch, "Add to GNOME Files right-click menu", which is off until you turn it on.
- On Linux, GNOME Files, Nemo, Caja and Thunar show the first page of a PDF, EPUB or DjVu book in place of its icon. The new `thumbnail` command draws it, and the .deb and .rpm now install the app in /usr/lib/killerpdf, where the file managers' thumbnail sandbox can reach it. The .tar.gz and AppImage leave thumbnails to the system, since the sandbox can't reach an unpacked copy.
- On Linux, the first start offers once to make KillerPDF the default PDF app, as the Windows installer does. It asks only when the .deb, .rpm or tarball installed its menu entry and another app opens PDFs.
- On Linux, the app's menu entry has a New Window action, and `killerpdf --new-window file.pdf` opens files in a window of their own while KillerPDF is running, as Shift+Enter does in File Explorer. With no file, it opens an empty window.
- On Linux, a `KillerPDF-Data` folder beside the AppImage, or beside the `KillerPDF` file of an unpacked tarball, keeps all settings, signatures, stamps and macros there, as the portable copy does on Windows.
- On Linux, `scan` takes `--source`, `--mode` and `--resolution`, as a scanner's own settings window offers on Windows, and `scan --list` shows the choices each scanner has.
- On Linux, `killerpdf --images-to-pdf` saves pictures as one PDF beside the first, as Save as KillerPDF does on Windows. When it fails, or a `--print --shell` print fails, a desktop notification says why.
- On Linux, the "..." button beside the printer opens the printer's own options, such as resolution or toner saving, as the driver's window does on Windows. What you pick goes with that print job.
- On Linux, pages are shown in the monitor's color profile when the desktop's color settings set one, as on Windows, and change with it right away when it changes or the window moves to another monitor.
- On Linux, the desktop's high contrast setting switches the app to Black without grain while it is on, and your own theme comes back when it is off, without a restart. Nothing is saved.
- Buttons in a form work on Windows, Linux and Android: one that opens a web or mail address, goes to a page or resets the form does so when it is clicked, tapped or pressed with Enter or Space. A reset clears only the fields the button names and can be undone. A button that runs a script, sends or imports form data or starts a program only says that it was not run.

## [2.0.0] - 2026-12-20

2.0.0 brings KillerPDF to Linux and Android, lets you drag a page's own text, and keeps working on damaged PDFs.

### Security

- An update must carry the publisher's whole certificate name, not just part of it, and another account on the PC can no longer hold the install lock to block an install or update.

### Fixed

- A PDF with a damaged object no longer stops page edits, splitting, signing and most other work on it. KillerPDF mends its own copy, asks first when signing, and never does this to a signed, certified or password-protected file.
- Forms that use the same field names merge, and pages with form fields can be duplicated or divided as spreads. A repeated name gets a number, so a second `price` becomes `price_2`, and both keep their values.
- Merging takes a PDF that names the same key twice, and a tagged form keeps its fonts. A PDF that marks its comments, form, tags or layers as empty with `null` works like any other.
- An image watermark from Stamp stays upright in the saved, exported and printed file instead of coming out upside down.
- Text in some reports, such as Audio Precision sequence reports, draws in its own font and copies correctly instead of showing the wrong letters (#572).
- Editing an amount in a right-aligned column keeps it lined up with the rest (#571).
- Editing a page, undo and redo keep your zoom and your place in Continuous view, and the zoom box shows the real zoom. Grid keeps its pages in order, and a redone annotation shows right away.
- Edit page labels and Accessibility review open again. Both have stopped with an error since 1.9.8.
- Insert table of contents prints the right page numbers, and the Outline panel updates right after it or Create bookmarks from headings.
- More pages with a finely patterned frame, such as order confirmations from Amyuni PDF Converter, draw right away instead of staying blank for several seconds (#570).
- Color Correction and Transform keep a scan at its own resolution when no DPI is set, so a gray or black and white copy comes out smaller instead of bigger (#568).
- Closing the original after you save a redacted copy no longer asks to save changes the copy already has (#499).
- `--page N` and `file.pdf#page=N` go to that page every time (#555), and opening a file no longer overwrites the place you left it at.
- Printing several two-sided copies with `--print` starts each copy on a fresh sheet.
- Copying a label on a page that is itself turned gives the text in reading order instead of backwards (#560).
- A saved text field preset keeps its colors instead of turning them black. If you saved more than one preset before this version, set the older ones' colors again.
- Hebrew typed into a form field is no longer drawn backward. In right-to-left languages, arrows point the way they go, the footer's page size reads in the right order, and a tab title too long for its tab shows its beginning.
- Shift+Enter on PDFs in File Explorer opens them in a new window without holding Shift until KillerPDF starts (#513). A very quick tap can still be missed when KillerPDF is installed for one user.
- Split view opens with equal panes and stays sharp when resized, and the title, sidebar and footer follow the document you are in.
- In a comparison, next and previous scroll to the difference, and ending it returns to the page you were on.
- Page thumbnails show highlights the way the page does, and a measurement saved on a turned page has its label upright in other PDF apps.
- Toolbar buttons no longer overlap when the window is slightly too narrow for all of them, and the app icon in title bars no longer sits a pixel low.
- In the 98SE theme, the open tab's name can be read under a dark Windows contrast theme, and a line marks the pane you are in.
- In the Trash Polka theme, a tab you drag and the footer of a window you make taller or shorter line up with the artwork around them.
- Close and Find Text on the toolbar work with EPUB and DjVu books, and a word found in an EPUB is highlighted as one box.
- The file picker ends a long name in "..." in every view instead of cutting it off, keeps names and dates in order in right-to-left languages, and no longer locks a picture it can't preview.
- Picking a language changes every open window, toolbar spacing included, and restoring a session shows which files were moved or deleted.
- Ctrl+Shift+0 puts the app back to 100% size, and the keyboard map stays lit after you change a shortcut.
- A screen reader names the Find box and the fields in Document info.

### Changed

- Right-clicking a link shows its commands as a row of tiles, and tile menus no longer leave blank spots.
- The Black theme sets panes and menus apart from what is behind them, and pointing at a document tab other than the open one gives it a faded gray line. Scroll shadows are softer in the Light theme.

### Added

- KillerPDF runs on Linux as a `.deb`, `.rpm`, `.tar.gz` or AppImage for 64-bit PCs, with the Windows version's tools, themes, languages, shortcuts and command line, except contrast themes and `--verify`. The packages are for Ubuntu 22.04, Debian 12 and later, Fedora and openSUSE Leap 16.
- KillerPDF runs on 64-bit phones and tablets with Android 10 or later. It has the Windows version's tools except split view, tabs and comparison, and scans pages with the camera.
- A page's own text can be moved. Click a line with the Select tool and drag it, or click it again to take the whole paragraph or use the arrow keys. Alt+T picks a line without the mouse (#565).
- A comment can be about a word or a few lines. Select the text, right-click it and choose Comment, and it is highlighted with the comment attached (#573).
- Holding Shift while you draw with the Line tool switches Level for that line, so a level line can slant and a free one can snap (#566).
- Alt+Shift+M minimizes the floating tool menu to its strip and brings it back.

## [1.9.11] - 2026-12-10

1.9.11 opens long documents faster, draws line-heavy pages such as CAD sheets nearly three times faster, keeps the language menu open after a pick, and copies turned schematic labels in reading order. It also fixes a print window crash and scanned pages that came out blank after redaction.

### Fixed

- The language menu shows Brazil's flag for Português (Brasil) instead of Portugal's.
- A window snapped to half or a quarter of the screen keeps its 1px edge on Windows 11, and one snapped to the whole screen drops it like a maximized one.
- Copying a label turned 90 degrees, such as a schematic net name whose letters are placed one by one, gives the text in reading order with its underscores instead of backwards (#560).
- Right-click menus in Arabic, Hebrew, Persian and Urdu open 5px from the pointer instead of about 40px to its left, and a menu that flips at a screen edge keeps the same gap.
- The print window no longer crashes when Fit to page turns a landscape page to fill portrait paper, or the reverse (#563).
- Redacting a scan from a scanner that marks the end of every line in its fax-compressed image keeps the scan around the black boxes. Redaction couldn't read those lines, turned the page into an image and left it blank (#499). A picture that still can't be read, or a gradient that can't be drawn, now brings up a warning naming its pages before the file changes, and you can continue or cancel. The command line saves nothing in that case unless you add `--allow-missing`.

### Changed

- Long documents open faster: a 100,000-page file opens in less than half the time, each page thumbnail no longer rereads the whole document's page list, and a page's render size is worked out when the page is drawn instead of for every page at open.
- Pages made of many separate lines, such as CAD drawings, draw across several cores: a 300,000-line A0 sheet at 150 DPI takes about 0.9 seconds instead of 2.4, with identical pixels. Large pages also use up to three quarters of the processor's threads, at most 12, instead of at most 4. On one core, the same sheet under a soft-edged clip takes about 5.6 seconds instead of 8.8, because the clip is applied only to the pixels each line covers.
- The language menu stays open after you pick a language, and a pick that changes the reading direction turns the menu and moves it beside the rail.
- With the toolbar hidden, the title bar's card of toolbar commands is called Tools and lays them out five across, so it's seven rows tall instead of twelve.

## [1.9.10] - 2026-12-08

1.9.10 adds six languages, Arabic, Hebrew, Persian and Urdu with a right-to-left interface, plus Hindi and Indonesian, for 28 in all. It also fixes printers that dropped jobs, along with some files that wouldn't open or edit.

### Fixed

- Print jobs send each page as an opaque image instead of one with a transparency channel, which some printer apps, such as Canon's print helper on the Windows IPP Class Driver, crashed on while Windows showed the job as printed. Jobs come out smaller as well.
- A page that draws a thin frame or outline with a fine repeating pattern, such as order confirmations from Amyuni PDF Converter, opens instead of failing with "A tiling pattern requires too many cells". Only the pattern cells along the frame are drawn now, and a page truly filled with too many cells is still refused (#558).
- Crop, Rotate, page edits and the other changes made in place work on a file whose catalog names the same setting twice, such as /PageMode. 1.9.9 repaired a duplicate key in the trailer but not one deeper in the file, so those edits failed with "duplicate key" (#559).
- Remove Content in Area fills the cleared area with the color around it, in the preview and on the page, so a page with a colored background no longer gets a white box. An edge with no single color still clears to white. When a page would have to become an image, its button now reads "Skip removal on this page", since the new page number still goes on.
- Dragging a text box that sits over the page's own text moves the box. It used to select the text underneath and leave the box where it was unless the box was clicked first. Editing a line of the page's own text no longer shows resize handles, since that line is rewritten where it was and a resize only snapped back (#556).
- OCR keeps short codes in the first column of a shaded table. A struck-through row used to make it drop every code below that row. A struck-through code itself still isn't read.
- The Hand tool's tile on the title bar's Toolbar card shows a hand instead of a row of boxes.
- A `g` in a text stamp's date gives the era in the app's language, such as AD in English or n. Chr. in German, and 令和 only in Japanese. It used to give the Japanese era in every language.

### Changed

- The Sign card's text stamp list reaches down to the bottom of the window instead of stopping after three stamps, and it opens with the stamp you picked last in view.

### Added

- Arabic, Hebrew, Persian and Urdu, in the app, the installer and the Explorer preview pane, with OCR for all four. The interface reads right to left in each of them: windows, menus and tooltips turn around, while pages and the marks on them stay as they are.
- Hindi and Indonesian, in the app, the installer and the Explorer preview pane, with OCR for both.

## [1.9.9] - 2026-12-05

1.9.9 adds text stamps with dates and pick lists, a highlighter brush, clearing an area before stamping, a Hand tool and opening at a page, and fixes Hebrew and Arabic search, Taiwanese stroke fonts and printing of broken PDFs.

### Security

- A PDF with a crafted TrueType font can no longer hang KillerPDF by nesting compound glyphs.

### Fixed

- Switching tabs with Crop on no longer crashes KillerPDF (#544).
- Find, Find and Redact, the `redact` command and text export read Hebrew and Arabic in reading order, so a word like שלום is found and redacted. Those used to be stored backwards and missed (#545).
- PDFs that open fine but break the format's rules, such as a dictionary that names the same key twice or an update that changes an object's generation, print again. They used to stop with a duplicate key or invalid generation transition error (#552, #553).
- Redacting a scanned page whose scan sits in a stamp keeps the scan around the black boxes. Turning that page into an image used to leave only the boxes on a blank page (#499).
- PDFs whose page labels have a range with neither a style nor a prefix take headers, footers and a table of contents, and their pages can be inserted, removed, moved and merged. Those used to fail (#548, thanks @andretorresdg).
- Chinese text in DFKai-SB, MingLiU, PMingLiU and the other DynaLab stroke fonts shows as proper characters instead of scrambled strokes.
- OCR reads text inside ruled tables, such as account codes on a scanned coding sheet, a row between two heavy rules, and colored country tables, including dark text on a dark cell fill. Those used to come out missing or as junk. Selecting or finding OCR text also covers a word's opening letters, such as the "(W" in "(While".
- With "Don't remember recently opened files" on, KillerPDF no longer keeps the page and zoom each file was left at, and turning it on clears that list too.
- A PDF opened from File Explorer brings KillerPDF to the front when it starts, instead of leaving it behind Explorer on the taskbar (#551).
- Letters with a thin outline in a second color, such as a red heading outlined in darker red, no longer turn into a solid bar in thumbnails and zoomed-out pages.
- Esc closes Find in one press, the shortcuts card keeps its full size every time it opens, and shortcut keys read `Ctrl+,` and `Alt+Shift+↑` instead of key names (#546).
- In the file dialog, F4 or Alt+Down opens the recent locations and the arrow keys walk them. Screen readers name the path box, the sort button and the file list.
- With Windows scaling above 100%, such as a 4K monitor at 150%, the page's border no longer shows as a line under the active tab.
- A card opened over another card stays open, and Enter and Space on the footer version open About, as a click does.
- In Light, text fields have a darker edge, so they stand out from the window.
- The rename, signature, image picker, measurement and split dialogs and the installer's error box sit 8px from their sides and 8px around their buttons, instead of up to 22px. The page windows keep 8px under their buttons instead of 12px.

### Changed

- Every button fills with the selection color while pressed, from the main toolbar to tabs, sidebars, the footer, calendars, dialogs and the window caption buttons. The buttons on the tool options bars (Bold, Italic, Strikethrough, Underline, size steppers, shape and measure types, colors) look like the main toolbar's, with no box, and light up under the pointer.
- Hiding and showing the toolbar (Alt+M) slides it shut and open the same way the sidebar does.
- Card tile captions wrap in full instead of cutting off after two lines, and a card widens its captions when one word is too long, so long Russian and German words show whole.
- The page, picture, markup and comment cards share one header. A long title fades at the card's edge, scrolls to its end once when the card opens, and scrolls again under the pointer. Card dividers and menu separators fade out at their ends, and a card of four tiles sits two by two.
- Horizontal scrollbars float over the content like the vertical ones, without an empty strip along the bottom. 98SE keeps its classic bar row.
- The portable copy's PORTABLE link sits in the footer between the version and the copyright, as text instead of a button, and still opens the install dialog. The footer's links brighten under the pointer, without an underline, and dim while clicked.
- On 98SE, icon-only buttons are flat Windows 98 toolbar buttons, the default button has a black frame, push buttons sink when pressed, and the main button is gray instead of colored. The toolbar and tool options buttons raise a beveled edge under the pointer and sink it while pressed.
- The icon in the file dialog and confirmation boxes sits square in the caption's corner, 2px in and 2px down.

### Added

- The Sign card has Text Stamps, saved stamps of your own text such as "Received 2026/12/05", in your font, size and color with an optional frame. `{date:yyyy/MM/dd}` and other date formats fill in when the stamp is placed. Lists you set up once, such as names or review comments, come with a default and can be changed from a drop-down when placing. A placed stamp is ordinary markup that never changes afterward (#542, thanks @terada-d).
- The Highlight tool has a Brush next to Box, for painting freehand over handwriting, scans and pictures. Its strokes highlight like a box does, so the writing under them stays dark, Size sets the width, and Shift+H switches between Box and Brush (#514, thanks @bharath6115).
- The Stamp window has Remove Content in Area, for one rectangle placed like the stamps, over the same page range. Text, pictures and drawings in it come off the pages with no box left behind, before the page numbers and watermark go on, so a new number can replace an old one or a footer. The preview shows the area cleared, and one Undo brings back both the content and the old stamps (#541, thanks @terada-d).
- A Hand tool (P) drags the page around, in the toolbar's More menu (#539, thanks @Shakil-Ahmmed-Dev).
- KillerPDF can open a PDF at a given page from the command line, with `--page N` or `file.pdf#page=N`. A file that's already open switches to its tab and goes to that page, and a page past the end opens at the last one (#555).
- The file dialog lists OneDrive below Pictures with Explorer's icon, while OneDrive is signed in and shows in Explorer (#547, thanks @BabuteDreams).
- With the toolbar hidden (Alt+M), a "..." button in the title bar opens a Toolbar card with every toolbar command as a tile, followed by Customize toolbar and Hide toolbar, which brings the toolbar back.
- App Settings has Forget trusted sites, so KillerPDF asks again before opening a browser PDF from a site you chose to always open. Its tooltip lists those sites.

## [1.9.8] - 2026-11-28

1.9.8 brings more UI improvements and bug fixes, and moves the app's settings into their own App Settings window.

### Fixed

- Updating while the "Restore last session" bar is up brings the bar back after the restart. The update used to skip it and then overwrite the stored session with an empty one.
- The "Restore last session" bar says "1 file" for a single stored file instead of "1 files".
- Closing a tab or a window deletes its working copies from KillerPDF's temp folder right away, and a saved tab keeps only its current copy and the one before it. They used to pile up until exit and could fill the disk (#495).
- OCR reads a screenshot, such as a pasted spreadsheet, at about one and a half times its own resolution. Blown up to the usual OCR size, whole columns of numbers came out wrong or went missing.
- OCR reads a gray scanned sheet or photo placed on a white page. Before, the whole sheet could come back with no text at all.
- Right-click works on a page after Rotate Left turns it upright, and on the first tile in Grid and Two-Page.
- Rotating a page in Grid keeps the grid's zoom instead of blowing the whole grid up to one page's size.
- Enter and Esc work in the unsaved-changes prompt, the other choice prompts and the signature editor.
- Every dialog has one default button, the one Enter presses, including the crash window and the color picker. A prompt where Enter answers Cancel or No shows its destructive answer in red.
- A dialog's title bar name no longer looks smudged, because only the wordmark keeps its shadow (#495).
- The active tab and the page are one seamless surface at every app size, and in 98SE with the tabs at the bottom.

### Changed

- Merge files works with no document open, from the toolbar, Alt+Shift+B or Tool Search (#495).
- The window menu (Alt+Space) and the empty tab strip's right-click open cards of tiles instead of text menus. The window menu adds Full Screen, the page buttons toggle and Show toolbar.
- Tool Search's box takes the magnifier's place, and its results hang straight off the box like every other dropdown.
- The picture card starts with nine tiles in three rows. The less common tools start in the Hidden drawer, and Reset brings a customized card back to this layout.
- The active tab's foot curves into the page with the same round corner as its top.
- Panes in Blood, Greed and Cyanotic are a shade lighter, so they stand out from the window.
- Checkboxes and radio buttons have a dark box in every theme, a lighter one in Light, and no grain under the pointer.
- Dialogs, cards and the Restore last session bar have tighter, more even spacing.

### Added

- App Settings opens with Ctrl+, or the new gear at the bottom of the sidebar rail. It holds everything the About card used to carry, from the startup update check to Clear all Data, and About now only shows the version and signature.
- App Settings can turn back on the two prompts a "don't ask again" box used to switch off for good: the question about open tabs when closing, and the warning before a page becomes a picture.

## [1.9.7] - 2026-11-27

1.9.7 redesigns the document tabs and tightens the whole window. Right-clicking a mark, comment or form field now opens a card made for it.

### Security

- Deleting pages, removing a link or comment, and editing text in place save the file as one clean revision, so the removed content can no longer be recovered from an earlier revision inside the file. A signed PDF, or one with Adobe Reader usage rights, keeps the old way of saving, which leaves its signatures and rights valid.
- Before it downloads a PDF a website sent with a `killerpdf://` link, KillerPDF names the site and asks. "Always open PDFs from this site" skips the question for that site from then on. A redirect to another site asks again, and a redirect off HTTPS stops the download.
- A signature made with a certificate whose stated uses leave out document signing, such as a web server certificate, is no longer shown as trusted. Certificates that state no uses, or allow email protection, code signing or document signing, are checked as before.
- A silent install (`/silent`) checks the signature on the copy it writes into the install folder, not just on the file it was started from, so the file cannot be swapped between the check and the copy. An install for all users also requires the publisher's own certificate authority.
- The setup program looks for the system libraries it loads only in Windows' own folder, no longer in the folder it was started from, such as Downloads.
- A link in a PDF opens exactly the address KillerPDF checked, not the raw text the PDF stored.

### Fixed

- Printing with "KillerPDF manages colors" works again on Windows builds that rejected the print settings with "Only 'name' is allowed". The printer properties button no longer fails the same way, and printers with document-level two-sided printing are fixed too (#520).
- PDFs with damaged image transparency, common in CAD and building drawings, render instead of showing a blank page and "Image soft-mask sample data has an invalid length."
- Scans whose images state a size larger than the file, like invoices from some scanner apps, render instead of showing a white page (#531).
- Convert to Searchable PDF works on tagged PDFs, such as the ones Word exports. The text layer goes in without changing the document's tags (#533).
- Editing and merging accept a PDF whose language is set but empty, which means the language is unknown, instead of refusing the file (#532).
- Redacting or editing a signed PDF keeps a visible signature's name and date readable in Adobe Acrobat too. The signature box becomes a stamp with the same look, because Acrobat drew the cleared signature field as an empty gray box (#505).
- A copied text edit pastes with its text on top of its white cover, so the pasted edit no longer shows as a blank white box (#467).
- Arrange pages in Merge files shows a line where dragged pages will go, and a drop between two pages lands there instead of at the end. Dragging one of several selected pages moves all of them, and files dropped onto the pages go in where they were dropped (#495).
- Zooming with the zoom buttons or the zoom box keeps your place. The spot in the middle of the view stays put, and a document read from the top stays at the top (#523).
- Small text is sharper. Once the view settles, the part of the page on screen is drawn at the monitor's exact pixel size instead of being scaled down from a larger picture (#526).
- With an all-users install, classic Outlook finds the PDF preview, 32-bit Outlook included, and the preview sits inside the reading pane on a monitor with different display scaling. A per-user install offers previews in File Explorer only, since Outlook only looks for previews installed for the whole machine (#410).
- Bold text that a PDF draws as filled letters with a thin outline no longer turns heavy and blotchy when you zoom out. Letters outlined in a different color keep a visible outline.
- Copies of PDFs opened from inside a zip folder no longer pile up in temp. Startup clears the ones left untouched for a week, unless your last session reopens them.
- Leaving full screen puts the window back at the size it had before. With monitors at different display scales, it used to come back far too big.
- Shift+Enter in the Open dialog's file name box opens the files in a new window, as it already did from the file list. A quick press used to open them as tabs of the same window (#513).
- Clicking an OCR language that isn't downloaded yet keeps the language list open, and the language shows checked as soon as its download finishes.
- A top or bottom sidebar keeps its height when you switch panels, and opens its menus next to its buttons. Its document tools get wider tiles so names fit, and two-page thumbnails sit in pairs as they do in a side column.
- The theme and language menus scroll when the window is too short for them instead of cutting off their last rows.
- Selected text shows a visible highlight in dialog text boxes, the text size and page number boxes, and editable dropdowns, where it was invisible on most themes. A dialog text box also dims when it is turned off.
- Chinese, Japanese and Korean characters in the title bar, toolbar captions, sidebar and status bar draw at 90%, so they match the Latin text beside them, file names included. Menus, dialogs and buttons keep them full size (#490).
- The title bar's file name sits on the same line as the KillerPDF wordmark, and toolbar captions and sidebar page numbers get as much space above them as English text (#490).
- The KillerPDF wordmark in confirmation dialogs draws "PDF" in its own lettering again. A confirmation that names a file, or is in a language the heading lettering can't draw, uses the interface font lined up with the alert icon (#490).
- In the two-page views, the right-click menu grows to fit its top row, so "Page 20 of 20" is no longer cut off beside the Book layout button.
- On a right-click card near the right side of the screen, the Hidden drawer from the edit pencil opens against the card's left edge and slides out from behind it, instead of sliding in from a gap off to the side.
- Menu and card rows that don't apply look grayed out (#504).
- Scrolling the What's new notes no longer draws text over the pane's rounded corners.
- In the Trash Polka theme, the status bar carries the same ink as the panes above it, so the art no longer stops at a flat black strip along the bottom. The theme's name is translated in every language, like the other themes.
- The Compare PDFs list shows the KillerPDF document icon beside each open file and an icon beside Choose another PDF, where the icon column was empty.
- Uninstalling no longer leaves empty .pdf, .epub and .djvu keys behind in the registry.

### Changed

- Transform keeps a page's text and links when it rotates, scales or flips it, instead of turning the page into an image (#538). Bookmarks and links into the page land on the same spot after it turns. Only perspective, levels, color and output quality still rasterize and bring up the warning.
- On HDR and Advanced Color monitors, color-managed pages are drawn in the display's real color range instead of the way a standard monitor draws them. The find bar, tool bar, page number badge and other panels over the page stay on top of it (#534).
- Document tabs are redesigned (#528). They are narrower and shorter, the active tab curves into the page below with a fading accent line, and a long title fades out instead of ending in "...". In split view, the other pane's active tab shows its line in gray.
- The page's right-click menu has one edit pencil for the whole card, so any tile can go anywhere on it. A layout you already customized carries over.
- The markup card's Arrange tile and the page card's Page tile open grids of icon tiles, three across like the card itself, instead of long lists or submenus. Tiles that don't apply to the selection stay in place, dimmed (#504).
- The main window is tighter. The title bar, toolbar, tool options bar and Restore last session bar are slimmer, and the gaps around the sidebar, document pane, split view and About card are 4px.
- The sidebar has evenly spaced rail icons, a full-height resize line and a dark page number box, and the status text lines up under it. With the sidebar on top, its menus open inside the page area instead of over the tabs.
- Dialogs match the main window. Their content areas carry the pane shadow, they keep 16px margins, and their title, wordmark, icon and close X sit like the main window's. Dialog buttons are a step smaller, 26px tall everywhere.
- Lists and reports in dialogs sit on the family pane, with its color, rounded corners, film grain and shadow. That covers the Layers and Portfolio reports, Field Presets, Insert Image, Find text to redact and every other window that had a flat black box.
- Every dropdown's list comes straight off its box with square corners where they meet, shares one shadow with the open box and carries film grain. Lists at the foot of a window, like the Macros steps and the footer zoom, open upward.
- Page windows such as Transform, Color correction, Stamp and Print put the page right under the title bar, with 24px dropdowns and fields and closer rows. Each opens once at its new, smaller size, remembers the size you drag it to, and can go much shorter than its settings, which then scroll.
- Stamp's Watermark and Page Numbers sections collapse from their chevrons, like the sections in Transform and Color correction. Their checkboxes still turn each one on and off.
- A floating tool bar under the active tab or against the pane's side tucks behind the pane's border and rounded corners instead of drawing over them.
- Windows resize from their visible edge, up to 4px inside it, instead of only out in the shadow past it.
- The read-only bar on a restricted PDF looks like the annotate bar and runs across the top of the page.
- The find bar is slimmer, with less space around its boxes and buttons.
- The file dialog's title names the operation, such as "Save PDF as". Its panes, and the Macros window's, sit 8px from the sides and each other.
- The color picker has the family title bar with its own icon, even rows of fields, and a hue strip that fills to the edge.
- Extract Pages groups its four choices in one panel, with the file name box under the two choices that use it.
- The OCR language list shows two columns with flags, like the interface language picker, so it fits a short window. Both lists space their rows the same way, and in 98SE they sit between the old tight picker and the old roomy OCR list.
- The keyboard shortcuts card keeps its rounded corners while scrolling and balances its two columns. Customize Shortcuts shows its list on a shadowed pane with scroll fades.
- Field Presets and Insert Image put their actions as icons on the list's heading. Initial view settings fits on two rows of controls and grays out Custom zoom until it's picked, and Automatic folders opens at the size of what it shows, with regular-size buttons.
- The password prompts put the file name on a line of its own, above the rest of the message. The owner password box shows the warning icon and puts each sentence on its own line.
- The About card's text sits 8px from its sides again, so the description no longer runs into the right edge.
- On 98SE, the sidebar's resize line starts at the top of the sidebar instead of 5px above it.

### Added

- Right-clicking a drawing, text box, picture, comment or form field opens a card made for it, under the same Back, Forward, Undo, Redo and Print row as the page card. A mark, picture or comment card has Delete in its header.
- A mark's card duplicates it, brings it to the front or sends it to the back, and sets its color, fill, opacity and line width, and a text box's card also sets its text color and size. A comment's card edits it, replies to it, copies its text or deletes it.
- The page card's Insert Pages tile, which replaces Merge, takes all pages or a range from another open tab and puts them before or after a page you pick, starting at the page you right-clicked. Markup, form values and page turns come along, and its Files on disk row works like Merge did (#529).
- A form field's card copies the field's name, and its value for text fields, lists and dropdowns. A text field's card also fills it from a preset, clears it and saves or manages presets, and keeps Copy Field Name in its Hidden drawer. A check box or multi-select list clears from its card.
- A text field's card sets its border color, width and style. The styles are solid, dashed, beveled, inset and underline, and a width of None removes the border.
- Fill Unused Space draws a heavy black Z, shaped like the Killer Sans letter, through the part of a multiline or empty text field that nobody wrote in, then makes the field read-only. It starts in the form field card's Hidden drawer, and the Z is a normal drawing you can move, resize, undo or flatten (#536).
- Alt+left-drag anywhere in a KillerPDF window moves it, and Alt+right-drag resizes it from the nearest edge or corner, as on Linux. Full screen stays put, the Measure tool keeps Alt+click for placing a point without snapping, and the keyboard shortcuts card lists both.
- With an all-users install, Shift+Enter on PDFs selected in File Explorer opens them together in a new KillerPDF window, however quickly Shift is let go (#513).

## [1.9.6] - 2026-11-24

1.9.6 adds Swedish and Korean. The rest is interface refinements and bug fixes.

### Fixed

- Dragging a signature onto the page no longer crashes KillerPDF when a file it needs is missing (#515).
- While editing text, the font list no longer closes on a click or the mouse wheel, a font-only change on a scanned line sticks, and More settings stays open. Closing More settings with a click no longer leaves the window ignoring the mouse (#467).
- Merging works when an untagged PDF goes into a tagged one (#495), and with pages that have a zero-size ArtBox, BleedBox or TrimBox, like Excel exports (#455).
- Pages and notes dated with an hour-only time zone, like `+01`, merge and take new comments instead of being refused (#524, thanks @andretorresdg).
- Run as administrator, opening a file while KillerPDF is open sends it to the open window instead of starting a second one. Images to PDF from Explorer makes one PDF from all the images again.
- Editing existing text keeps its real typeface and weight when the PDF hides them behind generic names, as Word exports do. Bold Arial stays bold Arial instead of turning into plain Segoe UI (#431).
- Import form data reads FDF files from pdftk, fdfgen and other tools that leave out the cross-reference table (#525, thanks @jayhemnani9910).
- Making a new folder in the file dialog no longer freezes the window on a share that stopped answering.
- Large tiled JPEG 2000 images use far less memory again, 134 MB instead of 361 MB for a large scan.
- Chinese, Japanese and Korean draw in the right fonts and at the right size in the toolbar, sidebar, title bar and status bar (#490).
- Pinch zoom on a touchpad holds the page still instead of letting the text jump (#494).
- Ctrl+click adds marks to a selection like Shift+click, and a single text box's card shows Arrange (#504).
- After a language change, the Restore last session bar and the start screen's Recent list switch to the new language too.
- Under Trash Polka, drop-down lists and the file dialog's panes carry the ink, Yellow buttons draw dark text, and changing the accent no longer stalls on a hung redraw.
- A sidebar menu too tall for the window scrolls instead of running off the bottom, and the keyboard shortcuts card fits its contents.
- One mouse wheel notch scrolls 120 pixels in the file dialog's folder tree and the customize drawer, up from 60 and 40.
- Card tile arrows are as bright as their labels (#508), menus in the document pane keep all four corners rounded, and tabs join their page without a seam at every app size.
- On 98SE, menus, confirm dialogs, tab titles and the window frame match Windows 98.

### Changed

- Merge PDFs on the toolbar makes a new document with the open file listed first, instead of adding to the open file. The page card's Merge still inserts after that page (#495).
- Switching between Single, Two-page and Continuous keeps your zoom, and leaving the thumbnail grid returns to the zoom you had (#521, thanks @Shakil-Ahmmed-Dev).
- In the Open and Save dialogs, File type sits on the File name row, and its box matches the name box with the ink and grain in its list. The recent-locations arrow is larger and turns red on hover like a close X, and its list is a regular dropdown list that lines up under the path box.
- Under Trash Polka, a card's main button sits on dark ink with an accent outline. The Yellow accent is a bright yellow with dark text instead of a brownish gold.
- Menu nav buttons, dialog buttons and card toggles are slimmer, so card tiles keep their own width in two-page view.
- The About card has a new tagline in every language, an icon that spans the wordmark and tagline, and a monospace SHA-256 line.
- The tray icon's card shows the KillerPDF logo over Open and Exit, like the other cards.

### Added

- Swedish and Korean interface languages, machine-translated to start, with OCR for both (#511).
- The print window has a Color section that manages print colors with an RGB printer profile, a rendering intent and black-point compensation, and previews how the page will print. It asks the printer driver to skip its own color management and says when the driver confirms it (#520).
- Save as offers EPUB beside PDF and writes the same book as Export. The tab stays on its PDF.
- The Open dialog takes several files at once. Enter opens them as tabs, and Shift+Enter opens them together in a new window (#513).
- Merge files has Arrange pages, which shows every page as a thumbnail so you can reorder pages or drop some before merging (#495).
- Highlight works on scans and pictures by highlighting the box you drag where there's no text (#514).
- After an update, a What's new card shows that version's changelog once, with a box to turn it off.
- The page card's top box has its own pencil, so you can reorder or hide its tiles too (#496).
- Ctrl+Shift+U turns pages upside down.
- While customizing a card, Alt+arrow keys move the focused tile, and a screen reader hears its new position.

## [1.9.5] - 2026-11-20

1.9.5 brings Trash Polka, a black theme with tattoo-style ink in your accent color, and right-click cards you can customize, along with a Merge files dialog, moving tabs between windows, session restore, EPUB export, PDF/UA validation and a round of security fixes.

### Security

- Updates install only when their certificate chains to KillerPDF's certificate authority, and revoked certificates are refused.
- Setup can no longer be hijacked by a program running without admin rights.
- The Explorer and Outlook preview runs in Windows' low-integrity sandbox again.
- Redact checks the finished file and refuses to save when a redacted word survives in bookmarks, link names, scripts or document details.
- Working copies made while editing are deleted as soon as they are replaced, so redacted text no longer lingers in a temporary file.
- A `killerpdf://open` link downloads only from the public internet, so a web page can't use it to reach devices on your network.
- Files and links sent to a running KillerPDF go only to a copy running as you.
- Extracted attachments can't use tricky Windows names to land under a different name, more file types count as executable, and saved files are marked as downloaded.
- The Signatures panel says "Certification broken" when a no-changes certified document was changed. It used to read as a pass.
- Converting Word and Excel files no longer refreshes external links or runs Excel 4.0 macros.
- PDFs built to hang the renderer, the preview or the repair code now stop or open in seconds.
- Password-protected saves get a random document ID, and a password for a file that couldn't be read is forgotten after two minutes.
- A signing certificate loaded from a .pfx can't have its private key exported while it signs.
- The crash window's GitHub report link no longer includes your folder names.
- OCR languages download from a pinned version of the Tesseract files.

### Fixed

- Redact asks about pages that have to become images instead of failing with "cannot be redacted without replacing them with an image". (#499)
- Redacting a signed PDF no longer blanks the visible signature box. (#505)
- A text box on a page that already has comments stays editable after saving and reopening. (#466)
- Flatten Forms, Optimize and form data import work on forms whose field list is damaged. (#466)
- Paste pastes what you copied last, not a picture or shape copied earlier. (#497)
- Math symbols and brackets in TeX PDFs draw correctly. (#510)
- Merge and the attachment tools handle three more kinds of valid PDF, including iLovePDF files with repeated attachment names. (#455)
- Uninstall prompts, the print dialog, report windows and other leftover English text now follow your language. (#506)
- German and other long translations fit their windows and buttons. (#508)
- Export to Word, HTML, Markdown and text keeps the spaces between words in PDFs that space words by position. (#507, thanks @jayhemnani9910)
- Pinch-to-zoom on a precision touchpad zooms again. (#494)
- The Stamp preview shows watermarks and page numbers under your markup, where Apply puts them. (#478)
- A generated table of contents uses the document's own page size instead of always Letter. (#512)
- The arrow keys and dragging move a locked replacement's cover, and turning its layers on or off no longer freezes the window. (#467)
- Selecting a text box shows its own font and style on the text bar.
- Edit paragraph works on recognized text over a scan.
- A macro's Redact step works on slightly damaged PDFs, like the command line does.
- Two portable copies sharing a data folder no longer lose each other's settings, and a power cut can't empty the settings file.
- A file that fails to open no longer shows up in Recent.
- Back and Forward work after clicking a page thumbnail.
- Clear Page clears the page you right-clicked, and Edit on a signature opens the signature editor.
- Show Shortcuts in Menus works on the right-click cards again.
- Chinese and Japanese file names in the title bar and tabs use the same font as the menus. (#490)
- `--pdfua --json` names PDF/UA-2 when it checked PDF/UA-2 files.
- The active tab matches the page area in every theme, and notices, previews and menu icons look right on dark themes.

### Changed

- KillerPDF needs Windows 10 or later, and older Windows now gets a clear message. (#509)
- Right-click menus are cards of icon tiles, grouped by task, with Delete as a trash button on the card's title.
- Right-clicking the toolbar or the sidebar opens a tile card for its options. Moving the sidebar is now Ctrl+Alt+Shift with an arrow key.
- Menus and cards have even spacing and readable text in every theme.
- Rotate counterclockwise is now Ctrl+L, and Convert Scan to Text is Ctrl+Shift+R.
- Bookmark data, Form data, Preflight and Mark pages open a small card instead of a dialog.
- JPEG 2000 images are decoded by OpenJPEG instead of CoreJ2K.
- On the command line, `--redact` removes hidden information by default, and `--attachments` no longer overwrites files without `--overwrite`.
- Dialogs center on the pane they came from in a split view.

### Added

- Trash Polka, a black theme with tattoo-style ink in your accent color.
- Customizable right-click cards: rearrange the tiles, or hide them in a drawer.
- A picture that is part of the page gets the full picture card: turn, flip, replace and color correct it.
- A Merge files dialog where you add files and folders and drag them into order. (#495)
- Move a tab to another KillerPDF window by dragging it or from its right-click menu. (#503)
- Reopen Closed Tab on Ctrl+Shift+T. (#502)
- Restore last session brings back your open tabs at launch.
- Export to EPUB, in the app and with `--export`. (#493)
- PDF/UA-1 and PDF/UA-2 checking in Preflight and with `--pdfua`. (#491)
- Arrange aligns, spaces and sizes several selected marks. (#504)
- Comb fields can be edited like any other text, and form recognition finds them. (#500, thanks @Signum21)
- Create Signature is now a signature editor with threshold, pen width, feathering and ink color.
- A New folder button in the open and save dialogs, also on Ctrl+Shift+N. (#498)
- `--batch-render` takes `--secrets-stdin`, so a password stays out of the process list.

## [1.9.4] - 2026-11-15

1.9.4 is a bugfix release: Rasterize Region removes the text inside the box, text can be selected before it is highlighted, printing a turned page no longer crashes, and the tool menu floats over the page again, with a switch to dock it.

### Fixed

- Printing a page that turns to fit the sheet no longer crashes with "The calling thread cannot access this object because a different thread owns it." (#492)
- Rasterize Region removes the text inside the box, so it can no longer be searched, selected or copied from under the image. A letter that crosses the box's edge stays, so its outside half is still drawn. On a tagged PDF the image keeps the removed words as alternative text for screen readers, and the dialog points to Redact for hiding text. (#369)
- Rotating a page turns everything on it: pictures, signatures and text boxes now turn with the page and stay on the content they were placed on, as highlights, drawings and measurements already did.
- A picture cut or copied from a page shown turned is pasted and saved turned the same way, instead of upright and running past the page.
- Text edits on scans (#467): copying the replacement text or its cover copies the whole object, so a paste brings both; with the text box locked and the cover free, the cover moves on its own with the mouse and the arrow keys; after a click on a layer's eye or hand, the arrow keys move the selection instead of scrolling the page; and a hidden replacement keeps a faint dashed outline on screen that can be clicked to show it again.
- Page thumbnails show unsaved edits: pasted pictures, signatures, text boxes, highlights, covers, drawings and measurements appear on a page's thumbnail as soon as they are placed, moved or removed, instead of only after saving.
- The tool menu floats over the top edge of the page area again by default, as it did before 1.9.3, so choosing a tool no longer moves the page down. Drag it by its grip or empty space to slide it along the edge, and double-click it to minimize it to a strip. (#485)
- Choosing Highlight, Underline or Strikethrough with text already selected marks that text instead of clearing the selection, and while one of those tools is on, the pointer is an I-beam over text and a cross elsewhere. (#485)
- In 98SE, the window's close X, minimize line and maximize box are full size again on the Win98-sized caption buttons, and every close button, in dialogs and on cards too, draws Win98's pixel X instead of a smoothed font glyph.
- In 98SE, the About card's right and bottom edges end in Win98's black line instead of a light gray stripe.
- About's settings keep even spacing in each column when a label wraps, Clear all Data sits in the bottom-right corner, and the card's top margin matches its sides.

### Changed

- The replacement-text blur slider is logarithmic: light blur takes most of its travel and the strongest blur the last stretch. (#467)
- About no longer shows a color management status line under the version. The version still opens the release notes.
- Right-clicking a picture opens a picture card instead of a three-item menu. It names the picture with its size in pixels and its page, and holds Copy, Cut and Delete as buttons. A pasted picture also gets Raise, Lower, Rotate CCW, Upside Down and Rotate CW, which turn it in place.

### Added

- Docked Tool Menu and Floating Tool Menu choose whether the tool menu sits above the page or floats over its top edge. They are on the toolbar's right-click menu and a right-click on the tool menu itself, with a small icon of each layout, and Alt+B switches between them. (#485)
- Save Picture As on the picture card writes a picture to its own file. A pasted picture keeps its original file type byte for byte, and a picture that is part of the page is saved as a PNG at its own resolution.
- Replace Picture on a pasted picture's card swaps in another image file in the same spot and width.

## [1.9.3] - 2026-11-15

1.9.3 reads EPUB and DjVu books natively with Convert to PDF, selects and extracts pictures, color-manages viewing and printer proofing on standard monitors with HDR still in progress, opens large PDFs faster, turns the page and markup right-click menus into cards, deletes pages in one step, splits a PDF into one file per page or every few pages, turns images into a PDF straight from File Explorer, lets Enter save a text box, and fixes redaction, cropping, form saving, merging, printing, stamps, updates and the file picker.

### Security

- Redacting one copy of a form field that appears in several places removes its value from every copy of the field in the saved file, not only from the field itself; the other copies stay as empty fields, and the other buttons of a radio or check box group stay visible and switched off.

### Fixed

- Crop keeps the area you drew on pages whose box does not start at the page corner, including a page cropped a second time, crops the page you drew on in Continuous view, sizes its fields from that page, follows All and the page range when you press Enter in a field, and no longer freezes on a very large end page.
- Pictures and image watermarks in a format the page shows but saving could not read, such as JPEG XR, appear in saved, printed and flattened copies instead of disappearing from them.
- PDFs whose layer settings leave out their list of layers show their pages instead of a blank page. (#476)
- In split view, Delete removes the annotation selected in the pane you are working in instead of a form field selected in the other pane.
- Printing at a Custom scale above 100% or at Actual size prints a page larger than the printable area at that size instead of shrinking it to fit, and a page that fills the printable area in one direction prints without a thin white edge.
- The Stamp window keeps typed sizes within the slider range, reads a decimal size typed with either separator, keeps a watermark font that is not installed, resets every setting with Reset all, does nothing on Enter when there is nothing to apply, and names its page buttons for screen readers.
- A picture or text box resize cut short by a redraw can be undone and marks the document as changed.
- A dismissed restricted-PDF notice stays dismissed when its tab moves to another pane or window, and switching away while drawing a level line in Transform ends the line.
- Rasterize Region places its image exactly over the selected area on pages whose crop box does not start at the corner of the page, and the area it replaces no longer stays live underneath.
- Changing a selected ink stroke's or text box's color, size, opacity or font from the options bar can be undone in one step.
- Paragraph edits keep supported colored highlights and still refuse opaque covers. (#413)
- The first text highlight on a page can be undone and redone. (#485)
- A per-user or portable update that fails now reopens KillerPDF instead of leaving it closed, including when antivirus or a locked-down PowerShell stops the update helper from loading or the downloaded update is removed or changed after KillerPDF closes, and a published copy that fails its final check is swapped back for the previous version and never started.
- Searchable PDFs made with OCR, and other saves that add text, open in Adobe Reader again. Added fonts carry their complete encoding details, and saves keep the original file's cross-reference format.
- An update started from an administrator's copy, installed or portable, reopens KillerPDF at normal rights. An update that is applied but cannot record its version in the registry now finishes and reopens instead of reporting failure, and putting the previous copy back after a failed update retries a busy file and survives a leftover from an earlier attempt.
- Updating KillerPDF no longer removes a relaunch another Killer app scheduled for its own update.
- Updates show requested recovery reports, avoid recreating them after success, and remove inactive relaunch tasks.
- Text fields with automatic font sizing save correctly and keep their original border and background styling. Untagged fields can be deleted from tagged PDFs without changing the page's existing tags. (#477)
- Independent fields keep their own values and form settings. Added text saves above existing comments and reopens as one editable multiline box. (#466)
- Merge accepts more PDFs with optional popup links, saved appearances and resource metadata, and preserves nested form fonts and alignment. (#455)
- Large PDFs open faster and use far less memory. On a slower test PC a 10,000-page PDF shows its first page in about 7 seconds instead of 11 and peaks at about 540 MB instead of 1.5 GB, and a 20,000-page PDF in about 9 seconds instead of 20, at about 700 MB instead of 1.9 GB. Opening reads and copies the file fewer times, page thumbnails are drawn only for the pages in view, each page is built and its links read when it is drawn, and pages scrolled to below 100% are drawn at the size they appear.
- Grid view keeps only the pages near the screen in memory and draws those first, so a long document in Grid no longer climbs into gigabytes, a page you jump to shows at once, and typing stays responsive.
- Filled Shapes rectangles retain their color and opacity in print previews, printed output and flattened copies. (#474)
- Highlights color the paper and keep the text under them dark at any opacity, on screen and in saved, printed and flattened copies, and the opacity you set now applies to those copies too. Selecting a filled Shapes rectangle opens the Shapes settings.
- Printing a page much larger than the paper no longer fails with a render limit error. Each page renders at the size it prints, and a page too large even at Actual size prints at a lower resolution. (#481)
- With Fit to page, landscape pages in a portrait print job, and portrait pages in a landscape one, turn to fill the sheet instead of printing small. The preview shows the same turn. (#482)
- PDFs without saved annotation appearances show note markers and ink strokes, and highlights keep their page positions when their stored rectangle is incorrect.
- Text extraction recovers missing marked-content properties and stray closing tags in compatibility mode.
- Text selection keeps separate rectangular panels apart. New searchable PDFs fit TrueType text to OCR word heights so short words stay on their lines. (#465)
- JPEG 2000 images use their encoded sample depth when the PDF declares a different value.
- Gradient mesh shadings have smooth clipped edges instead of jagged ones.
- Rasterize Region keeps earlier region images intact on repeated operations and leaves invisible clipping paths out of its content counts. (#369)
- Zoomed page details stay aligned when scrolling, and switching from Continuous to Single-page viewing keeps the correct zoom.
- Returning to a tab at Fit Page fits the page to the view again, so the page is no longer cut off after another tab opens.
- Leaving full screen puts the window back at its earlier width instead of leaving it much wider, and a narrow split window at a large app scale keeps room for both panes instead of squeezing the second one to a sliver.
- KillerPDF reopens where it was last closed, maximized included, when a PDF is opened from another monitor, and a tab moved to a new window opens beside the window it came from instead of on top of it or maximized. (#487) (Thanks @Ryokoxx)
- Transform, Color correction and Stamp on a page with comments or text boxes show an error when the temporary folder cannot be written, instead of a crash report.
- The table export window keeps its format choice, Cancel and Export buttons fully inside the window at a large app scale on a short screen instead of cutting off their bottom edge.
- Save Flattened shows output pixel dimensions and scale, matching image export. (#462)
- View controls follow the active tab or pane, and opening a document during a sidebar transition keeps its thumbnails visible. (#473)
- The file picker no longer stalls on a disconnected network folder when it opens, a relative or malformed path typed in the path box is refused instead of being looked up against the wrong folder, a pattern such as *.log typed in the name box filters the list, and a full path typed in the name box, quoted or not, can be accepted even when the shown folder failed to list.
- PDF creation, modification, comment and attachment dates use the Gregorian calendar on Thai, Arabic and Persian region settings instead of writing years like 2569.
- The update check reads only the release's own fields, so release notes that quote them cannot confuse it.
- The file picker loads icons and picture previews in the background, refreshes overwritten previews, and restores its position on any monitor.
- Recent files appear immediately after an update reopens an empty window.
- Make Searchable opens its save dialog in the original PDF's folder instead of the last-used folder.
- The visible signature date uses the same year-month-day format on every region setting.
- Flatten Layers works on layered PDFs with added text instead of stopping with a "Layer is still referenced" error.
- A grouped text box stays in its group after its text is edited.
- Changing the file type in the save picker while the name box holds characters no file name can carry keeps the name as typed and shows the invalid-path message.
- `killerpdf search-text` searches for a query that starts with two dashes, such as `--json`, instead of reading it as an option, so a search can no longer leave the command waiting for input.
- The footer copyright has a single space between the year and the name, and the version and copyright come from the family footer, so their distance from the corner grip matches the other Killer apps.
- The Open dialog offers EPUB and DjVu books alongside PDFs, together or one format at a time, and the Open button's recent files menu is only as wide as its longest name.
- Check boxes in dialogs draw a visible box on the Light theme and repaint when the theme changes.
- Hiding shortcut hints removes the hints the app adds to tooltips in every language, including translated keys such as (Strg+D).
- Menu rows show the right shortcut: the Attachments Save row no longer shows Ctrl+S, which saves the PDF, and Compare PDFs shows its own. The Bold, Italic and Underline buttons show their shortcuts, and the status line names Ctrl+Enter, not Enter, as the key that saves a text box.
- Chinese and Japanese interface text uses the font Windows uses for that language: Microsoft YaHei UI for Simplified Chinese and Yu Gothic UI for Japanese, instead of the Traditional Chinese font. The installer and portable launcher follow the same rule. (#490)
- When a save has to draw markup into the pages instead of keeping it editable, the saved message says so, and text boxes on a page whose annotation list is written as null now save as editable boxes.
- A sidebar thumbnail that fails to draw once is drawn again without scrolling it away and back.
- A shortcut you change in Customize Shortcuts shows its new key in the shortcut list, the keyboard map, the toolbar menu, status messages and bookmark Delete, in every open window. The list now also names Backspace, Ctrl+Enter, Ctrl+Alt+Enter, and Alt+C and Alt+W in Find.
- Submenus and the toolbar overflow menu keep their texture on the highlighted row.
- Toolbar, rail, theme, accent swatch, close and comparison bar buttons no longer cast a shadow behind their icons or captions, and neither does the unsaved Save button.
- About places link confirmation in the left column, aligns Clear all Data on the same bottom row and keeps its checkboxes aligned when labels wrap, and the footer zoom percentage fits its control.
- Image watermarks are applied at the size the preview shows: the image's own size from its resolution, with Scale as a percent of that. (#478)
- The Measure tool's options bar follows a language or theme change right away instead of keeping the old ones until the tool is chosen again.
- Dialogs meant to be resizable, such as Comments, Color Management and the certificate list, can now be resized from any edge and maximize without covering the taskbar. Most never get smaller than they open; Accessibility Review, Guided Tasks, Edit paragraph and table export, which open larger at a larger app scale, go down to their usual minimum size.
- When Detect finds a long table, the table export window grows to show it without pushing Export and Cancel below the bottom of the screen.
- Selecting a highlight, drawing, filled rectangle or measurement no longer changes the color, opacity or width of the next mark you draw: the bar shows the selected mark's look while it is selected and returns to its own when it is not. A change you make on the bar meanwhile stays.
- A right-click menu taller than the screen scrolls instead of cutting off its last items.
- Alt+Shift+V opens the Compare PDFs menu under its toolbar button, or in the middle of the page when the button is in the More menu, instead of below the window, where a maximized window put it off the screen.
- Clicking away from a text box saves it wherever the click lands, instead of leaving the box open for Escape to throw away, and clicking from one text box to an empty spot no longer closes the new box at once. (#486)
- Architectural sheet sizes, ARCH A through ARCH E, are named in the footer beside their measurements, like Letter and A4. (#338)
- Protect Document's certificate recipients list no longer shows as a bright white box on dark themes, and its buttons read Cancel then Protect like every other dialog.
- The bookmark menu shows an icon for each action; its rows had none.
- In 98SE, caption buttons are sized like Windows 98's: 20 by 18 on the main window, and dialog and card close buttons 18 by 16 on their 20-pixel title bands.
- Pressing Enter twice on a slow network or USB folder typed into the file dialog's name box no longer navigates twice or races the save.
- Opening Color Correction no longer pops up an Exposure tooltip over the Auto exposure box. Sliders whose label is already on screen carry no tooltip; Warmth and Tint keep their hints.

### Changed

- Updates OCR, cryptography and test dependencies (ONNX Runtime 1.32.0, System.Security.Cryptography.Pkcs 11.0.0, System.Numerics.Tensors 11.0.0), and reads installed font metadata without a separate font library. The installed app carries its own copies of Pkcs and System.Formats.Asn1.
- Saved TrueType text retains fractional font advances. (#472)
- Color edges in JPEG photos and scans are smoother, most visibly red or blue text on white.
- CMYK colors without their own profile now look the same in the viewer, thumbnails, printing, exports, the preview pane, the command line and the color conversion macro, all following the working CMYK profile (CGATS TR 001 unless you choose another). Colors move very little: about 0.6 delta E on average across test pages, and about 6 at most on test swatches. (#264)
- Single-line text fields are as tall as the dropdowns beside them, so form rows line up instead of the text boxes standing oversized.
- The Transform, Color correction and Stamp windows are redesigned. Their options sit in two compact columns on the right with every section open, and each window opens exactly as tall as its options, with the page preview filling the rest. They resize from any edge, maximize with a double-click on the title, and remember their size and position. Every setting, including the section headers, sliders and Reset all, can be reached with Tab, and Color correction lists Color first.
- Tool options sit in a row docked above the page in each pane instead of floating over it. The row is one line that never wraps, with even-height controls and dropdowns sized to their contents, and on a narrow pane or split view the least-used settings move into a "..." menu. Every swatch, toggle and check can be reached with Tab and is named for screen readers. The row no longer slides or hides when its tool is clicked again.
- The Print window is redesigned. Its options sit in two compact columns on the left, with Printer, Pages, Copies, Color and two-sided printing at the top, and Paper and Layout open below them. The window opens exactly as tall as its options and remembers its size and position. It resizes from any edge and maximizes with a double-click on its title. A 1 / 2 / Book switch in the title bar previews one sheet or two side by side, starting from the document's view, and the preview fills the window as it is resized. Cancel now comes before Print.
- Shapes and text edges are drawn by a new anti-aliasing engine.
- Saving many text notes or edited lines is faster and makes a much smaller file, because text in one font shares one embedded copy of it. In a 3,000-page test on a slower test PC, a note on every page saves in about 7.5 s instead of 32 s and makes an 11 MB file instead of 103 MB, and an edited line on every page saves in about 7 s instead of 32 s and makes a 10 MB file instead of 99 MB, using well under half the memory.
- Right-clicking a page thumbnail opens a card with the page's size, orientation and markup count, quick buttons to duplicate, extract and delete, a second row to rotate either way or turn the page upside down, an add-page icon that inserts a blank page, and the cleanup, extract-from-page and move tools in three short submenus.
- Right-clicking markup opens a card with quick buttons to edit, copy, raise, lower, group and delete it. A highlight, filled rectangle or drawing changes color and opacity right on the card, a drawing its width, and a highlight turns into an underline or strikethrough in place. On both cards the quick button icons and the option that is switched on use the accent color, options that are unavailable are dimmed, and row labels line up with the menu's icons.
- The page menu is shorter: Back, Forward, Undo, Redo and Print share its top row with the page number, the selected-text and placement tools are icon strips, and the page tools sit under Page.
- Delete Pages takes one step: the range, a strip that marks the pages going (a run of pages is one tile, so a long document stays quick), and a button that says how many. The Yes/No box that followed it is gone.
- Buttons are flat, and a dialog's close button sits in its corner.
- F1 always opens the shortcut list and F12 always opens About: they can no longer be reassigned in Customize Shortcuts, and they work, along with Esc to close what they open, even when keyboard shortcuts are switched off.
- The sidebar position and two-page thumbnail options share one Sidebar row with a flyout at the foot of the sidebar menus.
- Transform and Color correction flip through every page of the document. Apply changes the page on screen and keeps the window open, so the next page can be fixed without reopening it, and a window opened on several selected pages can still change them all at once.
- Production layouts, Form data, Preflight and the other document tool launchers show each command as an icon tile in a grid instead of a column of identical buttons.
- The Digital Signature window is redesigned into two compact columns, with the certificate, details and timestamp on the left and the visible signature and save location on the right.
- Document tools have their own sidebar panel on the rail (Alt+7, or Ctrl+Shift+D and a tool's letter), shown as icon tiles under Reports, Edit document and Automation and data, three across at the default sidebar width so every tool fits without scrolling, instead of a long submenu under Save.
- The Macros window is redesigned: list actions are icons beside the list they act on, New offers the starter macros as a menu, the lists sit on the window's texture, and an empty saved list says how to fill it. Starter macro names follow the app's language.
- Macros and Guided tasks have their own keys, Ctrl+Shift+M and Ctrl+Shift+X, and still answer to their Document tools letters.
- The document tool windows follow the Macros window's style: list actions are icons beside what they act on, lists and reports sit on the window's texture, and Cancel and the main action share one footer row with any options.
- Separation preview, Export table, Divide spreads, Rasterize region and Form recognition review show the page on the left and the options on the right.
- Protect Document, Automatic folders, Color Management, Initial view settings, the certificate catalog and Customize toolbar use two columns, so they fit without scrolling.
- The menus around the page, on a bookmark and in the Comments, Attachments and Signatures panels show their actions as icon strips, like the page card.
- The copyright at the right end of the footer ends 8 px before the corner grip, the same gap in every Killer app.
- Every Document tools tile has its own icon: attachments show a paperclip, Guided tasks a checklist, bookmark creation a starred list, and the edit tools show what they edit with a pen on it. The Fillable Field Preset menu row has an icon, and menu labels sit clear of wide icons.
- The menu around the page shows its page tools in one row like the menu on the page, without a heading.
- With two-page thumbnails, the Pages panel can be dragged about twice as wide, until both thumbnails reach full size, instead of stopping at the one-column limit.

### Added

- Color-managed viewing and printer proofing (in development): on a standard (SDR) monitor with a color profile, pages are converted for that monitor, and a monitor without one shows the plain sRGB drawing 1.9.2 used. Printer proofing is set per document, with printer and paper profiles, rendering intent, black-point compensation, paper and black simulation, overprint simulation, and gamut warnings that paint the colors the printer cannot reproduce flat gray. Proof presets and an ICC profile library are kept between sessions, a working CMYK profile covers CMYK colors without their own, and sidebar previews follow the document's proof and the monitor's profile. A page that cannot be color-managed keeps its size and says its output is plain sRGB. HDR output and physical color accuracy are still in progress, so HDR and Advanced Color monitors draw pages the way standard monitors do. (#264)
- Native EPUB support (in development): books open in document tabs in all five view modes with thumbnails, the outline, local and web or email links, search, copy and screen-reader text. Books open in the background with chapter progress and a Cancel button, a long book shows its first page while the rest is paginated behind it, and pages stay sharp at high zoom. Styled text with the book's fonts, headings, numbered and bulleted lists, tables, preformatted text and PNG, JPEG and SVG pictures lay out, and stylesheets degrade the way browsers do. A chapter the reader cannot lay out shows a page naming it and the reason, anything else left out is listed chapter by chapter in a notice with a Details button, and the rest of the book still opens. Books with Adobe or IDPF font obfuscation open, and real encryption refuses only the chapter or image it protects. Convert to PDF keeps text, links, fonts, pictures and bookmarks with selectable paper and margins, keeps going past a chapter it cannot lay out, and asks before replacing an existing PDF. Installed copies appear in Open with for .epub files. Full shaping, selection and format coverage are still in progress. (#264, #472)
- Native DjVu support (in development): bitonal scans, grayscale and color photo pages, and pages with colored text and drawings over a scanned background open in document tabs with thumbnails, the outline and page navigation, and stay as sharp at high zoom as the scan allows. The original file is never changed. Text the file carries can be searched, selected and copied, with a replacement character where it cannot be read. Convert to PDF keeps the page images, placed text and bookmarks, stores color photo pages as one high-quality JPEG, and names the pages, text and bookmarks it could not keep when it finishes. A file with parts the reader does not recognize opens with a notice whose Details button lists them; the producer metadata most scanned books carry is not one of them. Installed copies appear in Open with for .djvu and .djv files. Full decoding, search, selection and format coverage are still in progress. (#264, #472)
- Image selection and extraction (in development): select, copy, cut, move, resize from the corners and delete supported PDF pictures with Undo/Redo, keeping a picture mirrored or flipped the way the page showed it; the first click on a picture selects it, dragging from there draws a selection box, and dragging a selected picture moves it, preserving source data, other uses of the same picture and editable images through save and reopen. That includes the JPEG photos cameras, scanners and generators such as ReportLab write, and a picture that can't be lifted out of the PDF says so on the status line. Extract Image turns a box or a color area of a scan or flattened page, with adjustable tolerance, add and remove refinement and optional soft edges, into a transparent editable image; Cut also covers the area with a sampled or chosen fill color, shown before the page changes. Extract Image is on the page and thumbnail menus. A copied picture whose source can no longer be read is left out of saves, exports, signing, printing, OCR output, macros, merges and page transforms instead of stopping them, and the result says how many pictures were left out. Full acceptance remains in progress.
- Replacement text on scans supports searchable blur, separate cover/text visibility, movement and resizing, linked movement, and saved editing state. Hidden layers retain their editing state on pages with existing comments and stay out of visible output and reading-order descriptions. Saving keeps pace with long documents: text edited on hundreds of pages, tens of thousands of notes and placed pictures too large for the editing layer all save, the pictures as page content or a plain stamp, and a certified PDF keeps its markup as ordinary annotations so filling its fields keeps the certification. (#467)
- Two-page continuous viewing scrolls facing page rows, supports a centered book cover and preserves each tab's view mode. An optional two-column thumbnail sidebar supports page selection and reordering. (#473)
- Extract Pages offers pages from one number to another as one PDF (still the default), a typed page list such as 1-3,7, every page as its own PDF, or a PDF for every few pages, and names split files the way the command line's split does. A split shows a part counter, Esc cancels it with the folder left as it was, and if a file name is taken while it runs it stops before moving any part. (#484)
- The text bar has an Enter button: turn it on and Enter saves the text while Shift+Enter adds a line. Ctrl+Enter saves either way, and the shortcut list, keyboard map and Search Tools follow the choice. (#486)
- Images (JPEG, PNG, BMP, GIF, TIFF) open with KillerPDF from File Explorer's Open with as a new PDF with one page per image, and right-clicking them offers Save as KillerPDF, which writes one PDF beside them in name order without opening the app, even for a large selection on a slow disk. KillerPDF is not made the default for images. (#480, #479)
- `killerpdf convert-book` converts an EPUB or DjVu book to PDF from the command line with the same paper sizes, margin and notices as Convert to PDF, and `killerpdf help` lists the `--data` records file that a macro with a Data Merge step reads.
- Windows can print PDFs with KillerPDF: right-click Print, `Start-Process -Verb Print` and mail apps that print an attachment use KillerPDF's own print, printing to a named printer sends the job to that printer, and a print that cannot be done says why. (#489)

## [1.9.2] - 2026-11-02

1.9.2 follows a PDF owner's limits when saving, printing and exporting, lets you edit recognized text on scans, fixes rendering, signatures, comments, forms, zoom, text selection and update relaunches, and adds reverse-order and binding-edge printing.

### Fixed

- Damaged encrypted PDFs with a missing encryption trailer are refused before saving instead of being rewritten with unreadable pages.
- Protection is recognized wherever a PDF keeps its encryption entry, including linearized files and large cross-reference streams, so those files no longer open as unprotected.
- Render-failure recovery keeps a protected document's encryption, so the recovered tab keeps its limits and saves back to its file. A recovered document that does not reopen is listed with the documents that need review.
- Render-failure recovery preserves unsaved edits across panes and detached windows, including edits committed after focus moves, and a recovered document reopens once, with no clean tab of its file beside it.
- Undo and Redo preserve retryable history and the open document when snapshot storage fails.
- Command-line straightening and text replacement preserve an existing output if copying unchanged input fails.
- PDFs opened from ZIP archives ask for a permanent location on first save, and abandoned import files are cleaned up safely.
- Canceled or failed protected opens restore the previous document, and closing an importing window stops its remaining opens.
- ZIP export preserves existing archives when creation fails and refuses to replace the source PDF.
- Canceling Save Flattened before publication preserves the destination and reports cancellation.
- A signed PDF that needs a password opens read-only with its user or owner password and keeps its signatures. A second tab of the same file asks for the password again.
- Removing or changing a signed field can be undone, canceling a change keeps the signature, and fields stay signed through Undo, Redo, and tab switches.
- A form opened with a user password saves its allowed filling back into the protected file.
- Forms that repeat a field name save normally instead of failing with a duplicate name error. Typing, font size and background changes reach every field of that name on every page, comb fields included, and deleting one removes them all. A field that cannot take the new value keeps its own, and the save names it. (#466)
- Comments save on PDFs that reuse an annotation name on different pages.
- Merge keeps pages whose annotations share a duplicate name, renaming later duplicates and preserving popup links. (#455)
- Repeated content appends keep PDF drawing instructions separate.
- Damaged signature libraries are preserved and reported instead of crashing the signature picker.
- Folder and ZIP import stays responsive, limits discovery and extraction, rejects unsafe entries, and stops canceled merges at the next work boundary.
- Password-protected PDFs open when their writer left XMP metadata unencrypted, and PDFs whose user password forbids editing open read-only with an option to enter the owner password. (#470)
- A PDF that is open read-only because its owner forbids editing prints when its permissions allow printing, and its Comments panel, navigation audit, auto-bookmarks, table of contents, separations, structure comparison, accessibility review and preflight work instead of failing on its encryption.
- `optimize` works on a healthy encrypted PDF and keeps its protection, and commands that cannot change an encrypted PDF say what to do in plain words.
- An all-users update reopens KillerPDF for the signed-in user at normal rights, whether it finishes or stops early. Windows was refusing that relaunch, so the app stayed closed.
- Reloading a PDF rewritten at the same size shows the new pages instead of the old ones.
- Raster images retain fine detail when reduced along one axis, preventing some pages from rendering blank.
- Corrected Japanese character order, rotated paragraph line order, mixed horizontal and vertical reading order, vertical-text selection, hit testing, and accessible text ranges. (#465)
- Merge accepts images with single-element device color-space arrays. (#469)
- Rasterize Region works on tagged PDFs and keeps their accessibility tags, and its dialog says the text under the image stays selectable and searchable. (#369)
- The print command renders for print, so annotations, layers and redaction marks come out as the app prints them.
- Export Pages as Images measures its scale from the page's real image size, so x1 no longer overstates it. (#462)
- Export Pages as Images shows the size the file really comes out at, has a Cancel button, and when canceled stops at the next page and says how many pages it saved.
- Save Flattened shows its progress from the first page and has a Cancel button that stops it promptly.
- Reopening PDFs preserves zoom across view modes, and queued fit and zoom commands use the final layout while pages load or switch layouts.
- Releases can reuse a matching successful signed dry run, test the freshly built CLI instead of a stale copy, and skip Microsoft Store submission while a previous version is under review.
- The paragraph dialog keeps every field reachable at a high app scale.
- At a large app size the sidebar rail's icons shrink to fit below its arrow instead of running over it, and the read-only notice, message boxes and prompts are drawn at the app's size, including the password prompts, the save prompt on close and the quit prompt.
- Comment export and import preserve PDF dates with time zone offsets.
- Saved signatures support mouse drag, click placement, and keyboard selection, with visible placement instructions.
- Late page rendering preserves focus in open pickers and other windows.
- Form buttons and signed signature fields redraw correctly when their visibility changes.
- Keyboard focus cues respect the theme, Windows contrast refreshes are coalesced and restore frame colors, and picker selections keep text and icons shadow-free.
- Tab labels and close buttons sit evenly inside each tab, the close X turns red only on hover or keyboard focus, and dragged tabs keep their current appearance and size.

### Changed

- KillerPDF follows a PDF owner's limits. Save, Save As and Reduce File Size keep a protected PDF's encryption, passwords and permissions, with no owner password needed. Printing a PDF whose owner forbids it, or above low quality where only that is allowed, takes the owner password. So do removing protection from a file that sets limits, and making new PDFs, page images or text and data exports that its limits forbid, including page drags and saved attachments. On-screen selection, the clipboard and screen readers are not limited.
- Command-line tools follow a PDF owner's limits the same way the app does. On a PDF whose limits forbid the output, `decrypt`, `protect`, `extract-pages`, `split`, `merge`, `flatten`, `to-image`, `ocr`, `scan-to-text`, `straighten`, `export`, `export-form-data`, `attachments` with an output folder, `comments`, `measurements`, `recognize-fields` without an output file, `data-merge`, `batch-render` and `macro` need the owner password through `--password`, and stop with exit code 1 without it. `batch-render` lists such a file as skipped, and `print` declines a PDF that forbids printing.
- An unknown double-dash command-line switch prints the usage and exits 2 instead of opening the app.

### Added

- Editing a recognized line on a scan matches the scan's colors, text size and closest installed font at any zoom, follows a tilted line, and replaces only the words you change. (#467)
- Printing adds reverse order and long-edge or short-edge duplex binding, and page selection moves to its own Pages to print section. (Thanks @Rafie-kun)
- Printing adds a Shrink oversized pages scale, and the print window remembers the scale and custom percentage. (#464)
- Export Pages as Images and Save Flattened keep each page's own resolution by default, and Transform's resolution slider starts at x1. (#462)
- `--password` opens protected PDFs for print, attachments, export, comments, measurements, recognize-fields, optimize, macros and batch-render.
- New commands: `set-metadata`, `set-bookmarks`, `add-comment`, `delete-comments`, and `crop`, which can also resize pages.
- Preflight can run a custom profile file from Document tools. (#264)
- The print command accepts `--duplex` and `--reverse`, command-line help lists where `--password` works, and the help page has a full command reference.
- Placing a signature shows a faint copy at the pointer, and the mouse wheel resizes it before you click. (#468)

## [1.9.1] - 2026-10-31

1.9.1 strengthens redaction and protected-file handling, preserves edits through saves and exports, and improves paragraph editing, search, scan quality, damaged-PDF recovery, and Windows previews.

### Fixed

- Redaction removes covered content from repeated images and text, including identical image samples stored with different encodings, content outside a crop box, and content behind a divided spread. Rasterized pages lose their old search layer, and verification checks for surviving text.
- Redaction clears hidden copies, private editor data, parent-field values, structure descriptions, Header & Footer descriptions, and comments referenced by replies. Deep structure trees are cleaned completely or refused.
- Find and Redact includes current text edits and form values, removes matched overlays, and refuses stale search marks. Ligatures, invisible characters, and words split across lines remain searchable without losing literal hyphens.
- Redaction finds annotation appearance text, including button captions, signature names, and stamps. Unreadable page, field, or annotation content is identified instead of reported as no match; macro and command line redaction save nothing and exit with 3 when a search is incomplete.
- Damaged protected PDFs are refused before a rewrite can break encryption, signatures, certification, or Reader usage rights. Missing or escaped security entries and intervening comments cannot bypass those checks, and files that cannot be unlocked are not imported as garbled pages.
- Saving, reducing, or protecting signed PDFs asks before removing signatures or usage rights, including signatures with missing or damaged optional details. Certified PDFs that permit form filling retain valid signatures and field locks through Save and Save As.
- Failed form conversion, flattening, and text replacement preserve pending values, formatting, document state, and history. Deleting a field retires its pending values so a recreated field cannot inherit them; Undo restores the deleted values.
- Image and separation exports ask before replacing their actual output files and preserve existing output on write failure. Distinct ink names no longer collide, and data merge refuses to overwrite its input template.
- Malformed nested stream lengths, color spaces, or long bookmark chains no longer crash the app and lose other tabs' unsaved work. Save failures when moving fields, placing presets, scaling or reordering pages, and editing bookmarks report an error.
- Explorer previews initialize correctly in the Windows preview host and keep their interface responsive through resize and reuse. Incomplete and failed pages show an accessible warning and Retry while readable neighbors remain available.
- Redaction preserves unrelated images, transparency, colors, Type 3 text, patterns, masks, and stamps that share resources. Shared image lists and tagged forms no longer cause false failures, crop-offset marks stay aligned, and harmless distant drawing content prompts for rasterization less often.
- Image export and OCR-generated PDFs include current form values, formatting, visible markup, and page orientation without changing the open document. Font-size-only form edits survive saving and printing.
- The Text tool works in Single, Two-Page, and Grid views after page turns and tab changes. Editing a line keeps its own size and position, places replacement text above intervening content, and refuses later content or clips that would hide it without removing a neighboring numeral or watermark.
- Find counts each occurrence within a word, and Replace Current changes only the selected occurrence. Find and Replace preserves unmatched ligature letters, honors field length limits and read-only fields, and recalculates dependent form values.
- Search runs in the background, cancels superseded queries, and keeps each tab's results and options separate. Damaged-document searches retain readable matches and name unreadable pages; the search-text command exits with 3 for incomplete results.
- Command line printing keeps a small image cache for long documents while preserving selected-page order and copies.
- Black-and-white and palette scans retain their full resolution in the viewer, exports, and print. Convert Scan to Text keeps remaining scanned words sharp without unnecessarily enlarging small scans.
- Edit paragraph accepts justified and line-by-line text, browser and Ghostscript output, pdfTeX font expansion, tagged inline content, and additional color spaces without refusing unrelated content elsewhere on the page.
- Edit paragraph preserves spaces, ligatures, line-end word joins, intentional line breaks, indentation, baselines, and underlines. It identifies uncertain joins and mixed styles, accepts Greek, Cyrillic, CJK, math, symbols, and combining accents, and explains unsupported shaping or unidentified characters.
- Edit paragraph protects tables, neighboring columns, later overlapping content, clipped or masked text, layers, forms, and replacement-text tags. Missing fonts use a closer installed match or permit deletion; modest width adjustment keeps edits within the paragraph and is disclosed.
- Recoverable damaged PDFs can be saved, printed, extracted, reduced, and searched. Recovery retains readable objects, duplicate field entries, metadata, file identifiers, and protection; harmless leftover encryption data and incorrect page counts no longer prevent saving.
- Extract, Merge, and Rebuild accept Pillow cross-reference generations, valid checkbox and radio fields without Off appearances, alternate file-specification spellings, differing mask resolutions, and valid DeviceN metadata. Damaged associated-file entries are omitted without losing the attachment (#455, #463).
- Merge and Rebuild tolerate additional damaged metadata, layer, name, form, and structure entries. Repair prompts run behind a busy overlay, explain failures and changed-document cancellation, and reject empty documents cleanly. Folder and command line merges retain healthy bookmarks and report skipped files and lost bookmarks.
- Reduce File Size preserves shared-resource text and images, default color spaces, and separate layers with matching names. Reduce and Sanitize handle indirect stream lengths, unused resources, stale entries, and unrelated damage; shared-image reduction and size-limited splitting are faster.
- Attachment removal and Sanitize cover associated entries, annotations, actions, and unreadable links, then verify removal. Attachment edits target the chosen item despite duplicate, blank, case-varying, or conflicting names, preserve portfolio startup selection, and update the panel immediately.
- Document Info tolerates damaged metadata and dates, preserves unreadable values unless replaced, and retains translated titles, authors, and languages. Initial View, Page Labels, and metadata repair accept valid zero zoom and tolerate malformed opening-view data.
- Page sizes, Transform, flattened output, and DPI-based images honor PDF UserUnit scaling while selection and redaction keep their original coordinates. The footer and Transform use a scan's actual pixel dimensions (#462).
- Calculator-based colors use zero-filled right shifts and correct halfway rounding. Type 3 selection and search measurements, malformed numeric content, and shapes interrupted by graphics-state saves render correctly; impossible pattern grids and damaged inline images report bounded failures.
- Command line replacement counts completed matches and reports partial failure. Orientation fixes save with the supplied password and retain encryption. Store updates retain the installation's bundled runtime.
- Form-field typing stays in the field instead of firing tool shortcuts, and clicking outside releases it. Escape cancels text edits; AltGr combinations type their characters. Signature pickers close after selection, and placing a signature while filling a field does not stamp it twice.
- The sidebar remembers deliberate arrow and F9 changes across restarts.
- Find and Redact results keep page numbers separate from text. Repaired documents explain when they need resaving before editing, and failed or declined empty-document opens leave no half-open tab.

### Changed

- Command line `--optimize` accepts `--invalidate-signatures`; Optimize and Remove attachments macros accept `invalidateSignatures`. Signed or usage-rights files remain unchanged without explicit consent.
- Editing existing text temporarily shows that line's appearance without changing the Text tool's defaults. The text bar is more compact and folds its opacity controls in narrow windows.
- Edit paragraph places the page beside its options, keeps refusals visible, and makes selection and resizing easier. Its title bar, Accessibility Review, Guided Tasks, Watched Folder, and the certificate catalog follow the standard wording.

## [1.9.0] - 2026-10-29

1.9.0 replaces PDFium with KillerPDF's own engine and expands document editing, conversion, security and automation.

### Security

- Redaction removes covered vectors and sensitive descriptions from affected content, and refuses output when form values, descriptions or undecodable content cannot be safely removed. Marks survive page edits and Undo; macro approvals remain tied to the source document, and unattended runs stop when rasterization needs approval (#341, #343).
- Signature verification separates expiry from failed trust, checks trusted timestamps for historical validity, and reports authority identity and offline revocation evidence. Embedded certificates never become trust anchors.
- Legacy Office conversion disables VBA macros. Translation test files load as text, unsafe HTML-export links stay inert, and scripts can supply PDF passwords through standard input.
- Table exports and batch CSV reports prevent document values and filenames from becoming spreadsheet formulas.
- Command-line edits honor the permissions of a PDF opened with its user password, as Acrobat does; the owner password lifts them.
- Forwarded file opens are restricted to the same Windows account and session. Installation rejects folders containing unrelated or unverified files, and portable updates no longer run a helper script from the temp folder.
- Updates install only a release whose checksum line names exactly the downloaded file, whose version is the offered release and newer than the running copy, and whose valid signature names the installed copy's publisher, so updates keep working after the publisher's certificate is renewed. The installer is checked again just before it starts, and portable updates roll back when the new launcher cannot be confirmed.

### Fixed

- Update and uninstall helpers load PowerShell modules only from Windows' own folder, so a module planted in your Documents cannot run inside them as administrator; a failed uninstall reports the real reason and retries when a copy is still running; a stalled update says so instead of silently doing nothing; and the window no longer freezes while an update is handed off.
- An update that cannot finish because the app did not close says so in its recovery report, the Update button stays off once an update has started, and a translation file can no longer give a setting the wrong kind of value.
- The elevated part of an update compiles its helper code in a folder only administrators can open, so another program running as you cannot slip code into it, and an update that finished is no longer reported as failed when the app cannot be reopened afterward.
- An all-users installation applies automatic updates again. The elevated update step opened a second copy of the app as administrator instead of installing, and the verified download was thrown away once that copy closed.

- The tray icon's menu opens from the pointer upward, out of the notification area, the same way in every Killer app. A short menu no longer covers the tray icons and a taller one no longer floats about 40 pixels above them.
- Saving, flattening, extraction, printing, production layouts, Data Merge and current-document macros retain pending edits and page rotations. Incremental saves rebuild damaged cross-reference chains, including compressed and encrypted documents. Protection, batch resaves and optimization report repairs to broken references without claiming missing content was recovered. Failed or canceled document writes preserve existing outputs, with recovery copies retained after failed replacements; Save As and Extract Pages enforce the PDF extension (#433, #450).
- Close prompts protect active text and keep documents open after cancellation or save failure, including Windows sign-out and shutdown. Saving detects outside changes even when file size and timestamp match; browser downloads ask for a destination, splitting protects the source, and Bates batches reject output collisions. Esc no longer closes the app.
- Saving a new blank document asks where to save it. It used to write Untitled.pdf into whatever folder KillerPDF was started from, and Compare no longer offers an unsaved new document.
- In Two-Page view, the second page of a newly opened document's first spread shows at full size. It used to appear at about a third of the first page's size, and stayed small after paging away and back.
- A tab that had not loaded yet opens its document when you drag it to the other pane or out into a new window, instead of showing an empty pane.
- A comparison reads the same saved file the right pane shows, and F9 no longer changes the sidebar while in full screen.
- New document tab names, file-type lists, the damaged-file and read-only prompts, and recent-file dates follow the app language and your region. The repair prompt on opening a file no longer says the file couldn't be added.
- Command-line search reports a document it cannot read instead of zero hits, batch resave refuses to write over its own input, an unusable --dpi or option value is reported as bad usage (exit 2), and --dpi reads a period as the decimal point in every region.
- On a computer with both a per-user and an all-users copy, answering the duplicate-installation prompt at startup no longer closes KillerPDF. The prompt now appears over the open window.
- A file opened once with forward slashes in its path, from a script or another program, no longer shows up twice in the recent files list.
- A comparison started away from the first page opens both documents on that page, with the changes marked in both panes, instead of showing the second document from its cover. A page jump made while a document is still loading also stays put.
- The comparison details name both documents by their file names instead of the temporary working copy's generated name.
- Dialog title bars match the rest of the dialog in every theme except 98SE. They had their own band, a lighter strip in Light and a gradient in several dark themes, and the title bar painted its film grain twice.
- A visible digital signature shows on the page. The viewer used to leave it out and draw a Sign box over the signed field instead.
- A new text box starts at the same width on every screen. On large or high-resolution displays it used to start a few words wide and wrap almost every word.
- Undo and Redo track saved content and preserve annotation identity. Failed page rotations, moves, transforms, scan straightening and file insertion leave edits and history intact and report the error. Deleting pages keeps the nearest survivor in view and cannot remove the final page. Page dialogs retain the selected split pane. Stamps belong to their document, support Undo and survive tab, pane and window transfers. Tabs from separate windows restore together with the original window's size and position, including after an update when remembering files is disabled. Manually closed tabs stay closed, and closed windows release their document resources and event subscriptions.
- Signing captures current edits, gives unsaved documents a durable output folder, and preserves form appearances in external readers, including blank fields. Signatures bind the certificate and record the correct time across locales. Unchanged signed copies preserve captured bytes. Co-signing chooses prepared fields without repeated tree scans; Sign and Protect confirm overwrites. Field choices honor cancellation and document changes, timestamp reads honor the request timeout, and the saved-signature library survives write failures.
- Fixed crashes when switching themes, restoring a maximized window, and selecting mirrored or upside-down text. Open dialogs update their captions, frames, grain and buttons when the theme changes, and their Close buttons support keyboard and accessibility actions. Search, redaction and cropping also use corrected bounds for that text (#437, #452, #453).
- File dialogs open correctly in packaged builds, stay responsive on slow or crowded folders, recover from missing typed folders, cancel stale loads and identify incomplete listings.
- Footer and toolbar tools remain reachable in narrow windows, including larger app sizes. Hover tooltips clear large pointers and keep custom placement intact.
- Improved source-document checks, tab ownership and cancellation for background document operations. Failed merges preserve other panes' pending edits, and completed background work keeps its owning pane visible (#329, #330, #342, #343, #436).
- Protected PDFs request their opening password and decrypt readable content before display. Improved damaged-PDF opening and saving, including cross-reference tables, encryption dictionaries, crop boxes, object generations and unusual dates. Recoverable repeated pages retain independent comments, widgets, tagged form graphics and tag relationships with unique registered identities while sharing form values; separate tagged pages keep their comments and identity links. Merge, Split and Extract read damaged files that open in the viewer, and accept additional Type 3/CID fonts, gradient boundaries and common font metric defects; page import errors identify the source PDF (#406, #455).
- Fixed truncated rendering beyond the cached page-content limit, bounded malformed JBIG2 and deeply repeated forms, and improved raster-export recovery and missing-content reports. Compatibility rendering recovers from invalid line styles, transforms, text-state commands and unsupported image or mask sizes. Printing and image export name any page whose content could not be drawn exactly instead of refusing it; the command line refuses such pages unless --allow-incomplete is passed.
- Corrected JPEG 2000 decoding with CoreJ2K 2.4.1, damaged JPEG filters, CCITT markers, JBIG2 refinement and clipped scan columns.
- Fixed missing, invisible and badly spaced text in unusual or damaged TrueType, Type 1, Type 3, CFF and CJK fonts, with improved substitution for unembedded fonts. Malformed font dictionaries no longer stop compatibility rendering; CFF text stays consistent when pages render concurrently.
- Corrected rendering of affected transparency groups, masks, gradients, patterns, indexed colors, CMYK and spot inks, transfer functions and JPEG colors. Compatibility rendering retains images with unsupported soft masks. YCCK JPEG comparison colors now match the viewer.
- Fixed annotation and form appearances, including reversed bounds, saved screen and print visibility, and reflections, rotation and skew in flattened pages. Flattening isolates page graphics state, preserves layers and shared appearance visibility, keeps hidden fields hidden and retains print-only appearances as annotations. Sidebar layer toggles show effective visibility and preserve other layers. Printing honors layer print settings, and print previews retain pending redaction marks. Malformed annotation geometry no longer stops compatibility rendering. Copied annotations retain letter spacing, fills and erased cover areas (#411).
- Saved Hebrew text that contains numbers or Latin words keeps the order shown in its text box (#435).
- Fixed shared-name fields, checkbox imports, missing text appearances, calculation rounding and supported repeated XFA bindings. Form formatting appears on blur while editing and saving retain raw values; invalid values, unsupported scripts and failed calculations have accessible feedback. Form values use symbol and emoji font fallbacks when needed. Ambiguous XFA paths are reported without mixing values, fields can be removed without a form catalog, and signed fields show their signatures (#329, #330, #342, #425, #457).
- Incomplete scans report errors and retain recovered pages; parallel PNG export preserves every completed page. OCR checks installed languages, retains the Tesseract fallback for invalid models, and can save when no words are recognized. Watched folders check OCR support before starting and identify unsupported or failed macro steps (#73).
- Editable color conversion rejects unsupported profiled-image conversions. Restored Archival, Scanning and Privacy macro starters, including searchable OCR and reviewed redaction. Editing a Validate step preserves its existing profile and other settings (#343).
- Updates preserve custom install paths and wait for unsaved changes in every window; failed portable updates retain executable copies and a recovery report. Startup cleanup preserves active temporary PDFs, Office conversion timeouts preserve existing sessions, and PDF/model downloads enforce response-body timeouts. Release checks include the final Store installer, embedded signatures and checksum.
- Installers honor desktop-shortcut choices for both per-user and all-users installs, verify shortcut targets and icons, and finish with a warning when Windows refuses the optional desktop shortcut. Uninstall refuses while KillerPDF is open in another Windows session, and removes KillerPDF from a user folder whose name has accented or non-Latin letters. Setup no longer restores a partly removed previous version after a completed upgrade, or leaves a failed first install into an empty folder listed without its program.
- Printer properties apply to the job, including duplex settings from drivers that use document-level controls. Fixed confirmation buttons acting as Cancel, page extraction order and unchanged all-page selections (#454).
- Fixed keyboard focus entry, containment and restoration for About and Shortcuts. PDF text supports keyboard reading and selection with readable lines in zoomed spreads; commands follow the pane reached by keyboard, and radio options announce their individual values. Added accessible names to icon buttons, thumbnails, scrollbars, file-picker rows, shortcut options and RGB fields; decorative elements stay out of the accessibility tree. Website shortcut lists include current commands and preserve Unicode text.
- Export reviews identify affected pages, content limitations and counts before saving.
- Fixed long paths overlapping the recent-locations arrow in 98SE, missing app and installer translations, and truncated installer version text (#321, #409, #440).
- Release publishing validates artifacts before upload and reports steps needing a retry. Chocolatey publishing reports failure if validation still fails after retrying.
- Command-line runs report an unexpected failure on the console and exit instead of opening the crash window, which stalled scripts.
- The website's film grain is lighter, matching KillerTools, and the theme menu can turn it off (Alt+Shift+G). The top bar no longer leaves extra space above the page on narrower windows, and the release details box lifts with an accent border on hover.

### Added

- **Permanent redaction:** Remove content by area, text search or sensitive-data pattern, including text in form fields and annotations, with verification, batches, optional sanitization and separate output. Content rewriting retains unaffected searchable text and uncovered image pixels; whole-page raster fallback requires approval (#341).
- **Document protection:** Save AES-256 encrypted copies with passwords, permissions or certificate recipients, and open certificate-encrypted PDFs using a matching Windows certificate.
- Added recovery snapshots and restart handling for display failures (#456).
- **Signatures and certificates:** Inspect signers, certificate chains, signing times and document changes, with RFC 3161 timestamps. Browse Windows certificates and import, inspect, trust or remove certificates used only by KillerPDF (#336, #425).
- **Document and table export:** Export to Word, Excel, PowerPoint, HTML, Markdown, text and JSON with page selection, reviewed OCR, batches and loss warnings. Word and PowerPoint support editable text, ruled tables and pictures or page-image output; selected ruled tables can be corrected before XLSX/CSV export (#345, #346).
- **Paragraph editing and Find and Replace:** Edit simple paragraphs with a resizable box, font size, alignment, spacing, preview and Undo, with specific guidance when page rotation or tagged structure prevents editing. Find and Replace rewrites supported source text (#422, #431).
- **Convert Scan to Text:** Replace scanned words with searchable text using approximate font matching. Review uncertain matches, retain rejected words as scans, and keep compact lossless black-and-white images where possible; command-line review controls are included.
- **Form tools:** Recognize fields, review changes, flatten forms, convert supported XFA layouts, exchange FDF/XFDF data and comments, and reuse text-field presets. Supported calculations use a limited field-script subset without a general JavaScript interpreter (#329, #330, #340, #342).
- **Guided tasks and automation:** Prepare email copies, clean scans, redact documents or create fillable forms through reviewed steps. Save compatible tasks as macros, run files or watched folders with pause/retry controls, and merge CSV, JSON or XLSX data using mappings, conditions and images (#343, #347, #350, #351, #352).
- **Accessibility review:** Inspect language and description problems with page previews, guided repairs, rechecking and Undo. Added document-reading support for page text, tagged reading order, links, comments and marked text, plus keyboard and accessibility support for form, stamp and palette controls (#335).
- **Repair and optimization:** Added preflight corrections, sanitization, resource cleanup, print-production and structural reports, plus Reduce File Size for optimized copies. Optimization preserves uncompressed XMP metadata and resources used by forms and inline images (#333, #334, #433).
- **Office conversion and scanning:** Convert DOCX/XLSX directly to PDF; legacy DOC/XLS conversion uses installed Word or Excel. Scan pages through TWAIN into a new PDF (#73, #74).
- **Page tools:** Reverse pages, correct orientation, straighten scans and divide scanned spreads into separate pages in reading order. Delete and Extract accept typed page ranges and sidebar box selections, with Ctrl/Shift modifiers and edge scrolling. Rasterize Region previews affected content while preserving text and vectors outside the selection (#369, #382, #436).
- **Production tools:** Add headers, footers, page numbers and continuous Bates batches; preview N-up, booklet, repeat, cut-stack, manual and poster layouts. Separations previews individual process and spot-ink plates (#264, #344, #349).
- **Document organization:** Added comment threads and replies, attachment and portfolio editing, layer controls, bookmark/link audits, table-of-contents generation, page labels and initial-view settings (#288, #338, #347, #350, #351).
- Optional title-bar Previous and Next page buttons stay off by default. Toggle them from the title-bar menu or with Alt+Shift+N; the choice is saved and follows the focused document.
- Added vector SVG signatures, a shared image library for images, watermarks and signatures, and adjustable paper-background removal for imported signatures (#326, #398).
- Added optional File Explorer and Outlook PDF previews to installed copies, with scrolling, zoom and read-only opening (#410).
- Added Search Tools (Ctrl+K), customizable shortcuts and one-letter tools, with expanded view, page, clipboard and tab actions. Scan, Office conversion, Macros and Certificates are searchable before opening a PDF (#190).
- Added Windows 11 snap layouts, comparison-bar docking and Close to System Tray. Tray Exit retains save prompts (#374, #427).
- Added Slovenian across the app, installer, previews, OCR language selection, website and engine guides.

### Changed

- **Install:** The footer's PORTABLE button installs the running portable copy in place, for this account or for everyone, from the same confirm as the other Killer Tools apps, and the installed copy reopens the active document. Unsaved changes hold the install.
- **Updates:** The About card and the startup update prompt use the same update dialog as the other Killer Tools apps. Portable updates stop waiting for a stuck launcher after five minutes and report the failure instead.
- **PDF engine:** Replaced PDFium, Docnet.Core and PdfPig with KillerPDF.Engine for rendering, text extraction, search, selection, editing, printing and export, including encrypted documents, forms and common PDF image formats.
- **Rendering and startup:** Moved rendering off the UI thread with viewport priority, cancellation and zoom refinement. Precompiled the app and engine, cached installed fonts and moved discovery into the background; batch work releases resources sooner and uses lower default rendering concurrency (#424).
- Restricted PDFs open read-only with their original text and bookmarks and can be unlocked using the owner password. Forms whose author allows filling can still be filled and saved, keeping their protection, as in Acrobat. PDFs encrypted for a certificate recipient that may not edit them also open read-only.
- Expanded command-line workflows with flexible splitting, single-input merging and batch rendering; macros and command-line workflows support editable resize, color conversion and separate exports. Installed copies support commands through PATH with exit codes; portable copies run directly.
- Expanded measurement tools with calibrated Distance, Perimeter, Area and Angle, snapping, units, reports and editable PDF measurement annotations (#348).
- Line editing preserves supported styling and rewrites source text, including rotated text, with a cover fallback for scans. Select handles selection; PDF text editing uses the Text tool, and arrow keys move selected objects (#368, #413, #422, #431).
- Flattening now offers resolution, color and compression controls plus an optional scanned appearance (#366, #426).
- Separated Transform and Color Correction, with live exposure, saturation and white-balance adjustments, zoom and pan.
- Undo and Redo follow Print in the default toolbar. Toolbar and overflow actions are dimmed and disabled when unavailable. Exported redacted copies open in an empty second pane or a new tab.
- Reorganized navigation with Comments, Attachments, Layers and Signatures panels, four sidebar positions and remembered rail order. Bookmarks and their children can be dragged into order; narrow layouts, horizontal scrolling and full titles keep navigation reachable (#391).
- Windows and split panes adapt to the current monitor and app scale. Windows contrast themes use system colors without grain or shadows; option groups use a single Tab stop and arrow-key navigation.
- Tabs match KillerShell's font, spacing, subtle corners, fading outline, larger close targets and New Tab button. Tab menus and shortcuts choose top or bottom placement, with bottom borders and dividers mirrored; 98SE bottom tabs keep Win98's top-left lighting. Black table headers match their content, and Blood, Greed and Cyanotic tabs use cream borders. About groups settings in two columns and can hide menu and tooltip shortcut hints.
- Silent installation supports per-user installs without elevation, bundles .NET in the Store package, detects Arm64 runtimes and rejects concurrent installs with useful error codes.
- Unified message and setup dialogs, kept actions visible in long forms, and simplified Table Export and About. Interface fonts now resolve from embedded files, including menus, tooltips and shortcuts.
- Updated theme contrast, selection colors and field presets. Light uses gray window surfaces, lighter document panes and white input fields; several dark themes use darker menus and bars to distinguish them from panes (#340).
- Every theme and accent uses the shared Killer Tools palette for each color, size and spacing value the family defines, so tabs, menus, buttons, captions and accent colors match the other Killer Tools apps.
- The window menu from the title bar or Alt+Space uses the shared Killer Tools menu, and opens at the window's corner on the correct monitor when the window is maximized.
- Ctrl+Q quits KillerPDF, as in the other Killer Tools apps, with the usual save and quit prompts. Close All Tabs moves to Ctrl+Shift+Q.
- The maximize button shows the restore glyph while the window is maximized, as in the other Killer Tools apps.
- The theme and language menus on the rail are the shared Killer Tools menus: they open in the corner of the document area, and a theme or accent change cross-fades.
- File dialogs use the shared Killer Tools picker, which shows image thumbnails in the icon view, and dialogs take the shared Killer Tools styles for text fields, drop-down lists, check boxes, sliders and menus.
- Modern menus and Search Tools results use readable accent-colored hover text; Customize Toolbar button rows have clearer hover contrast. Theme-menu hover fills have equal side insets, and About/Shortcuts edges follow gradient themes.
- Reduced Black film grain and refined checkbox ticks, radio alignment and file-picker styling. Popup textures cover their padding, sliders have tighter corners without square surrounds, and 98SE keeps classic bevels, compact fields and a gray document workspace.
- Wordmarks and headings use a subtle bevel in their own color, retaining shadows where enabled. Dark's red accent uses the brand red; the empty drop target uses corner brackets and aiming marks at 80% opacity.
- Simplified mobile website navigation, localized labels, improved contrast and Corpus layout, and added Store and related-app links. Updated Help, technical guides, shortcut references and application metadata.

## [1.8.91] - 2026-10-14

1.8.91 fixes a crash when opening the theme picker in the packaged app and updates a vulnerable cryptography dependency.

### Fixed

- Opening the theme picker and switching themes or accents no longer crashes the installed or portable app (#452).
- The bug report window uses the family text field and scrollbars, with grain clipped to the cards and a transparent scrollbar corner.

### Security

- Updated System.Security.Cryptography.Pkcs to 9.0.21 for GHSA-846f-f764-76mx and GHSA-2fmv-rv2c-59x7.

## [1.8.90] - 2026-10-14

1.8.90 improves saving, form printing, color selection, updates, and the family look.

### Added

- Added a Film Grain switch to the theme menu. It is on by default, and turning it off removes the grain texture from every surface.
- Added Ctrl+wheel sizing in the file picker and links from the shortcuts panel to the online guide.

### Changed

- Saving over a digitally signed PDF now asks first, because saving removes the signature.
- Tooltips and status messages read as plain sentences, and the Transform tooltip lists scaling, flipping and perspective correction instead of saying scaling is coming soon.
- The wordmarks use Punktype and Lacquer with a soft shadow on every theme, and the app, installer and website use Killer Sans in place of the typewriter font. The installer also matches the new family setup layout.
- Message, confirm, install and uninstall dialogs use the family setup dialog layout, with a notice icon, a larger Killer Sans heading, evenly sized buttons and the action button last. Dialog and installer action buttons are hollow in the accent color and fill with the button gradient on hover, instead of showing a solid block with hidden text.
- Hovered outline buttons and accent picker pills use gradients outside 98SE that start at the outline color and darken toward the bottom, and accent swatches lift on hover.

### Fixed

- A failed Save or Save As no longer damages the existing file, because the new copy is finished before it replaces the file.
- Unsaved annotations survive moving, reordering, duplicating and merging pages and removing a link.
- Fixed color picker crashes with gradient themes (#442, #443) and a crash when Windows blocks the text extraction library (#441).
- Release packaging signs the application and engine DLLs and checks real window startup (#444), and updates no longer lock the installation folder (#434).
- Save As and Extract Pages append .pdf when a different filename extension is typed (#450).
- Inserting a blank page works again, and dragging one page of a multi-page selection moves the whole selection.
- Search highlights, text selection and Crop land in the right place on rotated pages.
- Print previews and output include current form field edits without a save and reopen.
- 98SE annotation bars no longer block input at zero height, and 98SE document tabs line up with the tab strip.
- Opening the split pane keeps the window on its own monitor, sliding it left when needed, instead of widening it past the edge of a secondary monitor.
- Closing the split pane returns the window to the width it had before it opened, and a window snapped to half the screen stays snapped and splits in place.
- Toolbar buttons return to their normal height after switching away from Text under icons.
- Menus fade again, and menus, submenus, flyouts, the shortcuts panel and the language menu line up with their controls and screen edges.
- Corrected theme colors, wordmarks, footers and dialog controls, including Light/Yellow, 98SE Red and the cream Blood, Greed and Cyanotic accents. Accent-colored toolbar icons keep a dark halo on Light/Yellow.
- App and title bar icons stay sharp at fractional DPI and app zoom, and the title bar icon is slightly larger.
- The repair prompt reads as plain sentences in every language.
- Corrected Vietnamese website translations and theme look counts.
- Centered website logos, standardized fonts and spacing, refreshed Engine branding, and added a two-column Corpus layout.
- Corrected Help and Technical instructions, documentation navigation, current feature descriptions, and automatic Engine release facts.

## [1.8.80] - 2026-10-05

1.8.80 adds Ukrainian, Norwegian (Bokmål), and Brazilian Portuguese support, makes document tabs detachable, and improves large PDF handling and installation.

### Added

- Added Ukrainian localization.
- Added Norwegian (Bokmål) localization.
- Added Brazilian Portuguese localization.
- Added drag ordering for pinned places in the file picker.
- Added yellow and magenta accents to the neutral and 98SE themes.

### Fixed

- Prevented the app window from going black when minimizing and restoring (#415).
- Saved completed forms in PDFs with empty creation dates and unlisted fields.
- Opened PDFs whose cross-reference table contains valid objects beyond an incorrect trailer size (#406).
- Preserved Hebrew letter order when saving text placed on a PDF (#435).
- WinGet now requests elevation for its machine-wide installation (#439).
- Reduced page-link loading work for large PDFs (#438).
- Pasted multi-selected annotations now move together, and a pen click places a dot.
- Kept comparison controls visible in narrower windows and restored the Close button's full click area.
- Closing inactive tabs now preserves the active document and sidebar.
- Tool option checkboxes now change without flashing the annotation bar.
- Aligned the sidebar divider with the thumbnail edge and restored arrow cursors on window caption controls.
- Annotation bars now show an aligned hand cursor only over draggable areas.
- The installer and uninstaller have their own taskbar buttons, labeled "KillerPDF Installer" and "Uninstall KillerPDF", with the app icon.
- The portable package reports a start failure in a KillerPDF-styled dialog instead of a plain Windows message box.
- The Document Info text menu now follows the active theme.
- Improved text contrast across themes and accents, and replaced Delirium's red menu dividers with gray.
- Main window, dialog, and launcher title bar icons now use sharp size-matched images.
- Install and uninstall windows now show the film grain and the app icon in the title bar.

### Changed

- Document tabs now use complete 98SE geometry and themed drag previews, and can be moved into a new window without losing their live editing state.
- Reduced memory use when opening large PDFs.
- The installer now offers upgrade, reinstall, uninstall, or cancel when KillerPDF is already installed.
- Split the language picker into two columns for 19 locales.
- Menu rows now show accent text and icons on the theme's hover color.
- Selected states now use subtle gradients outside 98SE, Light buttons have softer gray borders, and yellow wordmarks match their accent.
- Ectoplasm menus and annotation bars now have softer borders.

## [1.8.71] - 2026-09-26

1.8.71 expands automation, improves printing, and makes installation more reliable.

### Added

- Added CLI commands for page rotation, deletion, reordering, blank-page insertion, duplication, document details, and text search. KillerMCP can also use every headless app operation.

### Fixed

- Chose the print dialog's initial orientation from the PDF while keeping the manual override (#432).
- Retried installation when Windows briefly keeps the previous version's files open (#434).

## [1.8.70] - 2026-09-24

1.8.70 introduces KillerPDF's four-digit version numbering, hardens releases, repairs difficult PDF editing and saving cases, and polishes comparison, tabs, localization, and other interface behavior.

### Changed

- Docked the comparison bar below the documents, connected it to the split divider, polished its accent-colored controls, and kept selected toolbar tools crisp.

### Fixed

- Hardened native library loading and release artifact verification.
- Preserved shapes and other annotations on retained pages when deleting PDF pages (#429).
- Preserved annotation position and orientation when saving PDFs whose page content leaves a transform active.
- Allowed PDFs with recursive Form XObject resources to be combined (#421).
- Kept text editing, selection feedback, and touchpad zoom reliable, including font changes, multiline entry, and region selection (#428).
- Restored split-view state and polished document tabs, flyouts, shortcut colors, footer and sidebar controls, and 98SE chrome.
- Kept localized toolbar captions and website Help key names complete and visible (#230).

## [1.8.61] - 2026-09-22

1.8.61 restores installation and automatic updates.

### Fixed

- Restored installable packages after application metadata drifted from compiled resources.

## [1.8.6] - 2026-09-22

1.8.6 restores reliable document viewing across display modes.

### Added

- Added Vietnamese application, installer, OCR, website, and engine documentation support. (Thanks @vuanhvu11982)

### Fixed

- Kept the KillerPDF icon visible on Windows 11 taskbar buttons throughout slower portable launches.
- Restored the document display after minimizing or switching back from another window (#415).
- Allowed page extraction to ignore malformed optional thumbnail images (#423).
- Preserved annotations during normal saves when cached page dimensions are unavailable.
- Refined Italian application and installer translations. (Thanks @bovirus)
- Localized Document Info metadata and keyboard map layer labels (#407).
- Kept localized Fit Page and Fit Width choices fully visible (#419).
- Preserved each document tab's saved scroll position while rebuilding its viewport (#399).
- Kept drawings and signatures aligned when saving or printing cropped pages (#418).
- Used the destination monitor for the first maximize after a cross-monitor drag (#363).
- Restored the full page display when switching to Continuous view or applying a fit command.

## [1.8.5] - 2026-09-14

1.8.5 improves saving, signatures, installation, and keyboard controls, and adds optional startup update checks.

### Fixed

- Completed remaining dialog and installer translations and refreshed the website guides.
- Moved the keyboard shortcut toggle to the footer beside the online guide.
- Evenly spaced About options, moved startup update checks to the bottom, and aligned Clear all Data with the top row.
- Corrected WinGet release manifests to run the installer and include the required desktop runtime (#386).
- Kept scroll and manual zoom settings independent between document tabs and restored them when reopening files (#399).
- Kept selected-page transforms when retained pages contain inconsistent font-width metadata.
- Standalone uninstall dialogs use the default Dark/Green theme, and installation errors use themed dialogs.
- Localized the document page count and Italian certificate label, and included the add-bookmark row when sizing the sidebar (#394).
- Used the destination monitor when calculating maximized client bounds during a cross-monitor move (#363).
- Refreshed legacy PDF file associations to open the installed app instead of the installer (#393).
- Corrected Italian translations (#395). (Thanks @bovirus)
- Restored saving markup to tagged PDFs while preserving their structure, and finished markup processing before overwriting the destination.

### Added

- Added startup update checks, enabled by default, with confirmation before updating and a shared toggle in About and the update dialog.
- Added Ctrl+R and Ctrl+Shift+R to rotate selected pages clockwise and counterclockwise.
- Added a keyboard shortcut toggle with an always-available Ctrl+Shift+K recovery chord (#405).
- Added page size selection with current-page, Letter, A4, Legal, and custom dimensions when inserting blank pages (#400).
- Added Open Containing Folder to document tab menus (#399).
- Added a `--batch-render` command that renders pages of a file or tree to PNG with a per-page timing log.

## [1.8.4] - 2026-09-06

1.8.4 addresses document closing, text editing, saving, footer behavior, and remaining diagnostic translations.

### Changed

- Added a clickable footer size display that cycles through pixel, inch, millimeter, and point dimensions (#364).
- Added output scale to Transform and image export DPI previews (#365).

### Fixed

- Restored title-bar controls, including the close button and logo zoom control.
- Registered the PDF handler as KillerPDF instead of the internal KillerPDF.App executable name.
- Preserved visible pixels when pasted clipboard images contain an empty alpha channel (#389).
- Preserved pasted images and other unsaved annotations when inserting blank pages (#388).
- Rendered the correct first page after opening or switching documents in Single, Two-Page, and Grid views (#378, #379, thanks @Ryokoxx).
- Allowed Document Info changes when PDFs contain malformed language metadata (#384).
- Allowed Transform to rasterize selected pages in tagged PDFs (#383).
- Restored reliable title-bar dragging and double-clicking from maximized windows (#380).
- Kept native window resize borders, preserved the visible Continuous position during resizing, and retained the custom caption (#372, #373, thanks @Ryokoxx).
- Kept comparison labels readable, preserved underscores in file names, and separated display, save, and working-copy paths (#370, #371, #376, thanks @Ryokoxx).
- Preserved JPEG compression when flattening, repairing, and importing image-based pages (#366).
- Prevented crashes from stale or repeated tab-close requests (#353).
- Kept the footer page number current during Continuous navigation and scaled footer controls with the interface (#354, #355).
- Preserved detected text sizes, identified unavailable font substitutions, and fixed Save Flattened crashes on edited tagged PDFs (#356).
- Preserved landscape page orientation and proportions when flattening rotated PDFs (#362).
- Removed a size limit that could prevent maximizing correctly after moving to a larger monitor (#363).
- Restored the Compare PDFs toolbar caption and kept its choices open when launched from the overflow menu (#360).
- Opened PDF comparison with equal document pane widths, excluding the sidebar (#359).
- Restored toolbar captions for fillable text fields and the measuring tool.
- Localized the remaining validation messages and audited interface text across all 15 languages. The localization gate now rejects hardcoded UI labels and tooltips (#227).
- Added installer file details and the installed size in Windows' program list (#361).

## [1.8.3] - 2026-09-02

1.8.3 improves tagged form editing, file selection, crash reporting, translations, and contributor guidance.

### Added

- Added name, size, and last-modified sorting to the file picker, with the selected order remembered between sessions.
- Added contributor guidance for code, documentation, and translation work.
- Portable builds now keep settings, signatures, swatches, and OCR models in a `KillerPDF-Data` folder beside the launcher (#327).

### Changed

- Engine NuGet packages now follow app releases automatically, with matching app and engine versions required before building or publishing.
- The footer now shows page size with direct view-mode and zoom controls (#301).
- Image export and Transform now show output pixel dimensions for the selected DPI (#310).
- First launch now uses a supported Windows display language instead of always starting in English (#322).
- Crash reports now use KillerPDF's themed dialog chrome and a clearer error summary layout.
- Grayscale Transform output now stores one color channel instead of three equal RGB channels (#324).
- Updated interface translations, including fillable-field and page-copy status messages (#227).

### Fixed

- Comparison now keeps both documents rendered when entering from another view mode. Scrolling and zoom stay synchronized, and missing-page notices stay readable at any zoom (#301).
- Comparison opens with each document fitted to its pane's width. Aligned the comparison bar's rounded corners and added theme grain to missing-page notices (#301).
- Save Flattened now stores fully black-and-white pages as compact 1-bit images (#323).
- File-picker names now show complete text in tooltips, and 98SE horizontal scrollbars match the theme.
- PDFs containing empty unsigned signature values now save and export normally.
- On the Sepulchre theme the theme picker's radio ring and dot no longer vanish into the row's hover highlight; they turn white with the label.
- Fillable text fields can now be selected, moved, resized, and deleted without rebuilding the document view (#307).
- Corrected the annotation-tool shortcut labels and added Fillable Text Field to the shortcut reference (#339).
- Fillable fields can now be added to tagged PDFs that organize pages as multiple top-level structure elements.
- Creating and filling a text field no longer visibly rebuilds the document view, and new fields start with a font size suited to their height.
- The Highlight bar now names its broad deletion mode as the annotation eraser instead of implying that it only erases highlights (#325).
- Light-theme annotation bars now use an opaque panel with distinct white input fields.

## [1.8.2] - 2026-08-31

1.8.2 continues the reliability work with a published, reproducible corpus baseline.

### Added

- Added a corpus page with public and private-suite coverage, benchmark methodology, and baseline results.

### Fixed

- Microsoft Office hybrid-reference PDFs now open correctly (#314, thanks Ryokoxx).
- Updated the German interface translation (#313, thanks Mr-Update).
- Corrected the context-menu zoom shortcut display from Ctrl+= to Ctrl++ (#312, thanks Mr-Update).
- Updated the Russian interface translation (#308, thanks 1mk3r).
- Text edits now save as opaque covers, so changed text still hides the original after reopening the PDF.
- Images no longer flip vertically when annotations are burned into the saved PDF (#311).
- Fillable text fields can now be selected and moved with the Select tool while remaining editable with a double-click (#307).
- Black-and-white Transform output now uses compact 1-bit image data during a normal save (#305).
- Transforming every page now rebuilds from the rasterized pages instead of retaining the superseded color image resources.
- Transform now finishes when a source PDF contains a malformed bookmark tree, dropping only the broken outline during recovery.
- Transform's color-mode list now follows the active theme, and its black-and-white threshold shows the selected value.
- PDF comparison opens in continuous view and keeps both panes at the same visible zoom (#301).
- Multi-column text highlighting now resolves the caret within the correct column.
- Nested dialogs now retain the active theme's grain texture.
- The remaining signature placement and annotation-selection status messages now use all 15 language resources (#227).

## [1.8.1] - 2026-08-29

1.8.1 fixes urgent 1.8 regressions and adds several focused page-management improvements.

### Added

- The Pages panel now supports Ctrl+A to select every page and Delete to remove the selected pages (#289, #296).
- OCR now recognizes every selected page and copies the combined text (#297).
- Russian is now available for the complete interface and downloadable OCR support (#293, thanks 1mk3r).
- The outline sidebar can now expand or collapse every bookmark branch at once.

### Fixed

- Completed the interface translations for all 15 supported languages (#286, #295).
- Document scrolling now follows the line count configured in Windows Mouse Properties (#301).
- Clicking or dragging the title-bar logo no longer crashes because of an invalid Windows entry point (#298).
- Damaged-file repair prompts now use the active interface language (#299).
- Tagged PDFs can now be added after untagged pages or other imported documents (#300).
- Transform now removes superseded page-image data so grayscale, black-and-white, DPI, and JPEG settings reduce the saved file size (#287).
- Transform now shows page-by-page progress during batch processing, and its 98SE quality controls no longer touch the scrollbar (#290, #291).
- The fillable text field tool is now localizable and supports selecting, moving, resizing, recoloring, and deleting fields (#295).
- Turning off two-sided printing now explicitly overrides printer-driver duplex defaults (#284).
- Measurement rulers and readouts now remain legible at fitted and multi-page zoom levels.
- Setup now closes legacy installations safely before upgrading, keeps installer failures inside themed notices, and repairs duplicate installation scopes without removing settings or PDF files (#285).
- The Help and How To page now explains every 1.8 tool and workflow, including PDF comparison, measurement, touch navigation, letter spacing, Transform batches and output controls, form-aware OCR, token signing, page transfer, packaging, all fifteen OCR languages, and The KillerPDF.Engine.

## [1.8.0] - 2026-08-28

KillerPDF 1.8 replaces its legacy PdfSharpCore document pipeline with an independently authored .NET 10 PDF document engine. It is responsible for reading, validating, authoring, structurally editing, and writing PDF files. PDFium remains KillerPDF's rendering and display backend, while PdfPig continues to handle text extraction.

### PDF document engine

KillerPDF 1.8 introduces The KillerPDF.Engine. Its detailed development history is maintained in [The KillerPDF.Engine changelog](engine/CHANGELOG.md).

### Added

- Dual-pane PDF comparison now opens a second document beside the original, synchronizes page navigation, zoom, and scrolling, highlights visual difference regions, reports changed-page percentages and dimension mismatches, and identifies pages present in only one document (#160).
- KillerPDF now builds separate standard and portable packages. The standard package uses a compact Dark-theme installer with the product identity rail, raised grain-textured content card, runtime detection, account scope, shortcut selection, verified installation, elevation, rollback, and launch completion.
- Digital signatures can use certificates backed by Windows-compatible USB tokens and now include an editable visible layout with template fields, live preview, page placement, dimensions, and text sizing (#125).
- Transform can now preview settings page by page, apply them to every selected page as one undoable batch, convert pages to grayscale or thresholded black and white, resample from 72 to 600 DPI, and use selectable JPEG compression (#173, #204).
- OCR can now use existing form-field geometry as recognition boundaries, apply numeric constraints, read comb fields cell by cell, honor maximum lengths, and validate close matches against choice lists. Plain OCR remains the default (#242).
- Multiple selected page thumbnails can now be dragged as one ordered block. PDFs and images can also be dropped at an exact position or merged directly after a selected page (#233).
- Pages can now be copied between documents in split view by dragging their thumbnails onto the other document or into its Pages panel. The panel follows the document under the cursor, and a translucent page preview with a count badge shows what is being dragged (#213, thanks MattVW).
- Text boxes now support adjustable letter spacing with live preview, spacing-aware wrapping, and matching PDF output for aligning characters with preprinted form boxes (#232).
- A measurement tool now draws a temporary ruler on any rendered page and reports distance in inches, millimeters, and PDF points alongside the rotated page size (#162).
- Italian is now available in the live language picker, with complete interface resources and matching Italian OCR support.
- Kazakh is now available in the live language picker, with complete interface resources and matching Kazakh OCR support.
- Touchscreen users can now pan the document viewport with one finger and pinch around a focal point to zoom in every page layout (#271).
- Dragging a page thumbnail now shows a theme-colored insertion line at the exact before-or-after drop position in the Pages sidebar.
- The Select tool now shows an I-beam only over selectable PDF text in every view while retaining the hand cursor over links (#221).
- Draggable controls now show open-hand and closed-hand cursors across annotation bars, the find bar, signature popup, page panning, stamp placement, and Transform perspective handles.

### Changed

- KillerPDF now uses its own .NET 10 document engine throughout the desktop app, command line tools, tests, and packaged builds. PdfSharpCore and its compatibility code have been fully removed.
- The standard installer now uses the .NET 10 Desktop Runtime, while the portable edition remains self-contained for offline use.
- Document undo is now recorded automatically for every successful serialized document mutation, including page deletion, insertion, reordering, cross-pane copying, forms, links, metadata, bookmarks, crop, and rotation. Undo and redo restore annotations and page rotations with the PDF, while a 20-action and 256 MB per-document history budget prevents unbounded memory growth (#266).
- Saving, exporting, flattening, printing, signing, and searchable OCR now use The KillerPDF.Engine while preserving Unicode text, transparency, rotations, form values, link targets, signatures, and annotation appearance.
- Page insertion, deletion, duplication, extraction, reordering, merging, and Transform replacement now preserve complete page and catalog structures through The KillerPDF.Engine, including forms, tags, bookmarks, named destinations, layers, attachments, and inherited page state.
- Document viewing and editing now share one immutable engine session for page geometry, metadata, forms, links, bookmarks, crop boundaries, rotations, and document lifecycle state.
- Opening, repairing, and importing difficult PDFs now preserve complete document graphs through the engine, with tolerant handling for encrypted files, damaged structures, unusual page sizes, and last-resort raster recovery.
- Command-line merge, extract, split, image export, flatten, print, OCR, decryption, and batch resave now use the same engine as the desktop app.
- Installed font discovery and TrueType Collection extraction now use an engine-oriented service while preserving Unicode burn-in and form appearance coverage.
- Saving edited fillable fields now embeds a compatible font when values contain smart punctuation, currency symbols, CJK, or other Unicode text instead of rejecting the save.
- Fillable choice fields now bind their displayed option and saved export value explicitly, so selecting another dropdown option updates the live field and persists the new value.
- Direct PDFium loading now uses explicit UTF-8 marshalling for document paths and passwords, preserving international characters instead of passing them through the Windows ANSI code page.
- Installed-payload verification now rejects files absent from the signed manifest, preventing untrusted assemblies in the application probing path, and its tamper test now exercises a same-length SHA-256 mismatch.
- Moving from a per-user installation to an all-users installation now removes the stale per-user `killerpdf:` protocol registration so it cannot shadow the Program Files handler.
- The all-users installer handoff now completes once and leaves the final installed-app relaunch to the portable UI, preventing duplicate restarts. Portable packaging also runs a disposable install smoke test (#238).
- Portable builds identify themselves with a `PORTABLE` upgrade badge linked to the installed release instead of offering to install their temporary self-contained payload.
- Portable cleanup now validates both process identity and start time instead of trusting a reusable PID, and legacy extraction markers retain a directory only when their recorded child still runs from that directory.
- Single-page and two-page views now accept one deliberate geared-wheel notch at a page edge while still suppressing momentum from the preceding content scroll; precision-wheel deltas continue to accumulate smoothly (#205).
- The shortcut help list is wider with more column spacing, and the visual keyboard localizes named keycaps while using guaranteed-readable action and heading text across dark themes (#230).
- The remaining reported signature, text-editing, install, publisher-verification, and text-cover unpair messages now use the active language resources instead of hardcoded English (#227).
- Fillable text fields now force the standard I-beam above the viewer tool cursor, keeping the insertion point and editable state visually clear while entering form text (#235).
- Engine validation failures now retain accurate public exception contracts, and OCR downloads propagate cancellation through the response stream.

### Fixed

- Typewriter text keeps its on-screen vertical position after saving, and clicking dotted or underscored blanks on flattened forms now creates an empty text entry box over the detected field instead of selecting the surrounding label (#273, thanks bel57).
- Repeated Unicode form edits now reuse any previously embedded KillerPDF font subset that covers the new value, even after an intervening Latin-only value or a different glyph set, so revisiting earlier form text no longer embeds another duplicate font program (#256, thanks Ryokoxx).
- Silent all-users installation now refuses with exit code 10 before writing any files when the .NET 10 Desktop Runtime is unavailable, and portable payload verification accepts the launcher's own identity marker while continuing to reject unrelated unlisted files (#275, #279, thanks Ryokoxx).
- Typst bookmark outlines now remain enabled and navigate correctly when an `/XYZ` destination uses the valid zero value for retaining the current zoom (#269).
- A portable launch that forwards to an already-running installed copy no longer takes over the `killerpdf:` protocol handler, and portable copies no longer shadow a valid installed handler (#267).
- Push-button form appearances remain visible in the interactive viewer, bounded list-box appearances stay inside their field rectangles, and multi-select choice values now load, display, edit, and save as complete selections (#245).
- Shipped builds no longer run a dead Costura-only pdfium startup check. The new `--verify` and `/verify` commands validate every installed payload file against `payload.manifest` on demand, covering the complete installation without adding launch latency.
- Application shortcuts such as Save, Save As, Find, Print, Open, tab commands, and F1 through F12 now remain available while a fillable form field or typewriter box has focus, while ordinary typing and standard text-editing shortcuts stay inside the field (#237).
- Duplicating a page now keeps the new copy selected in both the sidebar and active viewer after the rebuilt page tree and deferred layout finish loading.
- Merge now validates each input with The KillerPDF.Engine and routes unreadable PDFs through the same lossless repair, import repair, and raster recovery sequence used by Open and drag-drop.
- Selected rows in the file dialog no longer apply a dark text-stroke effect inside the yellow selection background, keeping filenames crisp and undoubled.
- PDF parsing now accepts qpdf-compatible stream lengths while safely rejecting oversized cross-reference and object streams, reused tree nodes, malformed shared form fields, and repeated structure elements.
- Link annotations now include the print flag required for PDF/A-4 annotation conformance.
- The About card's update button now keeps readable text on hover and uses the correct beveled button treatment in the 98SE theme.

## [1.7.5] - 2026-08-22

KillerPDF 1.7.5 is a small maintenance release that closes several visible annotation, scrolling, shortcut, theme, and localization regressions. It keeps the faster scrolling introduced in 1.7.4, makes Transform trustworthy with freshly placed text, and gives the text annotation toolbar a cleaner two-row layout.

### Added

- Shift+mouse wheel now scrolls wide pages horizontally, using the same scrolling path as a tilt wheel (#209, thanks Ryokoxx).
- Ctrl+B, Ctrl+I and Ctrl+U now bold, italicize and underline while you are editing a text box. They were listed in the shortcuts for weeks without ever being wired up.
- Hungarian OCR completes the twelve-language OCR catalog, so every language available for the KillerPDF interface now has a matching downloadable recognition model.

### Changed

- The text annotation toolbar now uses a deliberate two-row layout: font above size, text color above fill color, and text opacity above fill opacity. It is taller but substantially narrower, with each lower control aligned beneath its corresponding upper control instead of leaving Fill Opacity stranded on an accidental wrapped row.
- The sidebar moved from Ctrl+B to F9, and moving it left or right from Ctrl+Shift+B to Shift+F9. Ctrl+B was documented as bold and as the sidebar at the same time, and it was the sidebar that answered. F9 was the one function key with nothing of its own to do: the four view modes still have F5 to F8, and the wheel over the view still cycles them.
- The current-page span badge now casts a small shadow beneath its rectangle, while its text remains independently rendered and crisp. The 98SE theme keeps the badge flat with the rest of its classic chrome.

### Fixed

- Rotating a page now keeps upright text boxes, images, and signatures inside the new page bounds. Their centers still follow the rotated sheet, but an item near any shrinking edge is clamped against the post-rotation frame before it can become invisible and unrecoverable off-page. Regression coverage includes both A3 orientations and both turn directions (#169, thanks terada-d).
- Fast wheel scrolling in Single Page and Two-Page views no longer carries its remaining momentum into an accidental page change at the edge. Scrolling keeps its existing speed; changing pages requires a deliberate second wheel gesture (#205, thanks 1mk3r).
- Transform now commits an active text box before building its preview, so text placed immediately before opening Transform is included in both the preview and the transformed page.
- Grid zoom now updates every page seam in one layout pass, so the pages no longer resize first and then visibly settle one border at a time as their refreshed bitmaps arrive.
- Switching themes, accents, or languages with an annotation or crop bar open now rebuilds that bar completely in both split panes. This fixes controls retaining colors from the previous theme, including the light-theme mismatch, and keeps code-built crop labels, tooltips, and buttons current without reopening the tool.
- Nine dialogs, including the install and update prompts, now preserve their intended line breaks. The strings carried the breaks but not the attribute that stops XAML collapsing them, so adding more had no effect (#231, thanks bovirus).
- Shortcut key and mouse names, including Ctrl, Shift, Home, End, Delete, Click and Scroll, are now translatable in all twelve languages. The list and visual keyboard are generated from one shared table, fixing the missing Alt+M entry and inconsistent navigation descriptions while preventing the two views from drifting again (#230, thanks bovirus).
- Shared dialog buttons now translate OK, Cancel, Yes, and No, including the custom color picker (#227, thanks Mr-Update).
- Recent files now translate the `missing` label instead of leaving it in English (#227, thanks Mr-Update).
- Annotation copy, paste, and delete confirmations now use the active language and the correct singular or plural message (#227, thanks Mr-Update).
- Search now translates its empty, error, summary, navigation, and close messages. Its result field is wider so longer translated states are not clipped (#227, thanks Mr-Update).
- OCR model downloads now translate their progress and cancellation hints, including multi-model downloads, and flatten/export progress is translated as well (#227, thanks Mr-Update).
- The portable launcher now publishes cleanly with the .NET 10 SDK without trying to copy an unused binding-redirect configuration file.

## [1.7.4] - 2026-08-21

KillerPDF 1.7.4 keeps the convenience of one portable download while installing as a normal multi-file application, cutting initial startup time substantially. This release also fixes annotation rotation, form fields on comma-decimal locales, installation scope, and a range of viewer, dialog, and localization problems. Hungarian localization and page image export are included as well.

### Added

- "Export page as image" on the Pages panel's right-click menu, including multi-page selections (#207, thanks 1mk3r).
- Hungarian (hu-HU) localization, the twelfth interface language, in the language picker as "Magyar" (PR #214, thanks CsokiHUN).
- Hide the toolbar from its right-click menu or Alt+M, and full screen no longer sits over other applications when you switch away (#215, thanks Subjuntivos).
- Translations can be tested in a normal install and reload on every save of the file; TRANSLATING.md has the steps (#211, thanks bovirus).
- The page badge fires on grid scrolling and names the visible span (#197, thanks Ryokoxx).

### Changed

- KillerPDF now remains one portable download while installing as a normal multi-file application. The portable EXE carries one compressed, verified payload and cleans up its temporary files after use; installed shortcuts launch the inner app directly, avoiding Costura extraction and reducing measured first startup by about 40% on the development machine (#189, thanks ags1234). The new package is also roughly 34% smaller than the previous woven EXE.
- Builds no longer risk the net48 CS8336 attribute collision introduced by compiler-generated polyfills (PR #218, thanks Ryokoxx).

### Fixed

- Printing now composes and spools on a dedicated thread, keeping the progress window responsive throughout large jobs (PR #228, thanks Ryokoxx). Print layout choices are frozen when the job begins so keyboard input during preparation cannot change N-up grouping or skip or duplicate pages.
- Rotating a page no longer deletes the document's unsaved annotations; they now turn with the page (#169, thanks terada-d).
- Form fields saved on systems whose decimal separator is a comma (German and most European locales) now get valid appearance streams; they previously came out blank or garbled with repeated, re-wrapped text in other viewers and in print, flatten, and export, thanks Thomas.
- Print, flatten, image export, and thumbnails no longer draw a form field twice when its stored appearance disagrees with the regenerated one.
- Installation scope is now guarded end to end: a per-user install cannot sit beside an all-users install, existing dual installs are detected with an offer to remove the inactive copy, converting to all-users removes the older per-user copy, and machine-wide uninstall requests administrator access instead of reporting success after permission failures.
- The Open dialog no longer crashes where Explorer's Quick Access cannot be read, such as under Wine and CrossOver; the pinned folders and drives still list (#210, thanks Ximelay).
- Opening a PDF from Explorer while KillerPDF is still starting no longer crashes; the file now opens once the window is ready (#202, thanks tgv123456).
- Dropping a damaged PDF on the Pages panel now offers the same repair the Open dialog offers, instead of silently ignoring the file (#203, thanks 1mk3r).
- After an install relaunch or split-pane session restore, the sidebar now attaches the active pane's thumbnail cache before the first visible frame instead of remaining blank until the user clicks a pane.
- Snapping, maximizing, or restoring the window keeps the split panes' proportions, and a sidebar you closed stays closed when a tab loads its document.
- Grid view no longer drops its last column into the next row at certain pane widths.
- In grid view, drawing on a page or clicking one of its annotations now selects that page, as a plain click already did.
- Image pickers (Insert Image, image signatures and stamps, watermark) now return to the last folder an image was picked from, instead of wherever the last PDF was opened.
- Dragging the title bar downward restores a maximized window from anywhere along the bar, including over the logo, on every theme (#206, thanks 1mk3r).
- The page list's top and bottom edge fades are restored on every theme except 98SE, which deliberately has none. Switching away from 98SE now explicitly restores them instead of carrying its zero-opacity setting into the next theme.
- The empty-state recent-files panel now responds to ordinary window resizing, hiding before it crowds the drop target and returning when the pane has enough room.
- The theme and language tooltips are no longer all caps, the VIEW shortcut category matches the other headings, and the zoom shortcuts read Ctrl++ instead of Ctrl+=, in every language (PR #216, thanks Mr-Update).
- The "Show current file size" shortcut description is translated in every language (#217, thanks Mr-Update).
- Unsigned local development packages can now exercise the complete install path, while public release launchers retain a non-bypassable digital-signature requirement.
- The hardcoded English strings identified during 1.7.4 development were translated in all twelve languages, including dialog titles, file-picker filters, error and confirmation dialogs, status messages, busy overlays, and the default DRAFT watermark text. Polish also gained the seven newest theme names (#227, thanks Mr-Update).
- The annotate settings bars (text, draw, highlight, line, shape) now reflow in single-row groups on a narrow window or split pane; anything that would need a third row collapses into an overflow chevron, least-used controls first.
- A render failure partway through streaming grid tiles no longer strands the remaining pages blank; the failed page is skipped and the stream retries once.
- Grid view opened in an unfocused split pane now fills the pane width instead of keeping a surround margin and showing a horizontal scrollbar.
- A print page range ending in a huge number no longer freezes the app, and a range matching no pages now says so and disables Print instead of spooling the whole document (PRs #222 and #220, thanks Ryokoxx).
- Checkbox labels now wrap instead of clipping in languages with longer text, and dropdown lists respect their intended maximum height (PRs #224 and #225, thanks Ryokoxx).
- The print preview's scrollbar and chevrons now follow the theme, and visiting the 98SE theme no longer leaves its gray chip color behind on other themes (PR #219, thanks Ryokoxx).
- The color picker's OK button is readable at rest on every theme; it previously only showed its label on hover, and its Cancel button and remaining tooltips are now translated (#227, thanks Mr-Update).
- On the 98SE theme, the color picker now wears the classic caption bar and raised window frame with beveled buttons, code-built dialogs are square-cornered, and the annotate settings bars dock as flush full-width toolbar bands with the proper 2px bevel instead of floating with a thin misdrawn edge and leftover film grain.

## [1.7.3] - 2026-08-15

1.7.3 corrects theme accents and restores the missing visual preview in image-selection dialogs.

### Fixed

- The active tab's ring and underline now follow the chosen accent color; they stayed on the theme's base color under any other accent, on every theme.
- Image-selection dialogs now include a live preview pane for image import, image signatures, image stamps, and Insert Image.

## [1.7.2] - 2026-08-15

KillerPDF 1.7.2 completes the split-pane viewer refactor and builds on it with seven new themes, Polish localization, book layout, Levels, expanded print controls, per-pane night mode, and a substantial round of rendering, memory, form, and interface fixes.

### Added

- Added 98SE, Ectoplasm, Decay, Mourning, Sepulchre, Delirium, and Malaise themes.
- The print dialog has paper size and paper source selectors, and its settings are organized into collapsible PRINTER, LAYOUT, and OUTPUT sections (#186, thanks demo1866 and adeit).
- Two-Page view has a book layout option: the cover page displays alone, so facing pages pair like a physical book (#193, thanks TeutonJon78).
- Comb text fields are supported: typing is capped at the cell count and the saved value places one character per printed box, like Acrobat (#158, thanks flywire).
- Clicking the status line shows the open file's size for a moment, then restores what was there.
- Text selection follows columns: dragging down one column of a two-column PDF no longer sweeps the neighboring column, and copied text comes out in column order (#185, thanks twtscurry30-ai).
- The Transform tool has a LEVELS section with black point, white point, and midtone controls for rescuing pale, hard-to-read scans. It applies the correction like the other Transform options (#174, thanks 1mk3r).
- Night-mode invert is per pane in split view: the moon flips only the focused pane, and its rail icon follows pane focus.
- Polish (pl-PL) localization, the eleventh interface language, in the language picker as "Polski" (#191, thanks Fresta24).

### Changed

- The page number shows in a corner badge that slides away when the view settles, replacing the tooltip that followed the cursor (#197, thanks Ryokoxx).
- The Outlines sidebar opens with top-level bookmarks visible and deeper levels folded, and expand/collapse choices now stick across tab switches and edits instead of re-expanding everything.
- Keyboard access and context-menu hints were audited for 1.7.2: the file-size action has Shift+F4, and applicable menus now show icons and shortcuts.

### Fixed

- The re-sharpen pass renders at device resolution instead of twice it, sharply cutting memory use on large documents, and re-renders on DPI changes (#189, PR #194, thanks Ryokoxx).
- The page bitmap cache is now budgeted in bytes (~160 MB per tab) instead of a fixed page count, cutting the other large share of memory on big documents (#189, thanks ags1234).
- Saved highlights now use the Multiply blend mode, darkening the paper behind the text instead of washing the text out with an opaque rectangle (#200, thanks playerbhr).
- The picker radio's selected dot is centered in its ring (PR #198, thanks Ryokoxx).
- The theme flyout no longer jumps when switching to or from a theme without accent swatches (#199, thanks Ryokoxx).
- Reopening a file restores its last manual zoom level (#201, thanks kilasuelika).
- Resizing split panes in grid view no longer blanks the grid and rebuilds it page by page: the stretched tiles stay visible and get their bitmaps swapped in place.
- Exported images carry the chosen DPI in their metadata instead of always reporting 96, in both the GUI export and the CLI (#188, thanks GruNostalgia).
- Dropping PDFs or images onto the Pages sidebar appends their pages to the open document (#172, thanks 1mk3r).
- Form field text no longer shows a ghost "shadow" copy behind it: the viewer stopped baking field appearances into the page bitmap underneath the live field overlays, thanks Thomas. Print, flatten, export, and thumbnails still include them.
- Rotating a page that was opened with a non-zero /Rotate no longer swaps its MediaBox on save, which permanently clipped the content. Fixed in the vendored PdfSharpCore, whose landscape media-box flip fired on read pages (#184, thanks terada-d).
- Documents opened from Explorer get keyboard focus immediately, so arrows and Page Up/Down work without clicking the window first, and horizontal scrolling from a touchpad or tilt wheel now pans the document (#196, thanks Subjuntivos).
- Double-click text editing now maps PostScript font names (ArialMT, TimesNewRomanPSMT, Helvetica) to the installed Windows family, so edited text keeps its font instead of falling back to the default (#187, thanks fo-bo).
- Machine-wide installs register the killerpdf:// handler for all users, and it now appears in Default apps under link types (#183, thanks adeit).
- Themes are entirely owned by the KillerPDF repository again. The project no longer imports a private sibling `KillerUI` folder or overlays its resources at runtime, so a standalone clone contains every theme resource it builds and displays.
- Completed the PDF viewer extraction so split panes keep independent documents, tabs, pages, tools, selections, and sidebar positions.
- Various UI and theme consistency tweaks, including clearer Black-theme surfaces and controls, consistent floating-bar borders, legible accent buttons, and balanced film grain across the themes.

## [1.7.1] - 2026-08-04

1.7.1 fixes the latest reported crashes, rendering problems, installer registration, file navigation, and editing issues, while adding perspective correction and app-link support.

### Added

- Transform can now correct trapezoidal perspective distortion in pages photographed at an angle. Turn on perspective correction, drag four corner handles onto the photographed page outline, and Apply converts that quadrilateral into a straight rectangular page at the full transform resolution. The correction composes with rotation, deskew, scaling, and flipping in the same operation (#175, thanks 1mk3r).
- KillerPDF now registers a `killerpdf://` link handler for the current user, laying the app-side foundation for the planned Chrome extension. A `killerpdf://open?url=...` link can hand a public HTTPS PDF to KillerPDF whether the app is closed or already running; downloads are size-limited and rejected unless their contents begin as a PDF. The registration refreshes itself when the executable moves.
- Open and Save dialogs now return to the last folder successfully used for that kind of operation, unless the caller deliberately supplies another starting folder. The places rail also brings in the user's pinned Windows Explorer Quick Access folders alongside KillerPDF's own editable pins, while avoiding duplicate entries (#178, thanks sheafitzek).

### Fixed

- Fit Width and Fit Page are now remembered as the preferred fit for subsequently opened PDFs, so users on smaller screens no longer have to switch from Fit Page every time, thanks Thomas.
- Owner-restricted encrypted PDFs with malformed linearization tables now pass through KillerPDF's tolerant PDFium cleanup instead of being retried through PdfSharp's fragile read-only parser. This fixes the array-index error that prevented the Fritzbox 4060 manual from opening, thanks Thomas.
- Reopening a PDF no longer reapplies a raw zoom saved for a different window or monitor size, which could make the document appear enormous or tiny. KillerPDF keeps the saved page and view mode but fits the document to the current window, with Grid returning to a predictable three-column layout. Perspective correction's corner handles now retain their drag capture across child controls and release reliably, and applying the correction immediately redraws the edited page even when the current zoom does not change.
- Multi-line highlights now follow the reading direction of Persian, Arabic, Hebrew, and other right-to-left text. The first selected line extends left from the starting point and the last line extends right to the ending point, while left-to-right documents keep their existing behavior. Direction is detected per line, so mixed-language pages work without a document-wide setting (#170, thanks playerbhr).
- Installing KillerPDF for everyone now registers its PDF handler for the whole computer instead of writing it into the elevated administrator's personal registry. Every account can now find KillerPDF in Open With and Default apps, with the shared registration pointing at the Program Files copy; each user still chooses their own PDF default (#176, thanks adeit).
- The keyboard-shortcut list now uses the available window width instead of squeezing both halves into a narrow fixed card. Longer translated descriptions have room to remain visible, wrap cleanly on smaller windows, and sit level with the shortcut text in both columns (#177, thanks Mr-Update).
- The mouse wheel now moves the file picker's multi-column list horizontally, so folders and files beyond the right edge can be reached without dragging the bottom scrollbar. The folder tree's wheel works too, scrolling vertically normally and horizontally while Shift is held. The shared picker fix applies to Open, Save, image import, signatures, certificates, and every other file-selection flow; icon and details views keep their normal vertical wheel scrolling.
- Text annotations, highlights, stamps, ink, and filled form fields already stored in a PDF now appear in KillerPDF and survive printing, flattening, image export, page transforms, thumbnails, and repair rasterization (#141, thanks zenfas). PDFium does not paint annotation appearance streams unless explicitly requested, so every pixel-producing path silently omitted them. Enabling Docnet's annotation flag was not safe because it creates and destroys a form-fill environment while its page remains in use, corrupting PDFium state and crashing on a later native call. KillerPDF now renders through its direct PDFium layer, owns the form callback memory for its full native lifetime, paints both ordinary annotations and interactive widget appearances, then immediately closes the form, page, and one-shot document together. The reporter's five-page D&D Beyond file from #179 now exports and flattens with its filled values and multiline fields intact, without the native teardown crash (#179, thanks hsnopi).
- Annotations and stamps now save in the right position on PDFs that already carry a native page rotation when they are first opened (#169, thanks terada-d). The 1.7.0 fix read only KillerPDF's temporary rotation map, but that map is not populated until a page operation performs a temporary save and reload, so annotating an already rotated file and saving it immediately still treated the page as unrotated. Burn-in now falls back to the page's own `/Rotate` value, every newly opened document clears the previous document's temporary rotation map, and saving removes a malformed CropBox that extends outside its MediaBox instead of preserving contradictory portrait and landscape dimensions. Tests cover the reported invalid page boxes and preservation of a valid inset crop.
- Filled form fields now generate complete appearance streams, including the required stream length, multiline layout, and WinAnsi text encoding (#180, thanks Ryokoxx). This keeps entered values visible and readable in PDF viewers that strictly validate field appearances, resolving the damaged-file warning, missing line breaks, and replaced punctuation reported in #179 (#179, thanks hsnopi).
- Double-clicking bold or italic PDF text to edit it no longer turns the replacement into regular text (#182, thanks fo-bo). PDF text usually carries its face styling inside the embedded font name, such as `Helvetica-BoldOblique`, rather than as separate bold and italic properties. The detector cleaned those suffixes off to find the font family, then explicitly reset both style flags before opening the editor, so the formatting was lost before the first keystroke. Font detection now separates the family from its bold and italic face, applies both to the live edit box, and carries them into the replacement annotation when it is committed. Focused tests cover subset font names and regular, bold, italic, and combined faces.
- Clicking a page no longer crashes with "'∞' is not a valid value for property 'Height'" (#181, thanks lachlan-00). The page click rebuilds every annotation and form overlay, and malformed geometry could reach a WPF Width or Height property without being checked. WPF refuses NaN and infinity, so one bad form rectangle or a legacy saved signature with zero canvas dimensions took down the whole viewer during the redraw. Form rectangles and every sized annotation are now checked before they reach WPF; invalid form widgets are skipped, old signature dimensions fall back to the standard canvas size, and the render layer has a final guard for malformed persisted annotations.

### Changed

- Transform's Rotate, Scale, Flip, Skew, and Perspective sections now collapse like the Stamp dialog, keeping the sidebar compact while still allowing every control to remain in one window. Rotate opens initially and the less frequently used sections stay folded until needed.
- Refined six German labels and shortcut descriptions for more natural and consistent wording (#150, thanks Mr-Update).

## [1.7.0] - 2026-08-01

KillerPDF 1.7.0 introduces split panes, with two documents side by side in one window. It also replaces every stock Windows file dialog, adds a themed system menu and picture-aware night mode, saves non-Latin scripts correctly, and places annotations accurately on rotated pages.

### Added

- Split pane: F10 shows two documents side by side in one window. Each pane is a card of its own, and the focused one carries an accent ring so it is obvious which pane the toolbar, sidebar and page list are acting on. Click either pane to move focus. The boundary between them has a handle on each side: grab the left one to size the left pane or the right one to size the right. Neither pane can be squeezed below a readable width. F10 closes the split again, and the rail button's icon follows along: a pane pushed out will open, while one pulled back in will close. Each pane has its own tab strip, but the shared toolbar, sidebar, and page list follow whichever pane has focus. Drag a tab from one pane's strip to the other to move it across. On a maximized or snapped window, F10 splits the space evenly instead of squeezing the second pane to its minimum.
- Every Open and Save dialog is KillerPDF's own now, instead of the stock Windows one: the same themed window as the rest of the app, with a places rail, a folder tree, list/icon/details views, sortable columns, pinnable folders and recent locations. That covers opening and saving PDFs, merging, extracting pages, flatten, image export, image import, signature and certificate picking, OCR output and the zip export - including picking several files at once where that applies. Shared with the other Killer Tools apps, so the file dialog looks and behaves the same across the family.
- Install for everyone on this computer. The Install button on the portable badge now opens a confirmation with two choices: add a desktop shortcut (on by default, as before) and install for all users (off by default because it needs an administrator). An all-users install puts KillerPDF in Program Files with a Start menu entry for every account, and removes the per-user copy so there is a single entry in Add/Remove Programs rather than two. Declining the administrator prompt leaves the app running portable exactly as it was. A `/silent` switch performs the machine-wide install with no interface for winget, Chocolatey, and RMM deployment. This matches Killendar and KillerShell. PDF file associations are still registered only for the current account; an all-users install does not change what PDFs open with for anyone else.
- "Confirm before opening links" is back, on the About card beside the recent-files toggle. It asks before a link in a PDF opens in your browser, and it is off by default so links stay immediate unless you want the check. The prompt's own "Don't ask again" now simply switches the same option off, so the two can no longer disagree. The setting had no home after the Settings panel was dissolved; About is where the safety and data-hygiene controls live.
- Ctrl+Shift+W closes every tab except the current one, alongside Close Tab on the tab's right-click menu - both now line their keyboard shortcuts up in a real column instead of each item sizing its own.
- Right-clicking the title bar (or Alt+Space) shows a themed system menu that matches the app instead of the stock white Windows one. Same items, same behavior, in all ten languages.

### Changed

- Internal: the document view is now a self-contained control rather than part of the main window - the page rendering, zoom, annotations, text editing, crop, forms, links and text selection all moved into it, about 8,700 lines. Every function moved verbatim, verified line by line against the previous version, and no behavior change is intended. This is groundwork for showing two documents side by side in one window.
- The document area is a rounded, lifted card like the rest of the Killer Tools apps, instead of a squared pane running flush into the window edges: rounded corners, an 8px inset on its outer side, and a real drop shadow that falls across the status bar. The sidebar's five-dot gripper is gone, replaced by the family divider - a thin line that lights up in the accent color when you hover or drag it. Full screen still fills the display edge to edge.
- Night mode no longer inverts pictures (#135, thanks dmantisk). Photos and figures keep their real colors while the page around them goes dark, matching the behavior requested from Okular. Right-click the moon (or press Shift+N) for "Invert images too" if you want the old full inversion back. This is useful on scanned documents, where the whole page is one image. Night mode only changes what you see on screen: saving, printing and exporting still produce the document's original colors.
- The Settings panel and its gear are gone: every section moved to where the thing it configures lives, matching the rest of the Killer Tools apps. Theme and language are flyouts on new rail buttons (below the night-mode moon, with a ? button for the shortcuts overlay); the theme flyout stays open across a pick so themes can be compared.
- Toolbar appearance is a right-click menu on the toolbar itself, and it is two independent choices now instead of one list of five: icon size (small/large) and text placement (none/beside/under/text only) - so large icons with captions is finally possible. Fresh installs default to large icons with text underneath; existing installs keep their setting. Ctrl+Shift+1-6 pick the options directly.
- Internal: the codebase has been reorganized into the Killer Tools family layout - document logic in service classes, the About/CLI/OCR/search features behind controllers, the window partials under Shell/. Every moved function is verbatim and no behavior change is intended; the repo root now holds only the entry files.
- New app icon. The old document icon with the red bar across the bottom now marks PDF *files*, so a KillerPDF window and a PDF sitting in a folder are no longer the same picture. Explorer caches icons aggressively, so a PDF may keep showing the old art until the cache refreshes.
- View mode is a rail button wearing four view tiles, one per layout: click for a flyout (each mode with its F-key beside it), roll the wheel over it to step through the views, or press F9 to jog from the keyboard - F5-F8 still jump straight to one, and Ctrl+, is retired. All the new shortcuts are on the F1 overlay, in all ten languages.
- Internal: the tab strip and split-pane drag/focus model were rewritten to match KillerShell's implementation, the family's reference for both, replacing the original hand-built version.
- The sidebar's left/right choice sits at the bottom of the sidebar's right-click menu, which now opens from any part of the sidebar; Ctrl+Shift+B flips the side, pairing with Ctrl+B's collapse.
- The content pane's border is a shade lighter in every theme, so the edge between the pane and the chrome reads more clearly - the same value the other Killer Tools apps use.
- The prompt offering to make KillerPDF your default PDF viewer is translated now; it was English-only in every interface language.
- The sidebar's page list fades into the background at its top and bottom edges while there are pages scrolled past them - the same treatment KillerShell's folder tree and the killerpdf.net sidebar use. Each fade ramps in over its own height as a row slides under it, so nothing pops, and neither shows when the list is flush at that end.

### Fixed

- Japanese and other non-Latin text no longer saves as empty boxes (#168, thanks terada-d). The editor is a Windows text box, which quietly borrows glyphs from any installed font, so what you type always looks right; the save path resolved a single font and wrote a box for every character that font lacked. Two things were wrong. Nearly every CJK font on Windows ships as a collection file (Yu Gothic, MS Gothic, Meiryo, YaHei, JhengHei), and the save path could not read collections at all. Even picking a Japanese font by hand did not help. Nothing checked whether the chosen font could carry the text either. KillerPDF now reads collection fonts, and when your font cannot render something it picks one that can, preferring the same faces Windows itself falls back to. Your own font is always used when it covers the text. This affects Bengali, Korean, Chinese, Thai, Arabic and Indic scripts too, and applies to page numbers and watermarks as well as placed text. Embedded fonts are subset, so a line of Japanese adds tens of KB to the file rather than the whole typeface. If nothing installed can draw a character, KillerPDF now says so when the text is placed and lists the unsupported characters. This rare case can happen when one box contains two non-Latin scripts or the PC has no font for the requested script.
- Punctuation shortcuts work on keyboard layouts that need Shift for those characters (#153, thanks Mr-Update). Shortcuts were matched by key position, which is a US-layout assumption: on a German keyboard "?" lives on Shift+ss and "=" on Shift+0, so Ctrl+? and Ctrl+= pressed keys the app was not listening for, and the extra Shift broke the match a second time. Zoom and the shortcuts overlay now respond to the key that TYPES the character, whatever position it occupies, so they work on German, French, Nordic and other layouts rather than being fixed one at a time. The shortcuts overlay also prints the spelling that is right for the keyboard in use instead of always showing the US one.
- Annotations and stamps are no longer burned into the wrong frame on a rotated page (#169, thanks terada-d for a report that diagnosed it down to the line). A page's rotation is deliberately kept outside the working document, so the canvas you draw on is in the rotated frame while the save path writes into the page's own unrotated one - and the save path was never told the angle. Anything placed on a quarter-turned page came out rotated 90 degrees from where you put it, offset, and scaled on swapped axes, which also squeezed text boxes narrow enough to wrap after almost every character. Stamps had the same fault, so page numbers and watermarks landed in the wrong corner and disagreed with their own preview. The rotation now travels with the burn, in the editor and in the background flatten that print uses.
- The app-size readout parked itself on the status bar. Rolling the wheel over the logo wrote "App size N%" into the footer behind a short hold, which existed so the chrome resize could not stomp the message with its own page and zoom status the same frame. When that hold expired nothing repainted the line, so the readout stayed put until the next page change, tool switch or open happened to write over it. It is transient now. Each notch rewrites the readout and restarts a five second timer, and the status line goes back to what it was showing before the first notch when the timer expires. The hold is unchanged and still only covers the same-frame stomp. If something else wrote a status after the hold lapsed the restore is skipped, so a real message is never replaced by a stale one.
- Editing a line of text could collapse it to 3pt (#163, fixed in #165, thanks Ryokoxx). The font size was read from the size written in the content stream, which is only the visual size when the text matrix does not scale - a generator that emits `/F1 1 Tf` and applies the scale through the matrix reported 1, and the replacement text hit its lower clamp. The point size is used now, falling back to the old value and then to the line-height estimate, since the point size can be zero on fonts with no usable metrics. Covered by tests that pin both spellings.
- Rotating a quarter-turned page by a few degrees no longer squashes it back to portrait (#167, thanks japsmits). The transform rendered the page with its rotation but sized the result from the unrotated page box. On a landscape page, that disagreement stretched the result vertically to fit the old portrait shape. The page dimensions now follow the rendered orientation in both page-size modes.
- Ctrl+0 and Ctrl+1 did not reset the zoom to a true 100% (#154, thanks Ryokoxx). The internal zoom level scales each page's layout box, and outside Continuous that box is the render-dimension bitmap rather than the page's natural width - so asking for 1.0 landed near 200% in Single, Two-Page and Grid. Absolute zoom requests now convert through the same display factor the zoom dropdown presets already used, so 100% means 100% in every view mode.
- A signature dropped onto a fill-in form field is no longer hidden behind it (#156, thanks Peter5164). Redrawing a page paints the annotations first and then restores the interactive field overlays on top of them, so anything placed over a field vanished underneath it. The field overlays now sit below the annotation layer; they stay clickable, since annotation visuals never intercept the mouse.
- The page-number tooltip now shows on every page in every view mode (#151, thanks Mr-Update). It was only ever set on the secondary page tiles, so Single and Continuous had none, Two-Page only showed it on the right-hand page, and Grid started at page 2.
- Text edit could not pick up a line's font when the letter data left the name blank (#166, thanks Ryokoxx). The fallback read the font name off the word, which joins its letters' names into one string ("Helvetica Helvetica Helvetica ..."), so nothing could resolve it and the edit box landed on the default font - the same result as having no fallback. It reads the letter's name only now.
- The odd/even page filter never reached the print job (#159, thanks Ryokoxx). The preview and the sheet count both read the filtered page list, but the print path re-parsed the typed range on its own and so printed every page in it. All three now walk the same list, and "print odds, flip the stack, print evens" works as intended.
- A link annotation with no /Subtype entry no longer aborts the pre-save link-border strip with a NullReferenceException mid-save - it is skipped like any other unreadable annotation. Surfaced while the scrubs moved to their service class; the old code dereferenced the missing entry before checking it.
- Picking a color with the screen eyedropper and pressing OK could silently throw the pick away - the tool then kept drawing whatever color last got through, which read as "shapes ignore the color I chose". The eyedropper opens a second modal window inside the color dialog, and closing that inner window could corrupt the outer dialog's OK/Cancel result, so a real OK came back as a cancel. The dialog now reports its committed color through its own flag instead of trusting that result. The eyedropper button also gained a proper hover and a lit armed state while the crosshair is active, and no longer shows the crosshair cursor just for hovering it.

## [1.6.6] - 2026-07-23

KillerPDF 1.6.6 is primarily a bug fix release. Most importantly, it corrects form fields that appeared in the wrong place on non-A4 documents. It also remaps tool hotkeys, adds Remove Password, and includes several menu, keyboard, and interface improvements.

### Added

- Remove Password in the Save dropdown (#149, thanks dmantisk): saves the open document back over the original with its password protection dropped - available whenever the file needed a password (or carried owner restrictions) to open. KillerPDF already strips encryption at open time because the editing pipeline cannot modify encrypted files in place, so every save has always written an unprotected PDF; this makes that behavior a visible, deliberate action, and regular saves of a previously protected file now say so in the status bar instead of dropping the password silently. In all ten languages.

### Changed

- Tool hotkey remap - the digits again mirror the toolbar left to right, with Shapes slotted in (breaks some muscle memory; the letter keys are unchanged): V = Select (the Photoshop / Illustrator / Figma convention; its old digit went to Text), 1 = Text, 2 = Highlight, 3 = Line, 4 = Shapes, 5 = Draw, 6 = Image, 7 = Signature, 8 = Crop, 9 = Transform, 0 = Stamp. The toolbar buttons reorder to match (Highlight now before Line, Shapes between Line and Draw), and the Shapes tool has a keyboard shortcut for the first time. The shortcuts overlay (both views), tooltips, and the help page follow.
- Invert document colors moved from Ctrl+I to the bare N key (night mode), freeing the conventional italic chord: Ctrl+B / Ctrl+I / Ctrl+U now toggle Bold / Italic / Underline while typing in a text box, matching the text bar's B/I/U buttons. Listed in the shortcuts overlay in all ten languages.
- Esc now steps down instead of straight out. With nothing left to cancel, it first returns to the Select tool, Acrobat-style, and only a second Esc exits the app as before. The Highlight tools' hint on a page with no text layer now points at the deliberate rectangle path: "No text here. Shapes is on 4." The message is translated into all ten languages.
- The right-click menus caught up with 1.6.5's menu polish: every item in the page, annotation, sidebar-thumbnail, and background context menus now carries its icon in the left gutter, matching the toolbar's glyph for the same action - and page rotation gets a proper mirrored CW / CCW pair.
- The page sidebar now starts collapsed when no PDF is open because an empty workspace has no thumbnails to show. It opens when a document loads and collapses again when the last document closes. The empty page-number box and "/ -" that used to sit in the sidebar header are also hidden until a document is open.

### Fixed

- Interactive form-field overlays sat in the wrong place on any document that is not A4-sized - shifted down and slightly wide, worst near the top of the page, while the page itself (and every other viewer) drew the fields correctly. PdfSharpCore's page.Width getter, which the link layer touches on every render, silently converts the parsed /MediaBox array into its internal rectangle type; the field parser's array read then came up empty and fell back to a hardcoded A4 page size, so only A4 documents lined up. The field parser now reads both representations and walks the page-tree inheritance chain for /MediaBox and /CropBox. Found through the brochure: the shipped copy is A4, so the bug was invisible until a US Letter rebuild put every field about 40 points adrift.
- The Document Info shortcut label showed mojibake in Spanish, Bengali, and both Chinese interfaces - the same double-encoding repaired for Japanese in 1.6.5 (#136). All four now render their real text.
- Exported JPEGs no longer come out as black pages, and exported PNGs no longer carry a transparent background (#148, thanks Ryokoxx). PDFium leaves unpainted background pixels fully transparent. The JPEG encoder dropped that alpha channel and kept the zeroed color underneath, so most PDFs rendered solid black through `--to-image --format jpg` and the new Export pages as images dialog. Exports now composite over white by default, which also keeps the needless full-page alpha channel out of flattened PDFs (`--flatten` and Save Flattened). A new `--transparent` flag on `--to-image` keeps the raw alpha for PNG output when transparency is actually wanted.
- The Password Required prompt now matches the rest of the app, with a wordmark title bar, a dark film-grain card, a themed password field, and Open and Cancel buttons. It replaces the stock white Windows dialog and native chrome.

## [1.6.5] - 2026-07-22

### Added

- Shapes tool: rectangle, ellipse, and free-form polygon markers, each with an optional fill. Box keeps the classic drag-a-filled-rectangle gesture the highlighter used to have; ellipse and polygon are closed outlines that move, resize, flatten, and print like any other drawing. Freeform places points click by click - click the first point (its target lights up when you are close) or double-click to close, Esc cancels, Backspace removes the last point. The tool shares the draw bar's color, size, and opacity, with a mini-shape sub-mode picker and a Fill toggle.
- Export pages as images (#132, thanks KaneLeung): a new entry in the Save dropdown renders pages to PNG or JPEG files at a chosen DPI (24-1200, default 150) with an optional page range, through the same pipeline as the CLI's `--to-image`. Pending annotations and stamps are burned in, in-app rotations are honored, and files land as `<name>-page-001.png` next to the base name you pick.
- Odd/even page printing (#134, thanks superaustingao): a new selector under Pages offers All pages, Odd pages only, and Even pages only. It filters the chosen page range, and the preview follows along. Print the odds, flip the stack, then print the evens for manual duplex on printers without a duplexer.
- Invert document colors (#135, thanks dmantisk): a moon toggle at the bottom of the sidebar rail (or Ctrl+I) renders the document with inverted colors for dark-mode reading - the icon lights in the accent while active, and the choice is remembered across launches. Display only: saving, printing, exporting, OCR, and the sidebar thumbnails all keep the document's true colors.
- App-wide size control for accessibility, the KillerNotes way: the title bar now shows the app icon next to the wordmark. Scrolling the mouse wheel over that logo scales the toolbar, sidebar, and tab strip in fine steps from 70% to 250%. Ctrl+Shift with the plus or minus key adjusts it from the keyboard, and Ctrl+Shift+0 resets it. The setting is remembered across launches. The document pane is deliberately untouched: app size and page zoom stay separate controls, so scaling the chrome never changes what the page looks like. It uses a layout scale so UI text stays sharp, and the title bar and footer stay fixed so the logo never moves out from under the cursor.
- Recent-files privacy controls (#146, thanks Bolle1987): a Clear list link on the start screen's Recent panel (matching the one already in the Open dropdown), and a "Don't remember recently opened files" toggle in the About window next to Clear all Data, where the data-hygiene controls live - turning it on also empties the existing list, so nothing about your documents persists on a shared machine. Translated into all ten languages.
- Czech (cs-CZ) localization (#138, thanks jiri-ops): the tenth interface language, a full translation following Czech Windows/Adobe conventions, in the language picker as "Čeština" - with Czech ("ces") joining the OCR language catalog, downloadable on demand like the rest.

### Fixed

- Page numbers and watermarks are now written into the saved PDF when they are the document's only markup (#147, thanks Mr-Update). Every save path burned the stamp layer only when the document also carried an annotation. As a result, stamping a clean document produced a PDF with nothing on it.
- Stamps can be removed again (#145, thanks Mr-Update). Unchecking both Page Numbers and Watermark disabled the Apply button, so once a document had stamps there was no way to turn them off - applying with both sections off is exactly how they are cleared, and is now allowed whenever the document already has stamps.
- Fixed a crash when opening Stamp or Transform, or saving a page with a multi-line text annotation (#142, thanks TrNguyen20; root cause and fix from Ryokoxx in #144). The burn silently used justified alignment, whose draw path dereferenced the empty line-break blocks produced by a newline. Burned text is now explicitly left-aligned, finally matching the editor once a line wraps. The vendored formatter also skips line-break blocks and no longer flings blocks off the page on single-word justified lines. The typeface behind a text box resolves lazily, so a font can still fail at first draw on a machine missing that face. In that case, the draw falls back to the stock font and then skips only the failing annotation. A failed preview burn renders the page without its annotation layer instead of taking down the app.
- The pre-save signature scrub tripped a NullReferenceException on every save of a document with no form fields (a fresh blank document, most PDFs without forms) - swallowed silently in release builds, but it aborted the scrub early and broke into any attached debugger. Absent dictionary entries like a missing /AcroForm are now treated as "not there" instead of dereferenced.
- Bookmarks that point at named destinations now resolve (#143, thanks Ryokoxx). PDFs from HTML-to-PDF generators (wkhtmltopdf underneath most invoice and statement tools) write outline destinations as names looked up through the catalog, which the outline loader did not handle - Debug builds popped an assertion dialog and Release builds left the bookmark silently dead. Resolution now falls back to the same name-tree walker the link layer already uses.
- The sidebar page thumbnails, outline tooltips, and grid-view tooltips always said English "Page N" regardless of the interface language (#137, thanks jiri-ops) - the labels are now real localized strings in every language, and they update immediately on a language switch.
- Japanese: repaired a garbled Document Info shortcut label (mojibake) and tightened the About wording (#136, thanks coolvitto).
- Fresh clones build again without manual repair: an explicit .gitattributes rule keeps EOL normalization away from the vendored third_party sources (#140, thanks Ryokoxx), belt and braces on top of the earlier re-encode.
- The Shapes tool strings and the outline's "(untitled)" placeholder existed only in English and Czech - the other eight languages showed blank tooltips and labels there. All ten languages now carry the full string set, verified key-for-key against English.

### Changed

- Text selection now flows with the text (#127, thanks Ryokoxx): dragging with the Select tool tracks the actual run of characters in reading order, browser-style - across lines, paragraphs, and (in continuous view) across pages. A plain click still selects annotations, and drags that start on empty page keep the classic box select, so scans and annotation multi-select behave as before. Ctrl+A now shows real per-line selection on the page.
- Highlight, Strikethrough, and Underline follow the text the same way: drag over words and the markup hugs each line instead of laying down one rectangle. One gesture produces one grouped annotation per page - it selects, moves, deletes, and undoes as a single unit. On pages with no text layer the tools show a status hint instead of silently drawing a box; the highlight eraser keeps its rectangle.
- Black theme: the on-page selection color was a stray royal blue; it is now a readable dark green matching the theme.
- The form-field font-size stepper is now an "inline flyout" - a new style for controls that float on the document itself: a translucent rounded pill that drips down from the field being typed in, follows it through scrolling and zoom, flips above it at the bottom of the pane, and solidifies on hover. Subtle enough to sit on a legal document without being in the way, and it can no longer collide with the draw/text bars or the toolbar.
- Menu polish: dropdown items can carry icons in the gutter the check column always reserved (Save, Open, and OCR menus got them), and the OCR "Use High Quality Models" toggle now keeps the menu open, refreshing its checkmark and the per-language "(download)" labels in place.
- Tooltips now show their keyboard shortcut everywhere one exists, in all ten languages: the whole tool palette carries its single-key hint (V select, T text, H highlight, D draw, L line, I image, G signature, C crop, R transform, S stamp), and the invert and app-size controls show Ctrl+I and Ctrl+Shift+=/-/0. The shortcuts overlay's list view also caught up with the keyboard view: Ctrl+Shift+Z (redo), Ctrl+Shift+Tab (previous tab), and F2 (rename bookmark) are listed now.
- Collapsing and expanding the sidebar is now a smooth slide instead of a snap: the panel glides shut over a quarter second with the thumbnails holding their size (clipped, not squished), and the document settles in a single crisp pass afterwards - the same pipeline a splitter drag uses.

## [1.6.4] - 2026-07-17

### Added

- Full command-line interface: `--merge`, `--extract-pages`, `--split`, `--decrypt`, `--to-image`, `--flatten`, `--print`, `--ocr`, `--version`, and `--help` run headlessly with meaningful exit codes, work while the app window is open, and reuse the exact pipelines the GUI runs (merge link rewriting, pre-save scrubs, lossless PDFium decrypt, rotation-safe 150/300 dpi rasterizing, searchable-PDF OCR with on-demand language download). See the Command Line section on the help page.
- Bookmark editing in the sidebar Outline panel (#133, thanks alivio-israu): add via the row at the top of the tree (named in place), inline rename, child bookmarks, reorder, retarget, and delete - with Ctrl/Shift multi-select, Delete and F2 keys, delete all, and full Ctrl+Z undo. Hidden on read-only files.
- Redo: Ctrl+Y (or Ctrl+Shift+Z) re-applies undone actions - annotations, text edits, stamps, clears, and document-level operations alike. Any new edit clears the redo chain, and redo history is kept per tab.
- Jump history: Alt+Left / Alt+Right and the mouse back / forward buttons retrace bookmark, link, jump-box, and Home/End jumps, browser-style.
- Keyboard view in the shortcuts overlay (F1): a visual keyboard with every bound key lit and color-coded by category. Toggle LIST / KEYBOARD in the header (the choice sticks), click a layer or hold Ctrl / Shift / Alt to preview it, and hover a lit key for its action. Follows the active theme and language.
- More conventions from the big viewers: Home / End jump to the first / last page, Ctrl+1 / Ctrl+2 / Ctrl+3 set actual size / fit width / fit page, and the Menu key or Shift+F10 opens the right-click menu at the current selection (keyboard accessibility).
- Japanese OCR language (`jpn`), downloadable on demand like the rest - the OCR language list now covers the same nine languages as the interface.
- Command-line batch mode: `KillerPDF.exe --batch-resave <input> <output> [--log report.csv] [--quiet]` resaves a single PDF or a whole folder tree headlessly through the standard open/save pipeline, with per-file OK/SKIP/FAIL reporting. Built for the validation harness.
- Standards-conformance validation harness (`validation/`): `Compare-VeraPDF.ps1` diffs two veraPDF batch reports (corpus baseline vs a `--batch-resave` output tree) and flags any file whose validation outcome a KillerPDF save changed. Verifies that saving through KillerPDF does not degrade PDF/A conformance.

### Changed

- Shortcut remap: About moved from F2 to F12, and Document Info moved from F12 to F4 (Ctrl+D also works, matching Acrobat/Foxit/Sumatra's Document Properties). F2 now renames the selected bookmark in the Outline panel, the Windows rename convention. Settings gained F9 (Ctrl+, also works, the VS Code / Windows Terminal convention), and F3 / Shift+F3 step to the next / previous search match from anywhere (F3 opens search when it isn't). Pressing a dialog shortcut while the shortcuts overlay is open dismisses the overlay first. The shortcuts overlay and the help page keyboard map follow.
- Keyboard shortcut hints audited app-wide: menus now show their shortcut dimmed at the right edge wherever one exists (OCR, close tab, bookmark rename/delete, and more), the help tooltip advertises F1, and missing tooltip hints were added in all nine languages (OCR Ctrl+Shift+O, sidebar collapse Ctrl+B, grid view F8).
- Continuous view: clicking a page no longer snap-scrolls its top to the viewport. Clicks in the document are for tools and selection only, and the current page follows the viewport as you scroll - the convention the big viewers use. The sidebar, jump box, links, bookmarks, and page keys still jump as before (#128, thanks Ryokoxx).
- German translation refinements: Dokumentinfo, Zuschneidebereich for CropBox, Entf for the Delete key (thanks Mr-Update, #126).
- The sidebar tab is labeled OUTLINE (singular) in English, matching the other languages.

### Fixed

- Resaving a PDF no longer reduces its PDF/A conformance. The PDF library (PdfSharpCore, MIT) is now vendored under third_party/ with six patches: no Producer/Creator stamping into an imported document's Info dictionary, no /ModDate rewrite at open, no transparency /Group injected into every page, stream /Length now always matches the spec's byte count (empty streams included), boolean values written as the spec's lowercase true/false keywords, and the debug-only verbose file layout removed. Found by the new veraPDF validation harness across a 2,900-file corpus.
- Intermittent hard crash (native heap corruption) while scrolling or clicking through a document, most visible on annotation-heavy pages: KillerPDF's direct PDFium calls (link extraction, encryption stripping) could land at the same moment as a background page render inside PDFium, which is single-threaded. Every direct call now holds the same lock the render path uses. Diagnosed from a 1.6.3 crash dump showing two threads inside PDFium at once.
- Saving a PDF that carries a digital signature kept the old signature value even though any edit breaks its digest (which must cover the entire file), so strict validators rejected the result. Saves now strip dead signature values and the matching /Perms entry; the signature fields themselves are kept.
- Saving over the open file failed with "being used by another process" on PDFs whose pages carry annotations but no links readable by the primary parser (typically fillable forms): the cached PDFium link handle was holding the file open. It is now released before every save (#129, thanks Peter5164).
- Opening a PDF whose page tree parses to zero pages crashed Continuous view with an out-of-range page index; it is now guarded (#130, thanks demo1866).
- Bookmark titles in password-protected PDFs showed as mojibake (a stray BOM prefix followed by garbled characters) instead of their Unicode text - most visible on Chinese outlines. Titles the parser hands over raw are now re-decoded for display (#133, thanks alivio-israu).
- Grid view never tracked the current page while scrolling, so the statusbar counter, the page jump box, and the page a new bookmark targets could all point at a page long since scrolled away. Grid now follows the tile nearest the viewport center, like Continuous.

### Security

- Image codec library SixLabors.ImageSharp updated from 1.0.4 to 2.1.13, clearing all seven published advisories against the old version (denial-of-service and out-of-bounds issues in image parsing). Image import, clipboard paste, and signature images all pass untrusted files through this library.

## [1.6.3] - 2026-07-12

### Changed

- Links open directly again: the confirm-before-opening prompt and its Settings row are off for now.
- When both document scrollbars are visible, the vertical bar now runs the full pane height and owns the corner.

### Fixed

- Switching from Grid to Continuous view kept the grid's scrollbar overrides, clipping zoomed pages with no horizontal scrollbar. Continuous now restores its own scrollbar setup.
- Closing with unsaved changes stacked two prompts. Confirming "close without saving" now counts as the quit confirmation, and the prompt defaults to No so a stray Enter can't discard new work.
- Saving any PDF whose pages had no crop box silently planted a zero-size /CropBox on every page, which Adobe rejects with a "page dimensions out-of-range" error - the real reason merged Google Docs exports failed in Acrobat but opened in Chrome. Page boxes are now read without touching the document, and every save strips degenerate crop boxes, so re-saving a file damaged by 1.6.x heals it (thanks Richard Lam).
- The quit prompt no longer appears when no documents are open - an empty window just closes.
- Saving any PDF that has no bookmarks silently corrupted the file's structure (a dangling /Outlines reference). Strict viewers refused the file with a repair prompt, and the repair stripped fillable forms. Saves are now clean, and the repair path first tries a lossless PDFium re-save that preserves forms and bookmarks, so files damaged by older builds recover intact (#103, thanks Peter5164).
- Two-Page mode: arrow keys, PgUp/PgDn, and the wheel's edge page-flip now move one spread at a time instead of one page (#120, thanks eddardburger).
- Selection boxes drawn with the Select tool could get stranded on screen until the app was restarted. They are now removed from the layer they actually live on, and closing a file sweeps any stragglers (#121, thanks TaBnLd).
- High memory use on large documents (#122, thanks RoyYang567): the per-tab page-bitmap cache is now capped to a window of pages around the viewport, closing a tab compacts the heap so RAM visibly drops, and Continuous view only holds bitmaps for pages near the viewport - a 243-page image-heavy PDF now costs a few hundred MB instead of climbing past 7 GB.

## [1.6.2] - 2026-07-11

### Added

- Page Up / Page Down navigate to the previous / next page regardless of what has focus. Page reordering stays on the toolbar Move Up / Move Down buttons (#117).
- Japanese (ja-JP) interface translation, selectable from the language picker (#118, thanks coolvitto).

### Changed

- Footer/status bar tightened to match the killerpdf.net statusbar: 4px shorter with larger text, and the corner grip dots now stay visible when the window is maximized or snapped.
- Ctrl+scroll zooming is smooth: each wheel notch zooms by a constant 10% ratio, the view scales instantly while the wheel is moving, and the crisp high-resolution re-render happens once when the wheel rests. Precision touchpads glide proportionally.
- Up / Down arrows now scroll the view like the mouse wheel, flipping pages at the top or bottom edge. Left / Right and PgUp / PgDn remain hard page jumps.
- Status-bar and dialog messages that were still shown in English now follow the selected language across all nine locales.

### Fixed

- Switching view modes now cross-fades instead of cutting instantly, with no intermediate-frame flashes.
- The in-app self-updater now reads `SHA256SUMS.txt` from the release assets instead of the repo at the release tag, so the hash can no longer drift from the binary and fail the update's checksum.
- Importing images with broken DPI metadata (common in WhatsApp photos and some scans) produced pages Adobe Reader refuses to display; imported image pages are now kept within Adobe's supported 3-14,400 point range (thanks Richard Lam).
- Saving a document that already contains out-of-range pages now offers to scale them to a supported size; the pages keep their look and proportions.

## [1.6.1] - 2026-07-01

### Added

- On quit with documents open, KillerPDF asks whether to reopen them next launch, with a "remember my choice" option (#105).
- Enter and Esc now confirm and cancel dialogs (#111).
- Right-clicking the Open, Save, and OCR toolbar buttons opens their dropdown menu (#109, thanks Ryokoxx).
- Copies and custom Scale in the print dialog are numeric fields with an up/down spinner, arrow-key and wheel stepping (#109, thanks Ryokoxx).
- The print dialog remembers the last printer, orientation, color, and two-sided choice (#109, thanks Ryokoxx).
- Improved German translation (#114, thanks Mr-Update).

### Changed

- Mouse wheel scrolling is faster in all view modes and the page sidebar.

### Fixed

- Continuous view stays sharp when zooming in and on high-DPI displays; visible pages re-render at a higher resolution (#85).
- Open menu: the remove (X) button on each recent-files entry was clipped off the right edge of the dropdown; it now stays inside the frame.
- Crash when saving a freshly merged or imported PDF (#112).
- Save failing with "Cannot retrieve stream length"; the file is now recovered automatically (#106).
- Startup crash on older Windows 10 / .NET Framework builds (#101).
- Toolbar dropdown carets (Recent files, Save, OCR) missing on Windows 10 (#104, #108, thanks again Ryokoxx).
- Extra copy when printing multiple copies on some printers (#83, #107).

## [1.6.0] - 2026-06-27

### Added

- Tabbed documents: open several PDFs at once, each restoring its page, zoom, and view mode. Drag tabs to re-order.
- OCR built into the single exe (Tesseract): OCR a whole page or a dragged region to the clipboard, Make Searchable PDF (an invisible text layer over the scan), and Extract All Text to a .txt or .md file. A language picker downloads extra languages on demand, with an optional high-quality model toggle.
- Digital signatures with a cloud certificate (Certum SimplySign): reusable signatures and initials, click-to-sign form fields, and a movable Signatures popup that remembers its position.
- Transform tool: rotate in 90-degree steps or by a fine angle, scale, flip, and straighten a crooked scan by drawing a line along anything that should be level, all with a live preview. Annotations on the page follow the transform.
- Annotation tools: Line tool plus refreshed draw and highlighter bars, each with its own color, opacity, and width; resizable, word-wrapping text boxes (double-click to re-edit) with an optional whiteout background fill.
- Select tool moves and resizes any annotation, Shift+click to multi-select, marquee-selects across page boundaries, and reopens an annotation's bar to restyle it in place.
- Full RGB color picker on every swatch row: saturation/value square, hue strip, RGB/hex inputs, a screen eyedropper, and an editable palette.
- Print options: scale, position, margins, pages per sheet, color / black-and-white, and two-sided.
- Page-number stamping from the right-click menu (start value, format, position, size) as one undo.
- Drop a folder or .zip archive onto the window to open the PDFs and images inside, choosing to merge them into one PDF or open each in its own tab.
- Document Info dialog (F12): view and edit a PDF's title, author, subject, keywords, and creator metadata.
- Recent files: a dropdown by Open (last 10) and on the start screen, plus a Save / Save As dropdown; each entry carries its real Windows file-type icon.
- Keyboard shortcuts for tools, views, and panels (F1 shortcuts list, F2 About, Ctrl+V paste, Esc to close, F5-F8 view modes, F11 fullscreen...); the overlay lists them all and links to the full online guide.
- Full-screen mode (F11): hides all chrome so only the document fills the monitor, with a black fade in and out.
- Per-field font size while filling text fields, baked into the saved PDF.
- One-click update from the About dialog when a newer release exists.
- Toolbar style picker: small or large icons, text beside, under, or only.
- Sidebar is resizable and can be placed either left or right, with the collapse toggle, splitter, and Settings flyout mirroring to match.
- Accent colors (red, orange, green, teal, blue, purple) for the Dark, Light, and Black themes, each remembered independently.
- "Clear all Data" link in the About window to wipe settings, downloaded OCR language models, and temp files.
- Bengali, Turkish, Simplified Chinese, German, and French translations (contributors akib-h #79, mrantikadev #76, KaneLeung #82, Dtrieb & Gevlug #93, Thalis-fr #95).

### Changed

- Visual refresh: new logo, wordmark, app and PDF-file icons, fonts, and colors throughout.
- Blood, Greed, and Cyanotic use darker chrome with a lighter document pane; the signature windows are fully themed and reload on theme change.
- Settings is now a slide-out accordion (Language, Theme, Toolbar, View Mode, Sidebar) that stays open after a pick.
- Crop tool rebuilt as a single docked, slidable bar matching the annotation bars.
- Text-over-text editing drops an opaque cover (fill sampled from the page) with an editable box on top; the pair can be unpaired, and image-only pages get a manual cover and box.
- Unified the page-rendering pipeline so annotations, search highlights, and tools behave identically across Single, Continuous, Two-Page, and Grid views.
- Grid and Two-Page pages render sharper on high-DPI displays.
- Restored sessions load tabs lazily, and placed images no longer re-decode while being dragged.
- Save Flattened opens the source PDF once instead of per page (Issue #68).
- Internal refactor: the ~15,000-line MainWindow code-behind split into ~40 focused partial-class files, no behavior change.

### Fixed

- Prints now rasterize at a true 300 DPI instead of the preview's ~140, so output is sharp; the preview itself renders lighter and only the pages being printed are re-rendered at full resolution, keeping memory in check on large files (Issue #83).
- Printing and Save Flattened no longer crash on documents PdfSharpCore can't reopen; they use the same repair fallback as Save.
- Opening an encrypted PDF or repairing a damaged one runs on a background thread instead of freezing the window.
- A manually-closed PDF no longer reopens on next launch (Issue #75).
- Form fields appear and fill in every view mode, align on pages with an inset CropBox or offset origin, and size their text from the field's own /DA.
- Grid view: the wheel keeps scrolling after a zoom or column change, page jumps fit correctly (Issue #78), and annotations commit to the page they were drawn on.
- Undo removes one item per press; a held Ctrl+Z no longer fires several at once.
- Clear All Annotations clears every view mode as one undo; right-click Clear Page Annotations targets the correct page.
- Search waits for a pause in typing before running; the Outlines panel scrolls and no longer auto-expands every branch.
- Pressing Esc during a long OCR, repair, or flatten operation asks whether to cancel instead of closing the window.

## [1.5.1] - 2026-06-14

### Fixed

- PDFs that opened fine in browsers and Acrobat/Foxit but failed in KillerPDF with "Unexpected EOF" now open. PdfSharpCore rejected them during parsing; KillerPDF now falls back to re-saving the file losslessly through PDFium (which reads them) and opening that copy (Issue #72).
- Files opened from UNC / network shares (including the WSL `\\wsl$` filesystem) are now copied to a local temp before opening, avoiding partial-read failures on network filesystems.
- Grid view now renders every page, and tiles stream in progressively as they render instead of blocking until the whole document is done. Grid was previously capped at the first 26 pages, so longer documents stopped loading partway through.
- Ctrl+Scroll in grid view no longer re-renders every page when the zoom is already at its limit (the column count cannot change), which made large documents reload pointlessly.
- Lowered the minimum zoom from 10% to 5% so grid view can pack more columns (useful for wide/landscape pages) and single-page view can zoom out further.
- Removed a stray horizontal scrollbar (a thin green line) that appeared across the bottom of grid view; grid fits its columns to the window and no longer scrolls sideways.

### Changed

- Save Flattened PDF now rasterizes across multiple CPU cores. PNG encoding runs in parallel; the PDFium render step is serialized because the library is not thread-safe. Large documents flatten faster and the UI stays responsive (Issue #68).

## [1.5.0] - 2026-06-14

### Added

- Localization support (Issue #53 / contributor leox243). Language selector in Settings panel. Ships with English (en-US), Spanish (es), and Traditional Chinese (zh-TW). Theme names, zoom dropdown, fit-mode status, and keyboard shortcut overlay all update with the selected language. Contributor guide at `Strings/TRANSLATING.md`.
- Continuous scroll view mode. Opens all pages in a single vertical strip with progressive async rendering. Page number and sidebar thumbnail track automatically as you scroll.
- Two-page view mode. Displays two pages side-by-side (primary + one secondary). Editing tools are available in this mode.
- Re-edit placed text by double-clicking it with the Select tool. The text re-opens with its current content, size, and color; the size dropdown and color swatches restyle it live while editing.
- Per-monitor DPI v2 support. Window and page re-render correctly when dragging between monitors with different scale factors.
- Zoom +/- toolbar buttons and keyboard shortcuts (Ctrl+=, Ctrl+-, Ctrl+0, Ctrl+Scroll).
- Crop tool improvements (Issue #15): editable CropBox coordinates, page range apply, TrimBox sync, rotation-aware coordinate conversion, draggable confirm bar.
- Settings persistence - window size, zoom, and fit mode saved/restored on launch (Issue #69).
- Global crash handler with structured log files and recovery dialog.
- About dialog (click the version label in the status bar).
- Authenticode install gate, downgrade protection, and pdfium.dll integrity check.
- Theme system: Dark, Light, High Contrast, Blood, Greed, and Cyanotic themes with live switching and settings panel (gear icon)
- Grid view zoom fits a whole number of pages across the window. Ctrl+Scroll steps through column counts (3, 4, 5 and up) and the grid opens at three pages across.
- Built-in print dialog with working print preview. Replaces the Windows print dialog (which showed "This app doesn't support print preview") with a themed dialog that previews each page and exposes printer, orientation, copies, and page-range (for example 1-3,5) settings.

### Changed

- Continuous scroll is now the default view mode for new installs.
- View mode order in Settings: Continuous, Single Page, Two-Page, Grid.
- Settings and keyboard shortcut overlay borders widened to 2px for better visibility.
- Text tool size value is now interpreted as points. A size of 14 renders and exports as roughly 14pt instead of about 5pt of internal render units.
- Placing an image now switches to the Select tool with the image selected, so you can immediately drag to reposition or use the corner handle to resize instead of the next click reopening the image picker (matching signature placement).
- Extracted SignatureStore and SearchService into Services/ with unit tests (KillerPDF.Tests).
- Encrypted PDF temp files written to `%LOCALAPPDATA%\KillerPDF\Temp\` instead of `%TEMP%`.
- Reopens last file on startup; ESC closes the app when no overlay is active (Issue #69).
- Grid view mode moved from a toolbar toggle to the Settings panel alongside Theme and Language. Four modes: Single Page, Continuous, Two-Page, Grid. Selection persists across sessions.
- Switching to Single or Two-Page view fits the page to the window, Continuous opens fit-to-width, and Grid opens at its column-fit default, rather than carrying the previous mode's zoom level.
- Annotation toolbars (text and draw size/color) now appear at the top-right under the toolbar buttons instead of the top-left.
- Four corner resize handles on placed images and signatures. Drag any corner to resize with the opposite corner held fixed. Handles are larger and render at the same on-screen size in every view mode.

### Fixed

- Stale debug string appearing in status bar after Fit Width in single-page mode.
- Text edit box closed when changing the font size, because the size dropdown took keyboard focus and triggered a commit. Focus moving into the size or color bar no longer commits the edit.
- Crop confirm bar was scaled down with page zoom, making it unreadable at low zoom levels. Selection rectangle improvements.
- Save Flattened PDF now runs on a background thread (Issue #68).
- Cropped pages rasterize at CropBox size instead of document-wide maximum (Issue #68).
- Temp files cleaned up on close, crash, and startup.
- Undo of a document change (crop, rotate, page operations) now re-renders the active view, so a page no longer keeps showing its pre-undo state while the sidebar shows the correct version.

---

## [1.4.3] - 2026-06-08

### Fixed

- Encrypted PDFs (owner-restricted RC4) no longer fail with "Unexpected token 'xref'" when rotating pages. PdfSharpCore can silently produce a broken cross-reference entry after saving encrypted files; KillerPDF now pipes the file through PDFium to repair the XRef and retries the open automatically.
- Page view now fits to page after a rotation so the full rotated page is visible without manual rezoom.
- Mailto and other link annotations with visible borders (e.g. colored rectangles that looked like strikethroughs) no longer render those borders in saved PDFs. KillerPDF strips `/AP`, `/C`, and `/BS` from link annotations and sets an invisible border on save.
- Right-click a link annotation to remove it from the PDF entirely ("Remove Link from PDF"). Previously, clearing annotations only removed the KillerPDF overlay; the native PDF link remained active.
- Right-click a mailto link to copy just the email address; right-click an http/https link to copy the URL.

---

## [1.4.2] - 2026-06-06

### Added

- PDF form filling. Interactive PDF forms now render their fields (text inputs, checkboxes, radio buttons) as live controls. Fill them in directly and save - field values are written back into the PDF.
- PDF outline (bookmark) support (Issue #63). A new OUTLINES tab in the sidebar displays the document's bookmark tree. Click any entry to jump to that page. The sidebar auto-fits its width to the longest entry on open and can be dragged wider; switching back to PAGES snaps to the pages-mode width.

### Fixed

- Page rotation no longer reverts after saving. Rotations applied via the sidebar context menu now persist correctly through the save pipeline.
- Copied text words were out of order on PDFs where glyphs are stored in non-reading order (Issue #66). Text extraction now sorts words by position and uses a dynamic line-grouping threshold so both drag-select and Select All produce correctly ordered output.
- PDFs with malformed or non-standard XRef tables now open in read-only mode instead of showing "Invalid entry in XRef table" and failing entirely.

---

## [1.4.1] - 2026-05-21

### Added

- Page number jump box in toolbar. Type a page number and press Enter to navigate directly to that page.
- Signature auto-selects after placing so you can immediately reposition or resize without switching tools.
- Zoom to Width / Fit Page now re-applies when the window is resized.
- Middle mouse button panning. Hold middle mouse and drag to pan the view in any direction.
- Multi-page grid view toggle (toolbar button left of the zoom dropdown). Switch between seeing all pages in a scrollable grid and a focused single-page view. Defaults to grid view on open.
- Ctrl+S saves directly to the current file without a dialog. Ctrl+Shift+S opens Save As.
- Arrow key navigation: Left/Up goes to the previous page, Right/Down goes to the next page.
- Keyboard shortcut overlay. Press Ctrl+? to show a full shortcut reference. Dismiss with Escape or by clicking outside the panel.
- Crop tool improvements: corner drag handles to resize the selection after drawing without having to redraw; Enter applies the crop to the current page; Escape cancels; Remove Crop / Remove All buttons in the confirm bar clear an existing CropBox from one page or all pages.

### Fixed

- Fit to Width and Fit Page zoomed incorrectly on HiDPI (4K) displays.
- Pages appeared blurry at higher zoom levels on HiDPI displays.
- Signature position drifted after saving.
- Memory spike (6+ GB) when opening large PDFs on HiDPI displays.
- Navigating pages caused multi-second UI lag on documents with many pages.
- Scroll wheel now navigates to the previous page when scrolled to the top of a page, and to the next page when scrolled to the bottom.

---

## [1.4.0] - 2026-05-16

### Added

- Rotate page (Issue #52). Right-click any page in the sidebar to rotate it 90° clockwise or counter-clockwise. Works on multi-page selections.
- Insert Image tool (Issue #50). Click the toolbar button, then click anywhere on the page to place a PNG, JPG, BMP, GIF, or TIFF as a resizable annotation. Drag the green corner handle to resize; burned into the PDF on save.
- PDF link annotation support (Issue #47). Clicking hyperlinks and internal cross-references in a PDF now navigates to the target page or opens the URL in the default browser. Works on both the primary page and all secondary pages in multi-page grid view.
- New Blank Document (Ctrl+N, toolbar button). Creates a single blank A4 page as a new working document. Prompts to discard unsaved changes if a dirty file is open.
- Typewriter tool font size picker. When the Text tool is active, a settings bar appears showing size presets (8-72pt) and a color palette. Size and color are stored per-annotation and applied when flattening to PDF.
- Insert Blank Page. Right-clicking any page in the sidebar now shows a context menu with page-level operations: insert a blank A4 page, move up/down, extract, or delete.
- Signature resize. Placed signatures now show a green drag handle in the bottom-right corner. Dragging it scales the signature proportionally; releasing commits the new size.
- Multi-page grid view. When viewing a page, subsequent pages render as a tiled grid to the right and below, allowing context across multiple pages at once.
- Fit to Width on open. Files now auto-zoom to fill the viewer width on open instead of opening at 100% and clipping wide pages.

### Fixed

- Scroll wheel in the main viewer no longer triggers page navigation. Previously, at low zoom levels where the page fit entirely in the viewport, every scroll tick caused a full page re-render.
- Page selection no longer flashes centered before jerking left. The layout width is now managed exclusively in the Dispatcher callback, eliminating the double layout pass that caused the visual artifact.
- "Back to TOC" and other internal links on secondary pages now navigate to the correct target instead of advancing to the next sequential page.
- Clicking an internal link now scrolls the viewer back to the top of the target page so links pointing to page tops (e.g. TOC back-links) land correctly.
- Internal PDF links now survive a merge. When merging PDFs, named destinations from the source document's catalog are resolved and rewritten as explicit page-object references in the merged document, so TOC and cross-reference links continue to work after merging.
- Multi-page grid content is now centered in the viewport instead of left-aligned. Panel width is snapped to a whole number of page-width slots so HorizontalAlignment=Center has room to work.
- Sidebar page list no longer shows empty space after the last page. The list now ends at the final page entry with no trailing dead zone.

### Changed

- Theme updated to match killertools.net: accent green changed from `#4ade80` to `#1ea54c`, backgrounds shifted to `#333333`/`#3a3a3a`, sidebar darkened to `#222222`, toolbar and title bar at `#222222`. Film grain overlay added to the main content area. Footer text lightened for readability.
- Sidebar scroll is now handled by an outer ScrollViewer wrapping the page list, allowing the list to size to its content rather than stretching to fill the panel height.

## [1.3.2] - 2026-05-11

### Fixed

- Windows Program Compatibility Assistant popup on first launch. Added an app manifest declaring Windows 10/11 compatibility, which suppresses PCA when the app writes to uninstall registry keys.
- "Set as default PDF viewer" prompt now only appears if KillerPDF is not already the default handler. Previously showed on every install/update regardless.
- "Set as default PDF viewer" prompt now uses the dark KillerDialog instead of a native Windows message box.

## [1.3.1] - 2026-05-11

### Fixed

- Print no longer fails with "No application is associated with the specified file for this action" on systems where Edge is the default PDF handler. Printing now uses WPF-native rendering and PrintDialog instead of the shell print verb.
- Zoom dropdown selected value no longer shows in blue - selection highlight now uses the accent green.

## [1.3.0] - 2026-05-08

### Added

- Image signatures. Import a PNG, JPG, or BMP as a reusable signature instead of drawing one. Stored alongside drawn signatures and flattens into the PDF on save.
- Close File (Ctrl+W). Close the current document without quitting the app. Prompts if there are unsaved changes.
- Unsaved-changes protection. The title bar marks dirty files with `*` and prompts before closing or opening a new file with unsaved edits.
- Full-document Find. Ctrl+F search now scans the entire PDF and cycles through all matches, not just the current page.
- Zoom preset dropdown with quick presets (50%, 75%, 100%, 125%, 150%, 200%). Scroll-wheel zoom syncs the box, including non-preset levels.

### Fixed

- Scrolling past the bottom of a page now advances to the next page; scrolling past the top goes back.
- Re-dropping a PDF onto the window after a file is already open now works correctly.
- Owner-password-protected PDFs now open correctly (previously only user-password was handled).
- Dragging the title bar while maximized now correctly restores and moves the window.
- Delete confirmation now reads "Delete 1 page?" or "Delete 2 pages?" instead of "Delete N page(s)?".
- Signature delete button showed a rectangle glyph instead of an X.

### Changed

- All dialog boxes are now fully dark-themed via a custom dialog window. No more native Windows popups.
- Create Signature dialog now uses a dark custom chrome title bar with a red X close button.
- Button hover states and page thumbnail hover in the sidebar are now green instead of the default Windows blue.
- Toolbar icons overhauled: Open Folder, Close File, Move Up, Move Down, Extract Pages, and Merge PDFs all use cleaner glyphs.

## [1.2.1] - 2026-05-04

### Changed

- Code signed with Certum certificate. Windows now shows a verified publisher instead of unknown.
- Cleaned up footer.

## [1.2.0] - 2026-04-24

### Added

- Self-installing EXE. Running the downloaded binary now shows an Install / Run dialog. Install copies the EXE to `%LOCALAPPDATA%\Programs\KillerPDF\` (no UAC required), creates Start Menu and optional Desktop shortcuts, registers as a PDF file handler, and adds an uninstall entry to Add/Remove Programs. Uninstall self-deletes via a deferred batch file. Running a newer version from outside the install path shows an Update prompt instead.
- Command-line file argument support so file associations work: `KillerPDF.exe "file.pdf"` opens the file directly.
- Password-protected PDF support. Opening an encrypted PDF now prompts for the password instead of showing a generic error. The decrypted copy is held in a temp file for the session so all rendering and editing works normally.
- Save Flattened PDF (photo icon in toolbar). Rasterizes every page at 150 DPI via PDFium and writes them as embedded images into a new PDF, producing a fully uneditable document. Pending annotations are burned in before rasterization.

## [1.1.1] - 2026-04-18

### Fixed

- Maximize no longer covers the Windows taskbar. Added a `WM_GETMINMAXINFO` hook so the frameless window clamps to the monitor's work area (multi-monitor aware).
- Two `CS8602` nullability warnings in the font-name cleanup path.

## [1.1.0] - 2026-04-16

### Changed

- Retargeted from .NET 8 to .NET Framework 4.8 so end users no longer need to install a separate .NET runtime.
- Forced 64-bit build via `PlatformTarget=x64`.
- Added PolySharp polyfills for modern C# language features on net48.
- Replaced `Math.Clamp` calls with `Math.Min`/`Math.Max` equivalents.

### Added

- Post-publish MSBuild target that automatically bundles a GPL3-compliant source zip alongside the published EXE.
- CHANGELOG.md.
- Added hierarchical AcroForm authoring for qualified field names across text, choice, button, and signature fields. Shared nonterminal parents use partial names and deterministic child links, terminal-versus-parent conflicts fail early, selected imports prune omitted branches, and detached signing resolves fully qualified signature fields.
- Attachment filename validation now rejects Unicode control characters and reserved Windows device names independently of the host platform.
