using System.Globalization;
using System.IO;

namespace Shoebox.App.Services;

public static class AppLog
{
    private static readonly Lock Gate = new();

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Shoebox", "logs");

    public static void Info(string message) => Write("INFO", message);

    public static void Error(Exception e) => Write("ERROR", e.ToString());

    private static void Write(string level, string message)
    {
        var now = DateTime.Now;
        var line = string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");
        var path = Path.Combine(Folder, $"shoebox-{now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                File.AppendAllText(path, line);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never take the app down.
        }
    }
}
