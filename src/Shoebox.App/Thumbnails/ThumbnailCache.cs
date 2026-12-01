using System.Windows.Media.Imaging;

namespace Shoebox.App.Thumbnails;

public sealed class ThumbnailCache(int size, int capacity)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<string, LinkedListNode<Entry>> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<Entry> _recent = new();

    public Task<BitmapSource?> GetAsync(string path)
    {
        lock (_gate)
        {
            if (_byPath.TryGetValue(path, out var node))
            {
                _recent.Remove(node);
                _recent.AddFirst(node);
                return node.Value.Thumbnail;
            }

            var entry = new Entry(path, ShellThumbnail.GetAsync(path, size));
            _byPath[path] = _recent.AddFirst(entry);
            if (_recent.Count > capacity)
            {
                _byPath.Remove(_recent.Last!.Value.Path);
                _recent.RemoveLast();
            }
            return entry.Thumbnail;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _byPath.Clear();
            _recent.Clear();
        }
    }

    private sealed record Entry(string Path, Task<BitmapSource?> Thumbnail);
}
