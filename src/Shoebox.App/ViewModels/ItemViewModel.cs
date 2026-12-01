using System.Globalization;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Shoebox.App.Thumbnails;
using Shoebox.Core.Model;

namespace Shoebox.App.ViewModels;

public sealed class ItemViewModel(MediaItem item, bool isOnDrive, ThumbnailCache thumbnails) : ObservableObject
{
    private WeakReference<BitmapSource>? _thumbnail;
    private bool _loading;
    private bool _failed;

    public string Path => item.File.Path;

    public string FileName => System.IO.Path.GetFileName(item.File.Path);

    public long Size => item.File.Size;

    public bool IsVideo => item.IsVideo;

    public bool DateGuessed => item.DateGuessed;

    public bool IsOnDrive => isOnDrive;

    public string ToolTip => string.Create(CultureInfo.CurrentCulture,
        $"{FileName}{Environment.NewLine}{item.TakenLocal:g}{(item.DateGuessed ? " (date guessed)" : "")}");

    // Read only by bindings of realized containers, so thumbnails load for visible items only.
    // Held weakly: an on-screen Image keeps it alive, the bounded cache decides the rest.
    public BitmapSource? Thumbnail
    {
        get
        {
            if (_thumbnail is not null && _thumbnail.TryGetTarget(out var thumbnail))
                return thumbnail;
            if (!_loading && !_failed)
            {
                _loading = true;
                _ = LoadThumbnailAsync();
            }
            return null;
        }
    }

    public bool ShowIcon => _thumbnail is null;

    private async Task LoadThumbnailAsync()
    {
        var thumbnail = await thumbnails.GetAsync(Path);
        _loading = false;
        if (thumbnail is null)
        {
            _failed = true;
            return;
        }
        _thumbnail = new WeakReference<BitmapSource>(thumbnail);
        OnPropertyChanged(nameof(Thumbnail));
        OnPropertyChanged(nameof(ShowIcon));
    }
}
