namespace Shoebox.Core.Session;

public sealed class DriveLocks
{
    public static readonly DriveLocks None = new(new HashSet<Guid>(), []);

    private readonly IReadOnlySet<Guid> _eventIds;
    private readonly IReadOnlyCollection<string> _directories;

    public DriveLocks(IReadOnlySet<Guid> eventIds, IEnumerable<string> directories)
    {
        _eventIds = eventIds;
        _directories = directories.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public bool HasEvent(Guid eventId) => _eventIds.Contains(eventId);

    public bool HasFolder(string folder) => _directories.Any(d => InFolder(d, folder));

    private static bool InFolder(string directory, string folder) =>
        folder.Length > 0
        && (directory.Equals(folder, StringComparison.OrdinalIgnoreCase)
            || directory.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
}
