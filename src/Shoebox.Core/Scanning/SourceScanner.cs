using Shoebox.Core.Model;

namespace Shoebox.Core.Scanning;

public sealed record ScanResult(
    IReadOnlyList<SourceFile> Files,
    IReadOnlyList<string> NotDownloaded,
    IReadOnlyList<string> Ignored);

public sealed class SourceScanner
{
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    private static readonly HashSet<string> MediaExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".heic", ".heif", ".jpg", ".jpeg", ".png", ".dng", ".gif", ".webp", ".mov", ".mp4", ".m4v",
    };

    public ScanResult Scan(string root, CancellationToken ct)
    {
        var files = new List<SourceFile>();
        var notDownloaded = new List<string>();
        var ignored = new List<string>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = 0,
        };

        foreach (var path in Directory.EnumerateFiles(root, "*", options))
        {
            ct.ThrowIfCancellationRequested();
            if (!IsMediaExtension(Path.GetExtension(path)))
            {
                ignored.Add(path);
                continue;
            }

            var info = new FileInfo(path);
            if (IsPlaceholder(info.Attributes))
                notDownloaded.Add(path);
            else
                files.Add(new SourceFile(path, info.Length, info.CreationTime, info.LastWriteTimeUtc));
        }

        return new ScanResult(files, notDownloaded, ignored);
    }

    public static bool IsPlaceholder(FileAttributes attributes) =>
        (attributes & (RecallOnDataAccess | FileAttributes.Offline)) != 0;

    public static bool IsMediaExtension(string extension) => MediaExtensions.Contains(extension);
}
