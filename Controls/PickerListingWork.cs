using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace KillerPDF.Controls
{
    public sealed class PickerListingWork : IDisposable
    {
        private readonly SemaphoreSlim _workers = new SemaphoreSlim(2);
        private CancellationTokenSource? _pending;
        private bool _closed;

        /// <summary>How long a request may take to read before it is abandoned.</summary>
        internal TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(15);

        public void Cancel() { _pending?.Cancel(); _pending = null; }
        public void Dispose() { _closed = true; Cancel(); }

        public Task RunAsync<T>(Func<CancellationToken, T> read, Func<T, CancellationToken, Task> publish, Action<Exception> failed)
        {
            if (_closed) return Task.CompletedTask;
            Cancel();
            var request = _pending = new CancellationTokenSource();
            return CompleteAsync(request, read, publish, failed);
        }

        private async Task CompleteAsync<T>(CancellationTokenSource request, Func<CancellationToken, T> read,
            Func<T, CancellationToken, Task> publish, Action<Exception> failed)
        {
            // Two clocks, kept apart. The request token ends only when a newer request replaces this
            // one; the deadline also ends when the read itself runs past RequestTimeout. The deadline
            // starts when the read starts, so time spent waiting for a slot or a thread on a busy
            // machine is not charged to it, and a read that finished always wins, even when the
            // deadline lapses before its result is collected.
            var token = request.Token;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            try
            {
                await _workers.WaitAsync(token);
                // A read that hangs on a dead network path cannot be interrupted, so the slot goes
                // back when the request is abandoned, not only when the read returns.
                int released = 0;
                void ReleaseSlot() { if (Interlocked.Exchange(ref released, 1) == 0) _workers.Release(); }
                Task<T> reading;
                try
                {
                    reading = Task.Run(() =>
                    {
                        try
                        {
                            deadline.CancelAfter(RequestTimeout);
                            deadline.Token.ThrowIfCancellationRequested();
                            return read(deadline.Token);
                        }
                        finally { ReleaseSlot(); }
                    });
                }
                catch { ReleaseSlot(); throw; }
                await Task.WhenAny(reading, Task.Delay(Timeout.Infinite, deadline.Token));
                if (!reading.IsCompleted)
                {
                    ReleaseSlot();
                    throw new OperationCanceledException(deadline.Token);
                }
                T result = await reading;
                // Showing a listing that is in is never on the read's clock; only a newer request stops it.
                if (!_closed && ReferenceEquals(_pending, request)) await publish(result, token);
            }
            catch (OperationCanceledException)
            {
                // A newer request or Cancel() replaced this one: nothing to report. Otherwise the read
                // outlasted its deadline.
                if (!_closed && !token.IsCancellationRequested && ReferenceEquals(_pending, request))
                    failed(new TimeoutException(new Win32Exception(1460).Message));
            }
            catch (Exception error)
            {
                if (!_closed && !token.IsCancellationRequested && ReferenceEquals(_pending, request)) failed(error);
            }
            finally
            {
                if (ReferenceEquals(_pending, request)) _pending = null;
                request.Dispose();
            }
        }

        public static async Task PublishAsync<T>(IReadOnlyList<T> rows, Action clear, Action<T> add,
            Func<Task> yield, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            clear();
            for (int offset = 0; offset < rows.Count; offset += 128)
            {
                token.ThrowIfCancellationRequested();
                int end = Math.Min(offset + 128, rows.Count);
                for (int index = offset; index < end; index++) { token.ThrowIfCancellationRequested(); add(rows[index]); }
                if (end < rows.Count) await yield();
            }
        }
    }

    public sealed class PickerListingResult
    {
        public PickerListingResult(IReadOnlyList<PickerEntry> entries, bool exists, bool complete, string? error = null)
        { Entries = entries; Exists = exists; Complete = complete; Error = error; }
        public IReadOnlyList<PickerEntry> Entries { get; }
        public bool Exists { get; }
        public bool Complete { get; }
        public string? Error { get; }
    }

    public static class PickerDirectoryListing
    {
        public const int MaximumEntries = 10000;

        public static PickerListingResult Read(string directory, bool showHidden, CancellationToken token)
        {
            var entries = new List<PickerEntry>();
            bool complete = true;
            string? failure = null;
            try
            {
                token.ThrowIfCancellationRequested();
                var source = new DirectoryInfo(directory);
                if (!source.Exists) return new PickerListingResult(entries, false, false);
                int visited = 0;
                var clock = Stopwatch.StartNew();
                foreach (var info in source.EnumerateFileSystemInfos())
                {
                    token.ThrowIfCancellationRequested();
                    if (++visited > MaximumEntries || clock.Elapsed > TimeSpan.FromSeconds(10))
                        return new PickerListingResult(entries, true, false, new Win32Exception(234).Message);
                    try
                    {
                        if (!showHidden && ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || info.Name.StartsWith(".", StringComparison.Ordinal))) continue;
                        bool folder = (info.Attributes & FileAttributes.Directory) != 0;
                        entries.Add(new PickerEntry(info.Name, info.FullName, folder, folder ? 0 : ((FileInfo)info).Length, info.LastWriteTime));
                    }
                    catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                    { complete = false; failure = error.Message; }
                }
#if !(NET48 || WINDOWS)
                // The desktop's icons are read from its theme and decoded here, on the worker, so the rows that bind them
                // on the interface's thread find each one ready.
                Services.ShellIcons.Warm(System.Linq.Enumerable.Select(entries, e => (e.FullPath, e.IsFolder)), token);
#endif
                return new PickerListingResult(entries, true, complete, failure);
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException)
            { return new PickerListingResult(new List<PickerEntry>(), false, false); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException || error is System.Security.SecurityException)
            { return new PickerListingResult(entries, true, false, error.Message); }
        }
    }
}
