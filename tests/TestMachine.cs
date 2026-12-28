using System.IO;

/// <summary>Whether this computer is kept for tests that open windows and take the mouse and keyboard. A file says so,
/// which somebody has to put there by hand, so every other computer refuses. No test makes it.</summary>
internal static class TestMachine
{
    internal static bool IsMarked => File.Exists(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "killer-test-machine"));
}
