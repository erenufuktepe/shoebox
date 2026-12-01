using Shoebox.Core.Options;
using Shoebox.Core.Settings;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Settings;

public class SettingsStoreTests
{
    [Fact]
    public void Missing_ReturnsDefaults()
    {
        using var dir = new TempDir();

        var settings = new SettingsStore(Path.Combine(dir.Path, "settings.json")).Load();

        Assert.Null(settings.Source);
        Assert.Null(settings.Target);
        Assert.Equal(ShoeboxOptions.Default, settings.Options);
    }

    [Fact]
    public void Corrupt_ReturnsDefaults()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        File.WriteAllText(path, "{ not json");

        var settings = new SettingsStore(path).Load();

        Assert.Null(settings.Source);
        Assert.Equal(ShoeboxOptions.Default, settings.Options);
    }

    [Fact]
    public void Save_CreatesFolder_AndRoundTrips()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "Shoebox", "settings.json");
        var store = new SettingsStore(path);
        var saved = new ShoeboxSettings(@"C:\Photos", @"E:\Backup", new ShoeboxOptions(
            CapBytes: 50L * 1024 * 1024 * 1024, TimeGap: TimeSpan.FromHours(3), DistanceGapKm: 25, ParallelCopies: 4));

        store.Save(saved);

        Assert.Contains(Environment.NewLine + "  ", File.ReadAllText(path));
        Assert.Equal(saved, store.Load());
    }

    [Fact]
    public void PartialOptions_FillDefaults()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "settings.json");
        File.WriteAllText(path, """{ "Source": "C:\\Photos", "Options": { "ParallelCopies": 3 } }""");

        var settings = new SettingsStore(path).Load();

        Assert.Equal(@"C:\Photos", settings.Source);
        Assert.Equal(ShoeboxOptions.Default with { ParallelCopies = 3 }, settings.Options);
    }
}
