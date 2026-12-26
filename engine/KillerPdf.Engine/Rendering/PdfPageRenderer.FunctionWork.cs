using KillerPdf.Engine.Objects;

namespace KillerPdf.Engine.Rendering;

public sealed partial class PdfPageRenderer
{
    /// <summary>Says that a page's functions used up the work one render allows them.</summary>
    internal sealed class FunctionWorkException() : NotSupportedException(
        "The page's functions need more work than one page may use.");

    /// <summary>
    /// What the PostScript functions of one render may cost together, counted in calculator instructions.
    /// A function runs for every pixel or sample, so a small file can ask for more work than any computer
    /// finishes. Counting instructions, not time, stops such a page at the same place on every computer.
    /// </summary>
    internal sealed class FunctionWork(long limit, CancellationToken cancellationToken)
    {
        // The least one render allows, about 25 seconds of one processor core, and what the pixels of a large
        // render raise it to: as many instructions on every pixel as a whole program could hold before 2.0.2.
        private const long MinimumLimit = 1L << 33;
        private const long InstructionsPerPixel = 4096;
        // Reading a byte of a program costs about as much as running this many instructions.
        private const int InstructionsPerSourceByte = 32;
        // Threads count for themselves and report in steps, so parallel rows don't wait for each other.
        private const int ReportingStep = 65_536;

        private static readonly AsyncLocal<FunctionWork?> ActiveWork = new();
        [ThreadStatic] private static FunctionWork? _countedFor;
        [ThreadStatic] private static long _counted;

        private readonly Dictionary<(PdfStream Source, string Description), CalculatorProgram> _programs = [];
        private long _left = limit;

        /// <summary>The work of the render that is running, or a budget of its own outside one.</summary>
        internal static FunctionWork Current =>
            ActiveWork.Value ?? new FunctionWork(MinimumLimit, CancellationToken.None);

        internal static Scope Enter(long pixels, long? limit, CancellationToken cancellationToken)
        {
            FunctionWork? previous = ActiveWork.Value;
            ActiveWork.Value = new FunctionWork(
                limit ?? Math.Max(MinimumLimit, pixels * InstructionsPerPixel), cancellationToken);
            return new Scope(previous);
        }

        internal readonly struct Scope(FunctionWork? previous) : IDisposable
        {
            public void Dispose()
            {
                _countedFor = null;
                ActiveWork.Value = previous;
            }
        }

        internal void ThrowIfSpent()
        {
            if (Volatile.Read(ref _left) < 0) throw new FunctionWorkException();
        }

        internal void Spend(long instructions)
        {
            if (!ReferenceEquals(_countedFor, this)) (_countedFor, _counted) = (this, 0);
            if ((_counted += instructions) < ReportingStep) return;
            long counted = _counted;
            _counted = 0;
            Charge(counted);
        }

        /// <summary>
        /// Reads a program once per render. A page that sets the same color space again and again would
        /// otherwise compile its function every time.
        /// </summary>
        internal CalculatorProgram Program(PdfStream source, string description,
            Func<byte[]> decode, Func<byte[], CalculatorProgram> compile)
        {
            lock (_programs)
            {
                if (_programs.TryGetValue((source, description), out CalculatorProgram? known)) return known;
                ThrowIfSpent();
                byte[] bytes = decode();
                Charge((long)bytes.Length * InstructionsPerSourceByte);
                CalculatorProgram program = compile(bytes);
                _programs.Add((source, description), program);
                return program;
            }
        }

        private void Charge(long instructions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Interlocked.Add(ref _left, -instructions) < 0) throw new FunctionWorkException();
        }
    }

    /// <summary>
    /// Whether a color that can't be calculated is left out so the rest of the page shows: always when the work
    /// is used up, and with recovery also when its function is broken.
    /// </summary>
    private bool LeavesColorOut(Exception error) => error is FunctionWorkException
        || _document.UsesCompatibilityRecovery && error is FormatException or NotSupportedException;

    private static string LeftOutNote(Exception error) => error is FunctionWorkException
        ? error.Message : "A color with a damaged function was omitted.";

    /// <summary>Lets tests reach the end of a page's function work without spending it.</summary>
    internal long? FunctionWorkLimit { get; set; }
}
