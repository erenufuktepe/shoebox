using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

public sealed record ExistingEvent(Guid Id, string Folder, DateTime Start, DateTime End, GeoPoint? Centroid);
