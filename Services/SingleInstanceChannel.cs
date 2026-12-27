using System.IO;
using System.IO.Pipes;
using System.Globalization;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using KillerFamily.Deployment;

namespace KillerPDF.Services;

internal sealed partial class SingleInstanceChannel(string applicationName, string accountId, int sessionId)
{
    /// <summary>The longest forwarded message: a path or URL plus its newline.</summary>
    internal const int MaximumMessageBytes = 32 * 1024;
    /// <summary>How long a connected sender has to deliver its whole message.</summary>
    internal static readonly TimeSpan MessageDeadline = TimeSpan.FromSeconds(2);

    private readonly string scope = accountId + "." + sessionId.ToString(CultureInfo.InvariantCulture);
    public string MutexName => @"Local\" + applicationName + ".SingleInstance." + scope;
    public string PipeName => applicationName + ".OpenPipe." + scope;

    /// <summary>
    /// The pipe only this user account may open (SYSTEM keeps its usual access), so a forwarded
    /// open can come from this user's own launches and nothing else.
    /// </summary>
    public NamedPipeServerStream CreateServer()
    {
        var security = new PipeSecurity();
        // The owner is set to the user even when elevated, where Windows would make it
        // Administrators, so a sender's owner check below matches either way.
        security.SetOwner(new SecurityIdentifier(accountId));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(accountId),
            PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous, 0, 0, security);
    }

    /// <summary>
    /// Reads one newline-terminated UTF-8 message, or returns null when the sender stalls past
    /// <paramref name="deadline"/>, sends more than <paramref name="maximumBytes"/>, or disconnects
    /// before a newline. A silent or flooding client can no longer hold the only pipe instance.
    /// </summary>
    internal static string? ReadMessage(Stream stream, int maximumBytes, TimeSpan deadline)
    {
        using var cancel = new CancellationTokenSource(deadline);
        var received = new MemoryStream();
        byte[] buffer = new byte[1024];
        try
        {
            while (true)
            {
                int read = stream.ReadAsync(buffer, cancel.Token).AsTask().GetAwaiter().GetResult();
                if (read == 0) return null;
                int newline = Array.IndexOf(buffer, (byte)'\n', 0, read);
                int take = newline >= 0 ? newline : read;
                if (received.Length + take > maximumBytes) return null;
                received.Write(buffer, 0, take);
                if (newline >= 0)
                    return Encoding.UTF8.GetString(received.GetBuffer(), 0, (int)received.Length).TrimEnd('\r');
            }
        }
        catch (OperationCanceledException) { return null; }
        catch (IOException) { return null; }
    }

    internal static bool IsOwnedBy(SecurityIdentifier? owner, SecurityIdentifier? user) =>
        owner is not null && user is not null && owner == user;

    public int ForwardLaunch(string? path, int timeoutMilliseconds = 3000)
    {
        return TrySend(path, timeoutMilliseconds) ? 0 : 1;
    }

    public bool TrySend(string? path, int timeoutMilliseconds = 3000)
    {
        try
        {
            // Only a pipe this user owns gets the path, so another account that made this name first
            // cannot collect the paths and links this user opens. .NET's CurrentUserOnly compares the
            // owner with the token's Owner, which is Administrators when elevated, so an elevated
            // sender refused our own pipe; the user SID is the owner CreateServer always sets.
            using var client = new NamedPipeClientStream(".", PipeName,
                PipeAccessRights.WriteData | PipeAccessRights.ReadPermissions, PipeOptions.None,
                TokenImpersonationLevel.None, HandleInheritability.None);
            client.Connect(timeoutMilliseconds);
            using (var identity = WindowsIdentity.GetCurrent())
                if (!IsOwnedBy(client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier, identity.User))
                    return false;
            using var writer = new StreamWriter(client, new UTF8Encoding(false)) { AutoFlush = true };
            writer.WriteLine(path ?? "");
            return true;
        }
        catch { return false; }
    }

    /// <summary>
    /// Sends one message and waits for the running copy's answer. <paramref name="connect"/> covers waiting for its pipe,
    /// <paramref name="answer"/> the rest, so a copy that takes the connection and then hangs can't hold this launch.
    /// </summary>
    internal HandoffAnswer Send(string message, TimeSpan connect, TimeSpan answer)
    {
        try
        {
            // The same owner check as in TrySend. Reading and writing can both be canceled only on an asynchronous pipe.
            using var client = new NamedPipeClientStream(".", PipeName,
                PipeAccessRights.ReadData | PipeAccessRights.WriteData | PipeAccessRights.ReadPermissions, PipeOptions.Asynchronous,
                TokenImpersonationLevel.None, HandleInheritability.None);
            client.Connect((int)connect.TotalMilliseconds);
            using (var identity = WindowsIdentity.GetCurrent())
                if (!IsOwnedBy(client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier, identity.User))
                    return HandoffAnswer.None;
            using var cancel = new CancellationTokenSource(answer);
            byte[] said = new byte[1];
            client.WriteAsync(Encoding.UTF8.GetBytes(Waits + message + "\n"), cancel.Token).AsTask().GetAwaiter().GetResult();
            int read = client.ReadAsync(said, cancel.Token).AsTask().GetAwaiter().GetResult();
            return read == 0 ? HandoffAnswer.None : said[0] == TakenByte ? HandoffAnswer.Taken : HandoffAnswer.Leaving;
        }
        // A KillerPDF from before 2.0.2 only reads its pipe and can't answer, so its copy counts as having the file.
        catch (UnauthorizedAccessException) { return TrySend(message, (int)connect.TotalMilliseconds) ? HandoffAnswer.Taken : HandoffAnswer.None; }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or InvalidOperationException) { return HandoffAnswer.None; }
    }

    private const byte TakenByte = 1, LeavingByte = 2;
    // In front of a message whose sender waits for the answer. No path or link can start with it.
    private const char Waits = '\u0001';

    /// <summary>
    /// Takes the mark off a message and returns whether its sender still wants it opened, to be asked right before that. A copy that
    /// was frozen reads its mail when it wakes up, and by then the launch may have opened the file itself.
    /// </summary>
    internal static Func<bool> Wanted(NamedPipeServerStream server, ref string message)
    {
        if (!message.StartsWith(Waits)) return () => true;
        message = message[1..];
        return () => PeekNamedPipe(server.SafePipeHandle, 0, 0, 0, 0, 0);
    }

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool PeekNamedPipe(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, nint buffer, uint size, nint read, nint available, nint left);

    /// <summary>Tells the sender whether its message was taken. Null says nothing. A sender that has left already, such as setup, is fine.</summary>
    internal static void Reply(NamedPipeServerStream server, bool? taken)
    {
        if (taken is null) return;
        using var cancel = new CancellationTokenSource(MessageDeadline);
        try { server.WriteAsync(new[] { taken.Value ? TakenByte : LeavingByte }, cancel.Token).AsTask().GetAwaiter().GetResult(); }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidOperationException) { }
    }
}

