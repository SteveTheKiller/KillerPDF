using System.Text;

namespace KillerPDF;

/// <summary>How Open containing folder asks the file manager to show a file selected. Pure, so the tests link it.</summary>
internal static class FolderShow
{
    /// <summary>gdbus arguments for org.freedesktop.FileManager1.ShowItems with the file as its one URI. Every byte outside
    /// the unreserved set and the slash is percent-encoded, so a quote or a bracket in the name cannot break the GVariant list.</summary>
    internal static string[] ShowItemsArguments(string path) =>
        ["call", "--session", "--dest", "org.freedesktop.FileManager1", "--object-path", "/org/freedesktop/FileManager1",
         "--method", "org.freedesktop.FileManager1.ShowItems", $"['{FileUri(path)}']", "''"];

    private static string FileUri(string path)
    {
        var uri = new StringBuilder("file://");
        foreach (byte b in Encoding.UTF8.GetBytes(path))
            uri.Append(b is (>= (byte)'a' and <= (byte)'z') or (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'0' and <= (byte)'9')
                or (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~' or (byte)'/' ? ((char)b).ToString() : $"%{b:X2}");
        return uri.ToString();
    }
}
