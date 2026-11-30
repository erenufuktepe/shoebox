namespace Shoebox.Core.Model;

public sealed class PhotoEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Start { get; set; }
    public DateTime End { get; set; }
    public GeoPoint? Centroid { get; set; }
    public string? PlaceLabel { get; set; }
    public string Folder { get; set; } = "";
    public bool IsExisting { get; set; }
    public List<MediaItem> Items { get; } = new();
}
