using Shoebox.Core.Model;

namespace Shoebox.Core.Metadata;

public sealed class ScreenshotDetector
{
    private static readonly HashSet<(int, int)> PhoneScreenSizes =
    [
        (640, 960), (640, 1136), (750, 1334), (1080, 1920), (1242, 2208),
        (1125, 2436), (828, 1792), (1242, 2688), (1080, 2340), (1170, 2532),
        (1284, 2778), (1179, 2556), (1290, 2796), (1206, 2622), (1320, 2868),
    ];

    public bool IsScreenshot(string extension, MediaMetadata m)
    {
        if (m.ScreenshotTag)
        {
            return true;
        }

        return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
            && m.Make is null
            && m.Model is null
            && m.Width is int w
            && m.Height is int h
            && (PhoneScreenSizes.Contains((w, h)) || PhoneScreenSizes.Contains((h, w)));
    }
}
