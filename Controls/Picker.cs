using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerPDF.Controls
{
    // Row and place models for FileDialog.
    public sealed class PickerPlace(string label, string path, bool pinned = false,
                                    ImageSource? icon = null) : INotifyPropertyChanged
    {
        private string _label = label;
        /// <summary>A drive shows its letter until it has answered with its name.</summary>
        public string Label
        {
            get => _label;
            internal set
            {
                if (_label == value) return;
                _label = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
            }
        }
        public string Path  { get; } = path;
        internal bool IsDrive { get; init; }

        public override string ToString() => Label;

        /// <summary>A drive's name in the places list: "D:  Data", or "Local Disk (C:)" for a hard drive
        /// nobody named. Any other drive without a name shows its letter.</summary>
        internal static string DriveLabel(string drive, string? volume, System.IO.DriveType type, string localDisk)
        {
            string letter = drive.TrimEnd('\\');
            if (!string.IsNullOrWhiteSpace(volume)) return letter + "  " + volume!.Trim();
            // The marks keep the colon after the letter inside a right-to-left name.
            return type == System.IO.DriveType.Fixed ? localDisk + " (" + Services.BidiText.LeftToRight(letter) + ")" : letter;
        }

        /// <summary>True for a user-pinned (removable) entry; drives are dynamic and never pinned.</summary>
        public bool Pinned { get; } = pinned;

        private ImageSource? _icon = icon;
        private bool _iconRequested = icon != null;
        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>The real path icon arrives asynchronously after the generic folder icon.</summary>
        public ImageSource? Icon
        {
            get
            {
                // The app's UI dispatcher, never Dispatcher.CurrentDispatcher: a read from a worker
                // thread would otherwise build a dispatcher there and post the icon to it.
                if (!_iconRequested && System.Windows.Application.Current?.Dispatcher is { } ui)
                {
                    _iconRequested = true;
                    LoadIcon(ui);
                }
                return _icon ?? Services.ShellIcons.Small(Path, true);
            }
        }

        private async void LoadIcon(Dispatcher dispatcher)
        {
            var image = await Task.Run(() => Services.ShellIcons.Place(Path)).ConfigureAwait(false);
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
            await dispatcher.InvokeAsync(() =>
            {
                _icon = image;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            });
        }
    }

    /// <summary>
    /// Fills the picker's places: the folders pinned here, the ones pinned in the desktop's own file manager, then the
    /// drives. Whatever is known without asking a disk is listed at once. A folder is asked whether it exists and a drive
    /// for its name, each on its own, so a server that is away or a disk that sleeps holds up only its own line.
    /// One that doesn't answer stays listed; only a folder that is really gone is taken out.
    /// </summary>
    internal sealed class PlaceFiller(ObservableCollection<PickerPlace> places)
    {
        /// <summary>The drives there are, without asking any of them. A null label is asked for.</summary>
        internal Func<IEnumerable<(string Path, string? Label, DriveType Type)>> Drives { get; set; } = () => [];
        internal Func<string, Task<(bool Ready, string? Volume)>> AskDrive { get; set; } = _ => Task.FromResult((false, (string?)null));
        /// <summary>Reports the desktop's own pinned folders, label and path, as it reads them.</summary>
        internal Func<IProgress<(string Label, string Path)>, Task> Shortcuts { get; set; } = _ => Task.CompletedTask;
        /// <summary>Folders that go right below Pictures, wherever else they are listed.</summary>
        internal Func<List<string>> BelowPictures { get; set; } = () => [];
        internal string Pictures { get; set; } = "";
        internal Func<string, Task<bool>> Exists { get; set; } = _ => Task.FromResult(true);
        /// <summary>A folder's name in the list, from its path and the name the desktop gave it.</summary>
        internal Func<string, string?, string> NameOf { get; set; } = (path, given) => given ?? path;
        internal string LocalDisk { get; set; } = "";
        /// <summary>Runs after the list has changed.</summary>
        internal Action Changed { get; set; } = () => { };

        // What this app has learned, so the next picker shows it at once.
        private static readonly Dictionary<string, string?> Volumes = new(StringComparer.OrdinalIgnoreCase);
        private static readonly List<(string Label, string Path)> KnownShortcuts = [];
        private int _build;

        /// <summary>A name learned earlier, or null when the drive hasn't answered yet.</summary>
        internal static bool Knows(string drive, out string? volume) => Volumes.TryGetValue(drive, out volume);
        internal static void Learned(string drive, string? volume) => Volumes[drive] = volume;
        internal static void Forget() { Volumes.Clear(); KnownShortcuts.Clear(); }

        /// <summary>An empty card reader or disc drive is listed once there is something in it.</summary>
        internal static bool MayBeEmpty(DriveType type) => type is DriveType.Removable or DriveType.CDRom;

        internal Task FillAsync(IEnumerable<string> pinned)
        {
            int build = ++_build;
            var asks = new List<Task>();
            places.Clear();
            foreach (string path in pinned)
                if (!Listed(path)) places.Add(new PickerPlace(NameOf(path, null), path, true));
            foreach (var (label, path) in KnownShortcuts) AddShortcut(label, path);
            foreach (var (path, label, type) in Drives())
            {
                if (Listed(path)) continue;
                bool known = Volumes.TryGetValue(path, out string? volume);
                var place = new PickerPlace(label ?? (known ? PickerPlace.DriveLabel(path, volume, type, LocalDisk) : path.TrimEnd('\\')), path) { IsDrive = true };
                if (label != null || known || !MayBeEmpty(type)) places.Add(place);
                if (label == null) asks.Add(AskAsync(place, type, build));
            }
            PlaceBelowPictures();
            Changed();
            // A copy of the list, because an answer that is already there takes its folder out right away.
            asks.AddRange(places.Where(place => !place.IsDrive).ToList().Select(place => CheckAsync(place, build)));
            asks.Add(ReadShortcutsAsync(build));
            return Task.WhenAll(asks);
        }

        private bool Listed(string path) => places.Any(place => Same(place.Path, path));
        private static bool Same(string a, string b) => PathNames.Comparer.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'));

        private PickerPlace? AddShortcut(string label, string path)
        {
            if (path.Length == 0 || Listed(path)) return null;
            var place = new PickerPlace(NameOf(path, label.Length > 0 ? label : null), path);
            int drive = places.TakeWhile(p => !p.IsDrive).Count();
            places.Insert(drive, place);
            return place;
        }

        private async Task ReadShortcutsAsync(int build)
        {
            var read = new List<(string Label, string Path)>();
            var checks = new List<Task>();
            try
            {
                await Shortcuts(new Progress<(string Label, string Path)>(found =>
                {
                    if (build != _build) return;
                    read.Add(found);
                    if (AddShortcut(found.Label, found.Path) is not { } place) return;
                    PlaceBelowPictures();
                    Changed();
                    checks.Add(CheckAsync(place, build));
                }));
            }
            catch (Exception) { return; }   // whatever was read stays
            if (build != _build) return;
            // One that was unpinned there since the last picker.
            foreach (var (_, path) in KnownShortcuts.Where(known => !read.Exists(now => Same(now.Path, known.Path))).ToList())
                if (places.FirstOrDefault(place => !place.Pinned && !place.IsDrive && Same(place.Path, path)) is { } gone) places.Remove(gone);
            KnownShortcuts.Clear();
            KnownShortcuts.AddRange(read);
            PlaceBelowPictures();
            Changed();
            await Task.WhenAll(checks);
        }

        // One the user pinned stays where they put it.
        private void PlaceBelowPictures()
        {
            int at = places.ToList().FindIndex(place => Same(place.Path, Pictures)) + 1;
            if (at == 0) at = places.ToList().FindLastIndex(place => place.Pinned) + 1;
            foreach (string folder in BelowPictures())
            {
                var listed = places.FirstOrDefault(place => Same(place.Path, folder));
                if (listed is { Pinned: true }) continue;
                if (listed == null) places.Insert(at++, new PickerPlace(NameOf(folder, null), folder));
                else
                {
                    int from = places.IndexOf(listed);
                    if (from < at) at--;
                    if (from != at) places.Move(from, at);
                    at++;
                }
            }
        }

        private async Task CheckAsync(PickerPlace place, int build)
        {
            try { if (await Exists(place.Path)) return; }
            catch (Exception) { return; }   // no answer
            if (build == _build) places.Remove(place);
        }

        private async Task AskAsync(PickerPlace place, DriveType type, int build)
        {
            (bool Ready, string? Volume) answer;
            try { answer = await AskDrive(place.Path); }
            catch (Exception) { return; }
            if (answer.Ready) Volumes[place.Path] = answer.Volume;
            else if (MayBeEmpty(type)) Volumes.Remove(place.Path);
            if (build != _build) return;
            if (!answer.Ready)
            {
                if (MayBeEmpty(type)) places.Remove(place);
                return;
            }
            place.Label = PickerPlace.DriveLabel(place.Path, answer.Volume, type, LocalDisk);
            if (places.Contains(place)) return;
            int at = places.TakeWhile(p => !p.IsDrive || string.CompareOrdinal(p.Path, place.Path) < 0).Count();
            places.Insert(at, place);
            Changed();
        }
    }

    // One row in the folder pane: a subfolder or a (dimmed, non-pickable) file.
    public sealed class PickerEntry(string name, string fullPath, bool isFolder, long sizeBytes, DateTime modified) : INotifyPropertyChanged
    {
        /// <summary>Whether the file type a picker starts on (<paramref name="start"/>, counted from 1) lists pictures
        /// and nothing else.</summary>
        internal static bool OnlyPictures(string? filter, int start)
        {
            var parts = (filter ?? "").Split('|');
            int types = parts.Length / 2, at = start >= 1 && start <= types ? start - 1 : 0;
            if (types == 0) return false;
            var patterns = parts[at * 2 + 1].Split(';').Select(pattern => pattern.Trim()).Where(pattern => pattern.Length > 0).ToList();
            return patterns.Count > 0 && patterns.TrueForAll(Services.ShellIcons.CanThumbnail);
        }

        private static readonly string GlyphFolder = ((char)0xE8B7).ToString();
        private static readonly string GlyphFile   = ((char)0xE8A5).ToString();

        public string   Name      { get; } = name;
        public string   FullPath  { get; } = fullPath;
        public bool     IsFolder  { get; } = isFolder;
        public long     SizeBytes { get; } = sizeBytes;
        public DateTime Modified  { get; } = modified;

        public override string ToString() => Name;

        public string Glyph         => IsFolder ? GlyphFolder : GlyphFile;

        /// <summary>Shell icon, 16px, for the list and details rows. Cached by extension, so
        /// binding it per row is cheap.</summary>
        public ImageSource? Icon
            => Services.ShellIcons.Small(FullPath, IsFolder);

        /// <summary>Shell icon, 32px, for the icon grid - or a real thumbnail when the file is an
        /// image, so a folder of pictures does not read as a grid of identical type icons.</summary>
        private ImageSource? _thumbnail;
        private bool _thumbnailRequested;
        public event PropertyChangedEventHandler? PropertyChanged;

        public ImageSource? IconLarge
        {
            get
            {
                if (ShowThumbnails && !IsFolder && !_thumbnailRequested && System.Windows.Application.Current?.Dispatcher is { } ui
                    && Services.ShellIcons.CanThumbnail(FullPath))
                {
                    _thumbnailRequested = true;
                    LoadThumbnail(ui);
                }
                return (ShowThumbnails ? _thumbnail : null) ?? Services.ShellIcons.Large(FullPath, IsFolder);
            }
        }

        private async void LoadThumbnail(Dispatcher dispatcher)
        {
            // Larger than the usual 32, for a scaled display and for the picker's larger icon sizes.
            var image = await Task.Run(() => Services.ShellIcons.Thumbnail(FullPath, 96)).ConfigureAwait(false);
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
            await dispatcher.InvokeAsync(() =>
            {
                _thumbnail = image;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconLarge)));
            });
        }

        /// <summary>Image thumbnails in the icon grid. On by default; an app that keeps plain
        /// shell icons for pictures sets this false once at startup.</summary>
        public static bool ShowThumbnails { get; set; } = true;

        public string SizeLabel     => IsFolder ? string.Empty : FormatSize(SizeBytes);
        // InvariantCulture: the current culture picks the calendar and the time separator, so Thai
        // settings showed 2569 and Finnish ones 14.30 in an ISO-shaped label.
        public string ModifiedLabel => Modified == DateTime.MinValue ? string.Empty
            : Modified.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        private static string FormatSize(long b)
        {
            if (b < 1024) return b + " B";
            double kb = b / 1024.0;
            if (kb < 1024) return kb.ToString("0") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0") + " MB";
            return (mb / 1024.0).ToString("0.00") + " GB";
        }
    }
}
