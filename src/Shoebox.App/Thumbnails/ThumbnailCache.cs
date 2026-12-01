using System.Collections.Concurrent;
using System.Windows.Media.Imaging;

namespace Shoebox.App.Thumbnails;

public sealed class ThumbnailCache(int size)
{
    private readonly ConcurrentDictionary<string, Task<BitmapSource?>> _byPath = new(StringComparer.OrdinalIgnoreCase);

    public Task<BitmapSource?> GetAsync(string path) => _byPath.GetOrAdd(path, p => ShellThumbnail.GetAsync(p, size));
}
