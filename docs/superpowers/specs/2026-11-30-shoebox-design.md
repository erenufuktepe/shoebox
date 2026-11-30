# Shoebox — design

Date: 2026-11-30
Status: approved 2026-11-30

## Intent

The user wants to get their iPhone photo library onto an external hard drive,
sorted by when and where each photo was taken, so that later they can free up
space on the iPhone. iCloud for Windows already syncs the library to this PC.
Shoebox reads that synced folder and copies every photo and video into a sorted
tree on a target drive.

Shoebox only copies. Deleting anything, anywhere, is out of scope for now. The
user will decide later, on their own, what to remove from the iPhone.

Success: the user points Shoebox at the iCloud Photos folder and the external
drive, checks a preview of the events, presses Copy, and gets a sorted folder tree
with every file intact and verified. They can rerun it later and only the new
photos get copied.

## Goals

- Copy every photo and video from the iCloud Photos sync folder into
  `<target>/<Year>/<YYYY-MM Place>/`.
- Group photos into events automatically, based on gaps in time and place.
- Put screenshots in their own `Screenshots/<Year>/` folder.
- Show a preview of the events before anything is copied. The user can rename an
  event and give a place to photos that have no location.
- Verify every copy by hash. Never leave a partial file behind.
- Reruns are incremental: files already in the target are skipped.
- Copy at most 200 GB per run (adjustable). The next run picks up where this one
  stopped.
- Fast: copying should be limited by the disk, not by Shoebox.

## Non-goals

- Deleting from the iPhone, iCloud, the sync folder or the target.
- Downloading from iCloud directly. iCloud for Windows does the download.
- Organizing albums inside the iPhone Photos app.
- Finding near-duplicates or similar shots. Only identical files (same hash)
  count as duplicates.
- Editing photos or their metadata.
- macOS or Linux.

## Anti-goals (failure even if it "works")

- Shoebox changes, moves or deletes anything in the source folder.
- A file is silently skipped or lost. Every source file ends up in exactly one of
  three states, shown in the run report: copied, already present, or skipped
  (with a reason).
- The target holds a partially written or corrupt file.
- Shoebox calls the internet. Everything runs offline, with no telemetry.

## Constraints

- Windows 11. The source is the iCloud for Windows Photos folder, usually
  `%USERPROFILE%\Pictures\iCloud Photos\Photos`, but the user chooses the folder.
- The source may contain cloud-only placeholder files (Windows Files On-Demand).
  Reading one would start a download. Shoebox skips any file marked
  `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` or `FILE_ATTRIBUTE_OFFLINE` and reports
  it as "not downloaded yet".
- The target may be NTFS or exFAT (external drive). Folder names must be valid on
  both: strip `\ / : * ? " < > |`, trim trailing dots and spaces. Non-ASCII
  letters are fine (e.g. "Türkiye").
- Copy at most 200 GB per run by default. The cap is a setting.

### What the real source folder looks like (checked 2026-11-30, sync in progress)

- One flat folder, `%USERPROFILE%\Pictures\iCloud Photos\Photos`, with no
  subfolders. About 13,300 files and 115 GB.
- Extensions: `.HEIC` 7,236, `.jpg` 4,530, `.png` 732, `.mp4` 408, `.MOV` 281,
  `.jpeg` 129, `.WEBP` 1. Case varies, so matching must be case-insensitive and
  `.webp` is added to the list.
- Names: 8,585 `IMG_####`, 4,874 UUID names (saved and messaging-app images), and
  some `#####_x264.mp4`. 1,423 names end in `(n)`. iCloud for Windows adds that
  suffix when names clash, for example because `IMG_` numbers wrap at 9999. So a
  `(n)` file is usually a different photo, not a duplicate. Only the hash decides
  what is a duplicate.
- Metadata in the synced files (18 sample files read 2026-11-30):
  - iPhone camera HEIC and MOV: full metadata. Date with timezone offset, GPS,
    model, lens. Nothing is stripped by iCloud for Windows.
  - Screenshots (PNG): date (no offset), "Screenshot" tag, no GPS.
  - `IMG_<UUID>.jpeg`: iPhone camera date + offset + model, but no GPS in 2 of
    2 samples. Unknown yet whether those photos had a location on the phone.
  - UUID-named `.jpg`/`.mp4` (saved and messaging-app media): no EXIF at all.
    They fall back to file creation time and usually have no place.
