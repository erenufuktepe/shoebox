namespace Shoebox.Core;

public static class ShoeboxLog
{
    public static event Action<string>? Info;

    internal static void Write(string message) => Info?.Invoke(message);
}
