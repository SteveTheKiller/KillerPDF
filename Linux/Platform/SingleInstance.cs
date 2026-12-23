// One running copy for each user and desktop. A later launch hands its files to the window that is open and ends, as on Windows.
// A lock file says who is first, because the system lets go of it however the program ends, and a socket beside it takes the files.
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace KillerPDF.Services;

internal sealed class SingleInstance : IDisposable
{
    private const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    private FileStream? _lock;
    private Socket? _socket;
    private string? _path;

    /// <summary>This copy's place, or null once another one has taken <paramref name="messages"/>. Not being first with nobody answering
    /// is a <paramref name="failed"/> launch. Where no lock or socket can be made, every launch is a copy of its own.</summary>
    internal static SingleInstance? Claim(IReadOnlyList<string> messages, out bool failed)
    {
        failed = false;
        string path;
        try { path = SocketPath(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return Alone(e); }
        int delivered = 0;
        for (long end = Environment.TickCount64 + (long)Patience.TotalMilliseconds; ;)
        {
            FileStream? mine = null;
            try { mine = new FileStream(Path.ChangeExtension(path, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (UnauthorizedAccessException e) { return Alone(e); }
            catch (IOException) { }   // another copy has it
            if (mine != null)
            {
                var first = new SingleInstance { _lock = mine };
                try
                {
                    File.Delete(path);   // left by a copy that crashed
                    first._socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    first._socket.Bind(new UnixDomainSocketEndPoint(path));
                    first._path = path;
                    first._socket.Listen(64);
                }
                catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException or ArgumentException)
                {
                    // Holding the lock with nothing listening would leave every later launch waiting on a copy that never answers.
                    first.Dispose();
                    return Alone(e);
                }
                return first;
            }
            // Tried again for a while: the other copy may be just starting, or just leaving and about to let go of the lock.
            if (Send(path, messages, ref delivered)) return null;
            if (Environment.TickCount64 >= end) { failed = true; return null; }
            Thread.Sleep(50);
        }
    }

    private static SingleInstance Alone(Exception why) { System.Diagnostics.Trace.WriteLine(why.Message); return new(); }

    /// <summary>Hands every message that arrives to <paramref name="deliver"/>, on a thread of its own. An empty one only asks for the window.</summary>
    internal void Listen(Action<string> deliver)
    {
        if (_socket is not { } socket) return;
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var sender = socket.Accept();
                    using var stream = new NetworkStream(sender);
                    while (SingleInstanceChannel.ReadMessage(stream, SingleInstanceChannel.MaximumMessageBytes, SingleInstanceChannel.MessageDeadline) is { } message)
                    {
                        deliver(message);
                        stream.WriteByte(1);   // taken, and the next one may come
                    }
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) when (_socket is null) { return; }
                catch (Exception e) when (e is SocketException or IOException) { Thread.Sleep(50); }
            }
        }) { IsBackground = true, Name = "KillerPDF-IPC" }.Start();
    }

    // Counts in <paramref name="delivered"/> the messages the other copy took, so a try after a failure sends only the rest and
    // no file opens twice.
    private static bool Send(string path, IReadOnlyList<string> messages, ref int delivered)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = (int)Patience.TotalMilliseconds };
            socket.Connect(new UnixDomainSocketEndPoint(path));
            IReadOnlyList<string> all = messages.Count == 0 ? [""] : messages;
            for (; delivered < all.Count; delivered++)
            {
                socket.Send(Encoding.UTF8.GetBytes(all[delivered] + "\n"));
                if (socket.Receive(new byte[1]) == 0) return false;
            }
            return true;
        }
        catch (SocketException) { return false; }
    }

    /// <summary>In the folder the desktop makes for this user alone, and one of the app's own where there is none. Settings kept elsewhere
    /// and another desktop of the same user have a copy of their own.</summary>
    private static string SocketPath()
    {
        string root = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } run && Path.IsPathRooted(run) && Directory.Exists(run)
            ? Path.Combine(run, "KillerPDF") : Path.Combine(AppDataPaths.LocalRoot, "run");
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(root, Mine);
            File.SetUnixFileMode(root, Mine);   // a folder that was already there keeps its old mode otherwise
        }
        string scope = string.Join('\n', AppDataPaths.LocalRoot, App.SmokeDataRoot, Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"), Environment.GetEnvironmentVariable("DISPLAY"));
        return Path.Combine(root, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(scope)))[..16] + ".sock");
    }

    public void Dispose()
    {
        var socket = _socket;
        _socket = null;
        socket?.Dispose();
        try { if (_path != null) File.Delete(_path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _lock?.Dispose();   // last, so nobody else is first while the socket is still here
        _lock = null;
    }
}
