using Shoebox.App.Thumbnails;
using Shoebox.Core.Model;
using Shoebox.Core.Session;

namespace Shoebox.App.ViewModels;

public sealed class EventViewModel
{
    private EventViewModel(
        string title, int year, Guid? id, bool isScreenshots, bool isOnDrive, string? placeLabel,
        IReadOnlyList<MediaItem> items, PreviewSession session, ThumbnailCache thumbnails)
    {
        Title = title;
        Year = year;
        Id = id;
        IsScreenshots = isScreenshots;
        IsOnDrive = isOnDrive;
        PlaceLabel = placeLabel;
        Items = items.Select(i => new ItemViewModel(i, session.IsOnDrive(i), thumbnails)).ToList();
        Bytes = items.Sum(i => i.File.Size);
        DateRange = items.Count == 0 ? "" : Format.DateRange(items.Min(i => i.TakenLocal), items.Max(i => i.TakenLocal));
    }

    public string Title { get; }

    public int Year { get; }

    public Guid? Id { get; }

    public bool IsScreenshots { get; }

    public bool IsOnDrive { get; }

    public string? PlaceLabel { get; }

    public IReadOnlyList<ItemViewModel> Items { get; }

    public long Bytes { get; }

    public string DateRange { get; }

    public string Size => $"{Format.Count(Items.Count)} · {Format.Bytes(Bytes)}";

    public string Header => $"{DateRange} · {Format.Count(Items.Count)} items";

    public bool CanRename => !IsScreenshots && !IsOnDrive;

    public string Key => IsScreenshots ? $"screenshots:{Year}" : Id!.Value.ToString();

    public static EventViewModel ForEvent(PhotoEvent e, PreviewSession session, ThumbnailCache thumbnails) =>
        new(e.Folder, e.Start.Year, e.Id, false, session.HasItemsOnDrive(e), e.PlaceLabel, e.Items, session, thumbnails);

    public static EventViewModel ForScreenshots(
        int year, IReadOnlyList<MediaItem> items, PreviewSession session, ThumbnailCache thumbnails) =>
        new(Core.Grouping.FolderNamer.ScreenshotFolder(year), year, null, true, false, null, items, session, thumbnails);

    public override string ToString() => Title;
}
