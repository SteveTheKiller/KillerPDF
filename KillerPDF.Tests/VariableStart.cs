using System.Collections;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace KillerPDF.Tests;

/// <summary>Starts a program with this one's variables and some more, without a window, and waits for it. Two of them may
/// differ only by case, which .NET's own start can't pass on.</summary>
internal static class VariableStart
{
    internal static void Run(string command, string[] more)
    {
        const uint noWindow = 0x08000000, unicodeEnvironment = 0x400;
        var variables = Environment.GetEnvironmentVariables().Cast<DictionaryEntry>().Select(entry => entry.Key + "=" + entry.Value).Concat(more)
            .OrderBy(variable => variable[..variable.IndexOf('=', 1)], StringComparer.OrdinalIgnoreCase);
        var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
        IntPtr block = Marshal.StringToHGlobalUni(string.Join("\0", variables) + "\0\0");
        try
        {
            if (!CreateProcess(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, false, noWindow | unicodeEnvironment, block, null, ref startup, out var started))
                throw new Win32Exception();
            uint waited = WaitForSingleObject(started.Process, 60_000);
            _ = CloseHandle(started.Thread);
            _ = CloseHandle(started.Process);
            if (waited != 0) throw new TimeoutException(command);
        }
        finally { Marshal.FreeHGlobal(block); }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        internal int Size;
        internal IntPtr Reserved, Desktop, Title;
        internal int X, Y, Width, Height, CharsX, CharsY, Fill, Flags;
        internal short Show, Reserved2Size;
        internal IntPtr Reserved2, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { internal IntPtr Process, Thread; internal int ProcessId, ThreadId; }

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcess(string? exe, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, IntPtr environment, string? directory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
