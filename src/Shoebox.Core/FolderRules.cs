namespace Shoebox.Core;

internal static class FolderRules
{
    public static void ValidatePair(string source, string target)
    {
        RequireFolder(source, "source");
        RequireFolder(target, "target");
        var s = Normalize(source);
        var t = Normalize(target);
        if (string.Equals(s, t, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The source and target must be different folders.");
        if (t.StartsWith(s, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The target folder cannot be inside the source folder.");
        if (s.StartsWith(t, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The source folder cannot be inside the target folder.");
    }

    public static void RequireFolder(string path, string role)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            throw new ArgumentException($"The {role} folder does not exist: {path}");
    }

    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }
}