- Live Photos: only 94 HEIC+MOV pairs share a base name. Most Live Photos arrive
  as the still only. Pairing is still done, but it is a small case.
- **Every file is currently a cloud-only placeholder** (attributes `Offline` +
  `RecallOnDataAccess`). iCloud for Windows uses Files On-Demand, so files are
  not on disk until opened or until the folder is set to "Always keep on this
  device". See "Getting files local" below.

### Getting files local (user's decision: option 1)

- The user right-clicks the `iCloud Photos\Photos` folder once and chooses
  **"Always keep on this device"**. iCloud for Windows then downloads the whole
  library (about 115 GB) in the background.
- Shoebox never starts a download itself. It must not open a placeholder file
  for any reason, including reading metadata or making thumbnails. Placeholders
  are found from file attributes alone, which doesn't download anything.
- The preview and the report show "not downloaded yet: N". If N > 0, a short
  hint tells the user to use "Always keep on this device" and run again later.
  Those files are picked up on the next run.
- Rejected: Shoebox downloading files itself by opening placeholders. The first
  scan could take hours, it depends on iCloud being responsive, and one stuck
  download would stall the run.

## Approaches considered

1. **C# / .NET 10 (LTS) + WPF — chosen.** Compiled, parallel I/O,
   `MetadataExtractor` reads EXIF and QuickTime metadata from HEIC, JPEG, PNG,
   MOV and MP4 in-process. Native access to Windows file attributes (placeholder
   detection). Ships as one self-contained `.exe`.
2. **Rust + Tauri.** About as fast, smaller binary. HEIC and MOV metadata crates
   are less mature, and the UI is a web view. More work for no real gain.
3. **Python + PySide6 + exiftool.** Quickest to build, broadest format support.
   Slower (external process), heavy packaging, least solid.

The user picked 1. C++ and Java were dropped: more effort or a runtime
dependency, with weaker metadata libraries.

## Decided by the user

- Language/stack: C# / .NET with WPF (approach 1).
- Folder layout: `Year/YYYY-MM Place/`.
- Events are grouped automatically by gaps in time and place.
- A preview of the events is shown before copying.
- No deletion of any kind.
- Each run stops at 200 GB.
- Name: anything simple, does not have to be a Greek god. "Shoebox" is the
  proposal.

## Design

### Solution layout

```
shoebox/
  Shoebox.sln
  src/Shoebox.Core/        class library: all logic, no UI
  src/Shoebox.App/         WPF app (MVVM, CommunityToolkit.Mvvm)
  tests/Shoebox.Core.Tests xUnit, mirrors Shoebox.Core
  data/                    GeoNames source + build script for the place index
```

All behaviour lives in `Shoebox.Core`, so it can be tested without the UI.
`Shoebox.App` only binds view models to Core services.

### Pipeline

```
Scan → Read metadata → Geocode → Group into events → Preview (user edits) → Plan → Copy + verify → Report
```

1. **Scan** (`SourceScanner`). Walk the source folder recursively. Collect
   photo and video extensions (`.heic .heif .jpg .jpeg .png .dng .gif .mov .mp4
   .m4v .webp`, case-insensitive). Skip cloud-only placeholders and record them. Never
   opens a file for writing.

