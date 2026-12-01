# Shoebox

Windows app that copies an iCloud Photos folder into date/place event folders. It never writes to, moves or deletes anything in the source folder.

## Requirements

.NET 10 SDK (`winget install Microsoft.DotNet.SDK.10`), Windows.

## Commands

- Build: `dotnet build`
- Test: `dotnet test`
- Run: `dotnet run --project src/Shoebox.App`

## Publish

```
dotnet publish src/Shoebox.App -p:PublishProfile=win-x64
```

This produces a single self-contained `Shoebox.exe` in `src/Shoebox.App/bin/Release/net10.0-windows/win-x64/publish/`. It needs no .NET install on the machine that runs it.

## First run

1. Install iCloud for Windows, sign in and turn on Photos.
2. In File Explorer, right-click `%USERPROFILE%\Pictures\iCloud Photos\Photos` and choose "Always keep on this device". Wait for the download to finish.
3. Open Shoebox and pick the Source (that Photos folder) and the Target (a folder on the external drive).
4. Press Scan and review the preview.
5. Press Copy.

Run it again later to pick up new photos and anything that was not downloaded yet.

Before deleting anything from the iPhone: safely remove the drive, plug it back in, and run Verify drive. Shoebox checks every copy by reading it back from the drive, but only a fresh Verify after re-plugging proves the files survived on the drive itself.

Shoebox never deletes anything. "Verify drive" re-reads every copied file, so it takes as long as a full read of the drive.

## Credits

Place names: GeoNames (geonames.org), CC BY 4.0

Thumbnail grid: VirtualizingWrapPanel (github.com/sbaeumlisberger/VirtualizingWrapPanel), MIT
