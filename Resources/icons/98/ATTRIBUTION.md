# 98SE icon pack

The period icons the **98SE** theme draws from. The Killer Tools share this folder: every app that has it has the same files under the same names. Change it in all of them or in none.

## Source and license

Most of the art is from **Chicago95**, licensed **GPL-3.0+/MIT**.

- Upstream: <https://github.com/grassmunk/Chicago95>
- Files taken from: `Icons/Chicago95/` (the plain theme, not `-tux` or `-puffy`, which swap in the Linux and OpenBSD mascots). The 16 and 32 px originals came with the first version of this pack. The 24 and 48 px ones, the Recycle Bin, and the originals of the second half of the pack were downloaded from raw.githubusercontent.com, repository `grassmunk/Chicago95`, branch `master`, on 2026-12-24.

GPL-3.0+ is compatible with GPLv3, so the pack ships under the same terms as the app. That is why it is Chicago95 and not the actual Windows 98 icons: those are Microsoft's, and a GPLv3 work has to be distributable in full under GPLv3.

## What was changed

The pictures here are **changed versions** of Chicago95's, made for the Killer Tools on 2026-12-24:

- **Blood.** Three drips run down over every icon, two pixels wide at 32 px, red with a dark red right side. The Recycle Bin and the crashed terminal have none.
- **Sizes.** Every icon is drawn once for each of 16, 20, 24, 30, 32, 36, 40, and 48 px. The 16, 24, 32, and 48 px pictures are Chicago95's own with the blood added. The 20 px ones are drawn from the 16, and the 30, 36, and 40 px ones from the 32, pixel by pixel with their checkerboards laid out again. The table lists what differs.
- **Hard edges.** The few half transparent pixels in the originals are solid or gone.
- **Composites.** The crashed terminal, the open folder, the cloud folder, the network drive, the certificate with a key, and the small Downloads, Templates, and Public folders are put together from Chicago95's pictures and parts drawn here.

These 27 pages are not from Chicago95. They were drawn for the Killer Tools in the same style, and are under the app's own license: `book`, `calendar`, `color_profile`, `data`, `database`, `form_data`, `html`, `kbench`, `kshot`, `ksloc`, `log`, `mail`, `markdown`, `markup`, `note`, `office`, `pdf`, `picture`, `plain`, `program`, `rich_text`, `scan`, `script`, `settings`, `sound`, `table`, and `video`, each with `_document_icon` after its name. So are `usb_drive_icon` and the 16 and 20 px `network_icon`.

The app draws a larger size by showing one of these with every pixel doubled, tripled, and so on. It never smooths one.

## Source map

Paths are inside `Icons/Chicago95/`. The rule: 16, 24, 32, and 48 px from the files listed, 20 px from the 16, and 30, 36, and 40 px from the 32.

