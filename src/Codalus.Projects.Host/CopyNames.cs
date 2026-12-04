namespace Codalus.Projects.Host;

/// <summary>The names copies get in their own folder (#682).</summary>
internal static class CopyNames
{
    /// <summary>
    /// Where a copy of <paramref name="source"/> goes in its own folder, as in the classic IDE and the file manager:
    /// <c>Order - Copy.cs</c>, then <c>Order - Copy (2).cs</c> and on, the first that's free; a folder's is
    /// <c>Models - Copy</c>, a dot file's <c>.editorconfig - Copy</c>.
    /// </summary>
    public static string Destination(string source)
    {
        var directory = Path.GetDirectoryName(source)!;
        var name = Path.GetFileName(source);
        var stem = Directory.Exists(source) ? name : Path.GetFileNameWithoutExtension(name);
        if (stem.Length == 0)
        {
            stem = name;
        }

        var extension = name[stem.Length..];
        for (var n = 1; ; n++)
        {
            var candidate = Path.Combine(directory, stem + (n == 1 ? " - Copy" : $" - Copy ({n})") + extension);
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
            {
                return candidate;
            }
        }
    }
}
