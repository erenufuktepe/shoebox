using System.Text.Json;
using Shoebox.Core.Options;

namespace Shoebox.Core.Settings;

public sealed record ShoeboxSettings(string? Source, string? Target, ShoeboxOptions Options)
{
    public static ShoeboxSettings Default { get; } = new(null, null, ShoeboxOptions.Default);
}

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string DefaultPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Shoebox", "settings.json");

    public ShoeboxSettings Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            var settings = JsonSerializer.Deserialize<ShoeboxSettings>(stream, Json);
            if (settings is null) return ShoeboxSettings.Default;
            return settings.Options is null ? settings with { Options = ShoeboxOptions.Default } : settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return ShoeboxSettings.Default;
        }
    }

    public void Save(ShoeboxSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(s, Json));
    }
}
