using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace KillerLauncher
{
    /// <summary>
    /// The setup window's way of closing a running KillerPDF, also one with no window: it asks the way the uninstaller
    /// does, so unsaved work still gets its prompt. It never ends the process. Setup without its window doesn't use it.
    /// </summary>
    internal static class RunningCopyClose
    {
        // App.xaml.cs answers this line by closing the app.
        private const string CloseRequest = "::KILLERPDF_CLOSE_FOR_UNINSTALL::";
        private const int StepMilliseconds = 250;
        private const int NoWindowMilliseconds = 5_000;
        private const int AnswerMilliseconds = 60_000;

        /// <summary>One running copy of the app.</summary>
        internal interface ICopy
        {
            bool HasExited { get; }
            bool HasWindow { get; }
            /// <summary>Closes its main window the normal way. False when it has none.</summary>
            bool CloseWindow();
            void SendCloseRequest();
            void Wait(int milliseconds);
        }

        /// <summary>Closes every copy that runs from <paramref name="directories"/> in this Windows session. False when
        /// one is still running, for example because its prompt was canceled.</summary>
        internal static bool CloseCopiesIn(string applicationName, params string[] directories)
        {
            string[] roots = directories
                .Select(directory => Path.GetFullPath(directory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar)
                .ToArray();
            int ownId, session;
            using (Process current = Process.GetCurrentProcess()) { ownId = current.Id; session = current.SessionId; }
            foreach (Process process in Process.GetProcesses())
            {
                using (process)
                {
                    if (process.Id != ownId && RunsFrom(process, roots, session)
                        && !Close(new RunningProcess(process, applicationName))) return false;
                }
            }
            return true;
        }

        internal static bool Close(ICopy copy)
        {
            bool asked = !copy.CloseWindow();
            if (asked) copy.SendCloseRequest();
            int withoutWindow = 0;
            for (int waited = 0; waited < AnswerMilliseconds; waited += StepMilliseconds)
            {
                if (copy.HasExited) return true;
                copy.Wait(StepMilliseconds);
                // A window means it is closing or waiting for an answer to its prompt.
                if (copy.HasWindow) { withoutWindow = 0; continue; }
                withoutWindow += StepMilliseconds;
                if (withoutWindow < NoWindowMilliseconds) continue;
                if (asked) break;
                // Its window only went to the tray.
                asked = true;
                withoutWindow = 0;
                copy.SendCloseRequest();
            }
            return copy.HasExited;
        }

        /// <summary>Sends the close request to one process, under the current pipe name and the one 1.8 used. Another
        /// process behind either name gets nothing.</summary>
        internal static bool Send(string applicationName, string accountId, int processId, int sessionId) =>
            SendTo(applicationName + ".OpenPipe." + accountId + "." + sessionId, processId)
            || SendTo(applicationName + ".OpenPipe", processId);

        private static bool SendTo(string pipeName, int processId)
        {
            try
            {
                using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.None,
                    TokenImpersonationLevel.Anonymous))
                {
                    client.Connect(1000);
                    if (!GetNamedPipeServerProcessId(client.SafePipeHandle.DangerousGetHandle(), out uint server)
                        || server != (uint)processId) return false;
                    byte[] line = Encoding.UTF8.GetBytes(CloseRequest + "\n");
                    client.Write(line, 0, line.Length);
                    client.Flush();
                    return true;
                }
            }
            catch (Exception ex) when (ex is TimeoutException || ex is IOException || ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        // An elevated copy's path can't be read from here. The install itself still finds that one.
        private static bool RunsFrom(Process process, string[] roots, int session)
        {
            try
            {
                if (process.SessionId != session) return false;
                string path = Path.GetFullPath(process.MainModule?.FileName ?? string.Empty);
                return roots.Any(root => path.StartsWith(root, StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        private sealed class RunningProcess : ICopy
        {
            private readonly Process _process;
            private readonly string _applicationName;

            internal RunningProcess(Process process, string applicationName)
            {
                _process = process;
                _applicationName = applicationName;
            }

            public bool HasExited => _process.HasExited;

            public bool HasWindow
            {
                get
                {
                    try
                    {
                        _process.Refresh();
                        return !_process.HasExited && _process.MainWindowHandle != IntPtr.Zero;
                    }
                    catch (InvalidOperationException) { return false; }
                }
            }

            public bool CloseWindow()
            {
                try
                {
                    // Its prompt opens over its own window, so that has to be in front of the setup window first.
                    if (_process.MainWindowHandle != IntPtr.Zero) SetForegroundWindow(_process.MainWindowHandle);
                    return _process.CloseMainWindow();
                }
                catch (InvalidOperationException) { return false; }
            }

            public void SendCloseRequest()
            {
                // Its prompt has to come up in front of the setup window.
                AllowSetForegroundWindow(_process.Id);
                using (WindowsIdentity user = WindowsIdentity.GetCurrent())
                    Send(_applicationName, user.User?.Value ?? string.Empty, _process.Id, _process.SessionId);
            }

            public void Wait(int milliseconds) => Thread.Sleep(milliseconds);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint serverProcessId);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);
    }
}
