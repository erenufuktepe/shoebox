using System.Globalization;

namespace Shoebox.Core.Grouping;

public static class PairKeys
{
    private const string EditedPrefix = "IMG_E";
    private const string OriginalPrefix = "IMG_";

    public static string For(string sourcePath)
    {
        var directory = Path.GetDirectoryName(sourcePath)?.ToLower(CultureInfo.InvariantCulture) ?? string.Empty;
        var baseName = NormalizeEdited(Path.GetFileNameWithoutExtension(sourcePath));
        return Path.Combine(directory, baseName.ToLower(CultureInfo.InvariantCulture));
    }

    private static string NormalizeEdited(string baseName) =>
        baseName.StartsWith(EditedPrefix, StringComparison.OrdinalIgnoreCase)
            ? OriginalPrefix + baseName[EditedPrefix.Length..]
            : baseName;
}