<!-- table -->
| Icon | Chicago95 files (all `.png`) | Differs from the rule above |
| --- | --- | --- |
| `folder_icon` | `places/16/folder`, `places/24/folder`, `places/32/folder`, `places/48/folder` | none |
| `drive_icon` | `devices/16/drive-harddisk`, `devices/24/drive-harddisk`, `devices/32/drive-harddisk`, `devices/48/drive-harddisk` | none |
| `my_pc_icon` | `devices/16/computer`, `devices/24/computer`, `devices/32/computer`, `devices/48/computer` | none |
| `home_folder_icon` | `places/16/user-home`, `places/24/user-home`, `places/32/user-home`, `places/48/user-home` | none |
| `desktop_folder_icon` | `places/16/user-desktop`, `places/32/user-desktop`, `places/48/user-desktop` | 24 px is drawn from the 16 px one |
| `documents_folder_icon` | `places/16/folder-documents`, `places/32/folder-documents`, `places/48/folder-documents` | 24 px is drawn from the 16 px one |
| `pictures_folder_icon` | `places/16/folder-pictures`, `places/24/folder-pictures`, `places/32/folder-pictures`, `places/48/folder-pictures` | none |
| `music_folder_icon` | `places/16/folder-music`, `places/32/folder-music`, `places/48/folder-music` | 24 px is drawn from the 16 px one |
| `videos_folder_icon` | `places/16/folder-videos`, `places/24/folder-videos`, `places/32/folder-videos`, `places/48/folder-videos` | none |
| `downloads_folder_icon` | `places/16/folder-download`, `places/32/folder-download`, `places/48/folder-download` | 24 px is the pack's plain folder, `places/24/folder`, with the letter drawn here |
| `favorites_folder_icon` | `places/16/user-bookmarks`, `places/24/user-bookmarks`, `places/48/user-bookmarks` | 30 to 40 px are drawn from the 24 px one |
| `program_files_icon` | `categories/16/applications-other`, `categories/24/applications-other`, `categories/32/applications-other`, `categories/48/applications-accessories` | none |
| `windows_folder_icon` | `places/16/distributor-logo`, `places/24/start-here`, `places/32/distributor-logo`, `places/48/distributor-logo` | none |
| `recents_icon` | `places/16/folder-recent`, `places/24/folder-recent`, `places/32/folder-recent`, `places/48/folder-recent` | none |
| `search_results_icon` | `places/16/folder-saved-search`, `places/32/folder-saved-search`, `places/48/folder-saved-search` | 24 px is made from the 48 px one |
| `term_icon` | `apps/16/utilities-terminal`, `apps/24/utilities-terminal`, `apps/32/utilities-terminal`, `apps/48/utilities-terminal` | none |
| `admin_term_icon` | `apps/16/gksu-root-terminal`, `apps/24/gksu-root-terminal`, `apps/32/gksu-root-terminal`, `apps/48/gksu-root-terminal` | none |
| `dead_shell_icon` | `apps/16/utilities-terminal`, `apps/24/utilities-terminal`, `apps/32/utilities-terminal`, `apps/48/utilities-terminal`, each with a stop sign on it | the sign is `actions/32/process-stop` at 32 px and drawn here at the other sizes. No blood |
| `text_document_icon` | `mimes/16/text-x-generic`, `mimes/32/text-x-generic`, `mimes/48/text-x-generic-template` | 24 px is drawn from the 16 px one, and 20 and 24 px sit two columns further right |
| `text_editor_icon` | `apps/16/accessories-text-editor`, `apps/24/accessories-text-editor`, `apps/32/accessories-text-editor`, `apps/48/accessories-text-editor` | none |
| `event_viewer` | `apps/16/logviewer`, `apps/48/logviewer` | 24 px is drawn from the 16 px one; 30 to 40 px are drawn from the 24 px one |
| `task_manager` | `apps/16/utilities-system-monitor`, `apps/24/utilities-system-monitor`, `apps/32/utilities-system-monitor`, `apps/48/utilities-system-monitor` | none |
| `registry_editor_icon` | `apps/16/dconf-editor`, `apps/32/dconf-editor`, `apps/48/dconf` | 24 px is made from the 48 px one |
| `perf_icon` | `apps/16/xfce4-cpugraph-plugin`, `apps/24/xfce4-cpufreq-plugin`, `apps/32/xfce4-cpugraph-plugin`, `apps/48/xfce4-cpufreq-plugin` | none |
| `open_folder_icon` | `places/24/user-home`, `places/32/user-home`, `places/48/user-home`, without the paper, with the back of the folder drawn on | 16 and 20 px are drawn here |
| `bin_empty_icon` | `places/16/user-trash`, `places/24/user-trash`, `places/32/user-trash`, `places/48/user-trash` | no blood. 20 px is laid out from the 24 px one |
| `bin_full_icon` | `places/16/user-trash-full`, `places/24/user-trash-full`, `places/32/user-trash-full`, `places/48/user-trash-full` | no blood. 20 px is laid out from the 24 px one |
| `templates_folder_icon` | `places/32/folder-templates`, `places/48/folder-templates` | 16 and 24 px are `places/16/folder` and `places/24/folder` with a page drawn here |
| `public_folder_icon` | `places/16/folder-publicshare`, `places/32/folder-publicshare`, `places/48/folder-publicshare` | 24 px is `places/24/folder` with a cable drawn here |
| `cloud_folder_icon` | `places/16/folder`, `places/24/folder`, `places/32/folder`, `places/48/folder` | with a cloud drawn here |
| `network_icon` | `places/24/network-workgroup`, `places/32/network-workgroup` | 16 px is drawn here. 48 px is drawn from the 32 px one |
| `network_drive_icon` | `devices/16/drive-harddisk`, `devices/24/drive-harddisk`, `devices/32/drive-harddisk`, `devices/48/drive-harddisk`, on the cable of `places/32/folder-publicshare` and `places/48/folder-publicshare` | the cable is drawn here at 16 and 24 px |
| `optical_drive_icon` | `devices/16/drive-optical`, `devices/32/drive-optical`, `devices/48/media-optical` | 24 px is made from the 48 px one |
| `archive_document_icon` | `mimes/16/package-x-generic`, `mimes/24/package-x-generic`, `mimes/32/package-x-generic`, `mimes/48/application-zip` | none |
| `certificate_document_icon` | `mimes/16/application-certificate`, `mimes/24/application-certificate`, `mimes/32/application-certificate` | 48 px is drawn from the 32 px one |
| `certificate_key_document_icon` | the same three as `certificate_document_icon` | with a key drawn here |
| `event_log_document_icon` | the same pictures as `event_viewer` | the same |
<!-- end of table -->

Notes on the ones that are not a straight name match:

- **`dead_shell_icon`** is a composite, because Chicago95 has no icon for a shell that has ended.
- **`perf_icon`** is the CPU chip, not the monitor with a graph. `utilities-system-monitor` is already `task_manager`, and the two sat side by side looking identical.
- **`windows_folder_icon`** is the four-color flag, which is what the Windows directory ought to wear.
- **`registry_editor_icon`** is dconf-editor, the Linux registry editor. There is no regedit.
- **`documents_folder_icon`** is the briefcase at the small sizes, which is what Chicago95 ships as its documents folder. At 48 px Chicago95 shows a folder with papers instead. Pictures, Music, and the Event Viewer change their picture at 48 px too.
- **`open_folder_icon`** is Chicago95's home folder without the paper that sticks out of it.
- **`usb_drive_icon`** is a memory stick drawn here, because Chicago95's removable drive is the same picture as its hard drive.
- **`office_document_icon` and `program_document_icon`** are drawn here, because Chicago95 has the Word logo and the MS-DOS logo there.
- **`picture`, `sound`, and `video`** are drawn here, because Chicago95's are blurred at the small sizes or change their subject from one size to the next.
