using System.Globalization;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Shoebox.App.Thumbnails;
using Shoebox.Core.Model;

namespace Shoebox.App.ViewModels;

public sealed class ItemViewModel(MediaItem item, bool isOnDrive, ThumbnailCache thumbnails) : ObservableObject
{
    private bool _requested;
    private BitmapSource? _thumbnail;

    public string Path => item.File.Path;

    public string FileName => System.IO.Path.GetFileName(item.File.Path);

    public long Size => item.File.Size;

    public bool IsVideo => item.IsVideo;

    public bool DateGuessed => item.DateGuessed;

    public bool IsOnDrive => isOnDrive;

    public string ToolTip => string.Create(CultureInfo.CurrentCulture,
        $"{FileName}{Environment.NewLine}{item.TakenLocal:g}{(item.DateGuessed ? " (date guessed)" : "")}");

    // Read only by bindings of realized containers, so thumbnails load for visible items only.
    public BitmapSource? Thumbnail
    {
        get
        {
            if (!_requested)
            {
                _requested = true;
                _ = LoadThumbnailAsync();
            }
            return _thumbnail;
        }
    }

    public bool ShowIcon => _thumbnail is null;

    private async Task LoadThumbnailAsync()
    {
        var thumbnail = await thumbnails.GetAsync(Path);
        if (thumbnail is null) return;
        _thumbnail = thumbnail;
        OnPropertyChanged(nameof(Thumbnail));
        OnPropertyChanged(nameof(ShowIcon));
    }
}
