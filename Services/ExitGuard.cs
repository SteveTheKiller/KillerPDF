using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerFamily.Deployment;

/// <summary>
/// Ends an app that is still running after its last window has closed. It is armed once everything is saved, gives the app a few
/// seconds, and then writes one line that names what is still there and ends the process. Work in progress, held with
/// <see cref="Hold"/>, is always left to finish. A message box or another window the user can still answer counts as a window.
/// </summary>
internal sealed partial class ExitGuard
{
    /// <summary>The type names of the windows that still exist, and whether the user can use one of them.</summary>
    internal sealed record WindowsLeft(IReadOnlyList<string> Names, bool InUse);

    internal static readonly TimeSpan DefaultLimit = TimeSpan.FromSeconds(15), DefaultLongWork = TimeSpan.FromMinutes(10);

    private readonly string _name;
    private readonly Action<string> _log;
    private readonly Action _end;
    private readonly Action<Action> _post;
    private readonly Func<WindowsLeft> _windows;
    private readonly TimeSpan _limit, _longWork;
    private readonly object _gate = new();
    private readonly List<string> _held = [];
    private CancellationTokenSource? _armed;
    private string _reached = "";

    /// <param name="name">The app's name for the log.</param>
    /// <param name="log">Writes one line.</param>
    /// <param name="end">Ends the process at once.</param>
    /// <param name="post">Queues work on the window's thread.</param>
    /// <param name="windows">The windows that are left, asked on that thread.</param>
    /// <param name="limit">How long the app gets.</param>
    /// <param name="longWork">After how long work that is still going is logged. It is never ended.</param>
    internal ExitGuard(string name, Action<string> log, Action end, Action<Action> post, Func<WindowsLeft> windows,
        TimeSpan? limit = null, TimeSpan? longWork = null)
    {
        (_name, _log, _end, _post, _windows) = (name, log, end, post, windows);
        (_limit, _longWork) = (limit ?? DefaultLimit, longWork ?? DefaultLongWork);
    }

    /// <summary>Ends this process without running anything that could hang as well.</summary>
    internal static void EndProcess()
    {
        using var self = Process.GetCurrentProcess();
        self.Kill();
    }

    /// <summary>Appends the line to a file that never grows past a few screens.</summary>
    internal static void AppendTo(string file, string line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var info = new FileInfo(file);
        if (info.Exists && info.Length > 64 * 1024) info.Delete();
        File.AppendAllText(file, line + Environment.NewLine);
    }

    /// <summary>The step the shutdown has reached, for the log.</summary>
    internal void Reached(string step) => Volatile.Write(ref _reached, step);

    /// <summary>The last window has closed. A second call while it waits changes nothing.</summary>
    internal void Arm()
    {
        CancellationToken stop;
        lock (_gate)
        {
            if (_armed is not null) return;
            _armed = new CancellationTokenSource();
            stop = _armed.Token;
        }
        new Thread(() => Watch(stop)) { IsBackground = true, Name = _name + " exit guard" }.Start();
    }

    /// <summary>A window opened again.</summary>
    internal void Disarm()
    {
        lock (_gate)
        {
            _armed?.Cancel();
            _armed = null;
        }
    }

    /// <summary>Work that must not be cut off, until the result is disposed.</summary>
    internal IDisposable Hold(string work)
    {
        lock (_gate) _held.Add(work);
        return new Held(this, work);
    }