/// <summary>The place a running copy holds with a mutex. Windows frees it when that copy ends in any way.</summary>
internal sealed class InstancePlace(SingleInstanceChannel channel) : ICopyPlace, IDisposable
{
    // A window that is busy for this long doesn't answer Windows either, which calls it "not responding".
    internal static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5);
    /// <summary>How long a launch waits for the running copy: a little longer than that copy takes to give up on its window.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(6);

    private Mutex? _mutex;

    internal SingleInstanceChannel Channel => channel;

    public bool IsHeld
    {
        get
        {
            try
            {
                if (!Mutex.TryOpenExisting(channel.MutexName, out Mutex? held)) return false;
                held.Dispose();
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
        }
    }

    /// <summary>Claimed and released on one thread, as a mutex asks for.</summary>
    public bool TryClaim()
    {
        var mutex = new Mutex(true, channel.MutexName, out bool created);
        if (!created)
        {
            // Not kept: a handle to somebody else's place would make it look taken after that copy has ended.
            mutex.Dispose();
            return false;
        }
        _mutex = mutex;
        return true;
    }

    public HandoffAnswer Send(string message) => channel.Send(message, Patience, Patience);

    public void Dispose()
    {
        try { _mutex?.ReleaseMutex(); }
        catch (ApplicationException) { }   // claimed on another thread; closing the handle frees it too
        _mutex?.Dispose();
        _mutex = null;
    }
}