2. **Read metadata** (`MetadataReader`, `MetadataExtractor` library). Runs in
   parallel. Per file:
   - **Taken time**, in this order:
     1. EXIF `DateTimeOriginal` + `OffsetTimeOriginal`
     2. QuickTime `com.apple.quicktime.creationdate` (has an offset), then
        QuickTime `CreationTime` (UTC)
     3. A date in the filename (e.g. `20260704_153012`)
     4. File **creation** time. iCloud for Windows sets it to the photo's date
        in the library; checked on real files, it matched the EXIF time to the
        minute. Last-write time is not used: it moves when a photo is edited on
        the phone.
     Sources 3 and 4 mark the item as "date guessed" in the preview.
   - **Local date for folders.** Folders use the local time where the photo was
     taken. If only UTC is known and there is GPS, convert using the offset of
     the nearest photo that has one. Otherwise use the PC's timezone.
   - **GPS**: EXIF GPS or QuickTime `ISO6709` location.
   - **No full hash during the scan** (builder's call). The preview is built from
     metadata only, which reads just the file headers, so it appears quickly.
     SHA-256 is computed during the copy (see Plan and Copy). A source hash cache
     in the index (source path + size + last-write time → hash) lets reruns skip
     known files without reading them again.

3. **Geocode** (`PlaceLookup`). Offline lookup of the nearest populated place,
   using the GeoNames `cities1000` dataset (CC BY 4.0, credited in the About
   box). The dataset is converted at build time into a compact binary embedded in
   the exe (name, admin1, country, lat, lon), and searched with a k-d tree. A
   place is used only if it is within 30 km. Otherwise the event is named after
   the admin region or the country. Place label: `City, Country`
   (e.g. `Istanbul, Türkiye`, `Columbia, United States`).

3b. **Screenshots** (`ScreenshotDetector`, user's request). Screenshots go to
   `<target>/Screenshots/<Year>/`, not into events, and take no part in event
   grouping. Per-year subfolders are the builder's call, since there are
   hundreds of them. A file is a screenshot if:
   - EXIF `UserComment` is `Screenshot`, or XMP has `Screenshot`. iOS writes
     both. Checked on 5 of 5 real PNG screenshots; this is the main rule.
   - Or, as a fallback for older ones: a PNG with no camera `Make`/`Model` whose
     size is exactly an iPhone screen size (portrait or landscape).
   JPEGs are never treated as screenshots by size alone: iOS saves screenshots
   as PNG, and screen-sized JPEGs are usually saved or shared images.
   Screenshots keep their date (EXIF `DateTimeOriginal`, local time, no offset).
   In the preview they are one "Screenshots" group per year, and the user can
   move items out of it into an event, or into it.

4. **Group into events** (`EventGrouper`). Sort items by taken time. Start a new
   event when:
   - more than **6 hours** pass between consecutive photos, or
   - a photo is more than **50 km** from the event's running centroid.
   Photos without GPS join the event whose time span they fall into (with the
   6-hour gap rule). If none fits, they go to an event with no place.
   - **Event name**: the place with the most photos in the event. A photo with no
     place goes to `Unknown`.
   - **Folder**: `<Year of event start>/<YYYY-MM of event start> <Place>`. A trip
     from June 28 to July 3 stays together under `2026-06`.
   - Two events with the same folder name (e.g. many everyday events at home in
     one month) share that folder. This is intended: everyday home photos for a
     month end up together, and trips stand out.
   - Both thresholds (6 h, 50 km) are settings.
   - **Live Photos and edited copies**: files with the same base name in the
     same source folder (`IMG_1234.HEIC` + `IMG_1234.MOV`, `IMG_E1234.HEIC`) are
     kept together. They take the event of the still photo.

5. **Preview** (WPF). A list of events, grouped by year. Each row shows the
   folder name, date range, photo/video count, total size, and a strip of up to
   8 thumbnails. Thumbnails come from the Windows Shell thumbnail API. HEIC
   thumbnails need the HEIF Image Extensions; if they are missing, show a file
   icon. The user can:
   - rename an event's place (changes the folder name),
   - select items (in `Unknown` or any event) and move them to another event, or
     give them a new place name,
   - see a "date guessed" badge and a "not downloaded yet" count.
   Above the list: the total to copy, the size already in the target, and the
   200 GB cap with how much this run will copy.
   Corrections are never written to the photo files.

   **Stable across runs** (builder's call). A library larger than the cap, or
   new photos arriving later, means several runs. Folders must not change from
   one run to the next:
   - Once a file is copied, its folder is fixed. The index records it.
   - Edits are saved in the index: renamed places, and photos moved or given a
     place. Later runs apply them again.
   - New photos are first matched to existing events. A photo whose time falls
     inside an existing event's span (or within the 6-hour gap of it) and within
     50 km of it joins that event's existing folder. Only the photos left over
     are grouped into new events.
   - The preview marks events that already exist on the target as "already on
     drive". Only new events and new photos are editable.

6. **Plan** (`CopyPlanner`). Turn the events into a list of
   `(source, targetPath, size)`. Dedupe: first skip source files whose
   path + size + last-write time is already in the index. For the rest, a file is
   a candidate duplicate only if some indexed file has the same size. Only then
   hash the source and compare. Dedupe compares only against files Shoebox
   copied itself (its index). Other files on the drive are ignored (builder's
   call): the worst case is a duplicate, never a missing photo.
   Within a target folder, a name clash with a different hash gets a suffix
   (`IMG_1234 (2).HEIC`). Order by event start time and stop adding once the
   cap is reached, never splitting a Live Photo pair.

7. **Copy + verify** (`CopyEngine`).
   - Copy to `<name>.shoebox-partial` in the target folder with a large buffer
     (1 MB), then hash the copy, compare, and rename into place.
   - On a mismatch: delete the partial file (Shoebox's own temp file only), retry
     once, then report a failure.
   - Keep the source's creation and last-write times on the copy.
   - Copy a few files in parallel (default 2, setting), since an external HDD
     prefers sequential I/O. Cancel is safe: a partial file never gets its real
     name.
   - Progress: files, bytes, speed, time left.

8. **Target index** (`TargetIndex`). SQLite at `<target>/.shoebox/index.db`:
   hash, size, relative path, source path, source size + last-write time,
   copied-at, event id. Also events (id, folder, span, centroid) and user edits.
   The index lives inside the target folder the user picks. Shoebox only looks at
   that folder.
   **Every run checks the index against the drive** (builder's call): each
   indexed file must still exist with the same size. A missing or different file
   is dropped from the index and copied again, and the report says so. Because
   the user plans to clear the iPhone from these results, "already present" must
   mean "present now". A full re-hash is offered as a separate "Verify drive"
   action, not run every time.
   Stale `.shoebox-partial` files from a crash are cleaned on startup (Shoebox's
   own temp files only).

9. **Report**. At the end, show and save to `<target>/.shoebox/runs/<timestamp>.txt`:
   counts copied / already present / not downloaded / failed (with reasons),
   bytes, duration, and whether the cap stopped the run.

### Settings

Stored in `%APPDATA%\Shoebox\settings.json`: last source and target, cap (GB),
time gap (h), distance gap (km), parallel copies.

### Errors

- Source or target missing → clear message, nothing runs.
- Not enough free space on the target for this run's plan → warn before copying.
- Unreadable file or unreadable metadata → item still copied, using its fallback
  date and `Unknown` place, and flagged in the report.
- A copy failure never stops the run. It is listed in the report.

### Tests (xUnit, `tests/Shoebox.Core.Tests`, `dotnet test`)

- Metadata: sample HEIC/JPEG/MOV/MP4 fixtures (stored in the repo, a few KB, with
  known date/GPS), fallback order, offset handling.
- Geocoder: known coordinates → expected city; the 30 km cutoff; ocean → country
  or `Unknown`.
- EventGrouper: time gap, distance gap, no-GPS joining, month boundary,
  same-name merge, Live Photo pairing.
- CopyPlanner: dedupe by hash, name clashes, cap without splitting pairs.
- CopyEngine: verify, mismatch retry, no file left behind on cancel (temp dir
  fixture).
- ScreenshotDetector: tagged PNG, untagged screen-size PNG, screen-size JPEG
  (not a screenshot), camera photo (not a screenshot).
- Folder name sanitizing for NTFS/exFAT.
- Source is never written: tests run against a read-only fixture folder.

## Left to the builder

- Internal class names beyond those above, the exact MVVM structure, UI styling.
- How the GeoNames binary is built (MSBuild step or a committed generated file).
- Thumbnail caching and virtualization of the event list for large libraries.
- Logging (local file under `%APPDATA%\Shoebox\logs`).
- Packaging: `dotnet publish` single-file, self-contained, win-x64.