    private sealed class Held(ExitGuard guard, string work) : IDisposable
    {
        private int _released;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0) return;
            lock (guard._gate) guard._held.Remove(work);
        }
    }

    private void Watch(CancellationToken stop)
    {
        var since = Stopwatch.StartNew();
        bool workLogged = false;
        while (!stop.WaitHandle.WaitOne(_limit))
        {
            string[] held;
            lock (_gate) held = [.. _held];
            if (held.Length > 0)
            {
                if (!workLogged && since.Elapsed >= _longWork)
                {
                    workLogged = true;
                    Write(since.Elapsed, "left running", "work " + string.Join(", ", held), null);
                }
                continue;
            }
            WindowsLeft? left = Ask();
            if (left is { InUse: true }) continue;
            Write(since.Elapsed, "ended", "work none", left);
            lock (_gate)
            {
                // A window that opened, or work that began, while the line was written.
                if (stop.IsCancellationRequested || _held.Count > 0) continue;
                _end();
                return;
            }
        }
    }

    // Null when the window's thread doesn't get to it.
    private WindowsLeft? Ask()
    {
        WindowsLeft? left = null;
        var done = new ManualResetEventSlim();
        try
        {
            _post(() =>
            {
                try { left = _windows(); }
                finally { done.Set(); }
            });
        }
        catch (InvalidOperationException) { return null; }
        return done.Wait(_limit) ? left : null;
    }

    private void Write(TimeSpan waited, string outcome, string work, WindowsLeft? left)
    {
        try
        {
            string windows = work != "work none" ? "" : left is null ? "; the window thread doesn't answer"
                : left.Names.Count == 0 ? "; windows none" : "; windows " + string.Join(", ", left.Names);
            string step = Volatile.Read(ref _reached);
            _log(string.Create(CultureInfo.InvariantCulture,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {_name} was still running {waited.TotalSeconds:0} s after its last window closed and was {outcome}; last step {(step.Length > 0 ? step : "none")}; {work}{windows}; threads {Threads()}"));
        }
        // The line is for whoever looks into it later. Without it the app still has to end.
        catch (Exception e) when (e is not OutOfMemoryException) { Trace.WriteLine(e.Message); }
    }

    /// <summary>Every thread with a name, what it waits for and the processor time it used, and how many have none.</summary>
    private static string Threads()
    {
        using var self = Process.GetCurrentProcess();
        var named = new List<string>();
        var unnamed = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (ProcessThread thread in self.Threads)
        {
            using (thread)
            {
                string state = "?";
                double seconds = 0;
                try
                {
                    state = thread.ThreadState == System.Diagnostics.ThreadState.Wait ? thread.WaitReason.ToString() : thread.ThreadState.ToString();
                    seconds = thread.TotalProcessorTime.TotalSeconds;
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or PlatformNotSupportedException) { }
                string name = ThreadName(thread.Id);
                // One without a name that did real work is worth its own entry: the window's thread is often one of those.
                if (name.Length == 0 && seconds >= 1) name = "thread " + thread.Id.ToString(CultureInfo.InvariantCulture);
                if (name.Length > 0) named.Add(string.Create(CultureInfo.InvariantCulture, $"{name} ({state}, {seconds:0.0} s)"));
                else unnamed[state] = unnamed.GetValueOrDefault(state) + 1;
            }
        }
        named.Sort(StringComparer.Ordinal);
        return string.Join(", ", named.Concat(unnamed.Select(group => $"{group.Value} unnamed {group.Key}")));
    }

    private static string ThreadName(int id)
    {
        try
        {
            if (!OperatingSystem.IsWindows())
                return File.ReadAllText(string.Create(CultureInfo.InvariantCulture, $"/proc/self/task/{id}/comm")).Trim();
            IntPtr handle = OpenThread(0x0800, false, id);   // THREAD_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero) return "";
            try
            {
                if (GetThreadDescription(handle, out IntPtr text) < 0) return "";
                string name = Marshal.PtrToStringUni(text) ?? "";
                Marshal.FreeHGlobal(text);   // LocalFree
                return name.ReplaceLineEndings(" ");
            }
            finally { CloseHandle(handle); }
        }
        // GetThreadDescription is missing before Windows 10 1607, and a thread can end while it is asked.
        catch (Exception e) when (e is EntryPointNotFoundException or IOException or UnauthorizedAccessException) { return ""; }
    }

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr OpenThread(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [LibraryImport("kernel32.dll")]
    private static partial int GetThreadDescription(IntPtr thread, out IntPtr text);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(IntPtr handle);
}
