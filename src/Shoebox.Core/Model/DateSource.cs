namespace Shoebox.Core.Model;

public enum DateSource
{
    ExifWithOffset,
    ExifLocal,
    QuickTimeWithOffset,
    QuickTimeUtc,
    FileName,
    FileCreated
}
