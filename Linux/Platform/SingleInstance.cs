// One running copy for each user and desktop. A later launch hands its files to the window that is open and ends, as on Windows.
// A lock file says who is first, because the system lets go of it however the program ends, and a socket beside it takes the files.
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using KillerFamily.Deployment;

namespace KillerPDF.Services;

internal sealed class SingleInstance : ICopyPlace, IDisposable
{
    private const UnixFileMode Mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    // How long the window has to take a message, and how long a launch waits for that answer.
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5), Patience = TimeSpan.FromSeconds(6);

    private FileStream? _lock;
    private Socket? _socket;
    private string? _path;

    /// <summary>This copy's place, or null once another one has taken <paramref name="messages"/>. One that doesn't answer in time gets
    /// this launch a window of its own (#587). Where no lock or socket can be made, every launch is a copy of its own.</summary>
    internal static SingleInstance? Claim(IReadOnlyList<string> messages, out CopyStart start)
    {
        start = new(CopyRole.First, -1, 0);
        try
        {
            string path = SocketPath();
            SingleInstance[] places = [new() { _path = path }, new() { _path = Path.ChangeExtension(path, null) + "-2.sock" }];
            start = RunningCopy.Start(places, messages, Patience);
            return start.Role == CopyRole.HandedOver ? null : start.Place >= 0 ? places[start.Place] : new();
        }
        catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            System.Diagnostics.Trace.WriteLine(e.Message);
            return new();
        }
    }

    private string LockPath => Path.ChangeExtension(_path, ".lock")!;

    public bool IsHeld
    {
        get
        {
            try { using var free = new FileStream(LockPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return false; }
            catch (FileNotFoundException) { return false; }
            catch (IOException) { return true; }   // another copy has it
        }
    }

    public bool TryClaim()
    {
        try { _lock = new FileStream(LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { return false; }
        try
        {
            File.Delete(_path!);   // left by a copy that crashed
            _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _socket.Bind(new UnixDomainSocketEndPoint(_path!));
            _socket.Listen(64);
            return true;
        }
        catch (Exception e) when (e is SocketException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Holding the lock with nothing listening would leave every later launch waiting on a copy that never answers.
            Dispose();
            throw;
        }
    }

    public HandoffAnswer Send(string message)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
            { SendTimeout = (int)Patience.TotalMilliseconds, ReceiveTimeout = (int)Patience.TotalMilliseconds };
            socket.Connect(new UnixDomainSocketEndPoint(_path!));
            socket.Send(Encoding.UTF8.GetBytes(message + "\n"));
            return socket.Receive(new byte[1]) == 0 ? HandoffAnswer.None : HandoffAnswer.Taken;
        }
        catch (SocketException) { return HandoffAnswer.None; }
    }

    /// <summary>Hands every message that arrives to <paramref name="deliver"/>, which runs on the window's thread and says whether a
    /// window took it. An empty one only asks for the window. While <paramref name="starting"/> is true, a message waits for the first
    /// window instead.</summary>
    internal void Listen(Func<string, bool> deliver, Func<bool> starting)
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
                        if (starting()) Avalonia.Threading.Dispatcher.UIThread.Post(() => deliver(message));
                        // Hanging up without the byte says that the message was not taken. The sender tries again for a while.
                        else if (Handoff.Ask(work => Avalonia.Threading.Dispatcher.UIThread.Post(work), () => Waits(sender) && deliver(message), AnswerLimit) != true) break;
                        stream.WriteByte(1);   // taken, and the next one may come
                    }
                }
                catch (ObjectDisposedException) { return; }
                catch (SocketException) when (_socket is null) { return; }
                catch (Exception e) when (e is SocketException or IOException) { Thread.Sleep(50); }
            }
        }) { IsBackground = true, Name = "KillerPDF-IPC" }.Start();
    }

    // A copy that was frozen reads its mail when it wakes up, and by then the launch may have opened the file itself and hung up.
    private static bool Waits(Socket sender) => !(sender.Poll(0, SelectMode.SelectRead) && sender.Available == 0);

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
        // Only the holder's: another copy's socket has to stay.
        try { if (_lock != null && _path != null) File.Delete(_path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _lock?.Dispose();   // last, so nobody else is first while the socket is still here
        _lock = null;
    }
}
