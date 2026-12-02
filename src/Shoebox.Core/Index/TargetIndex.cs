using System.Globalization;
using Microsoft.Data.Sqlite;
using Shoebox.Core.Grouping;
using Shoebox.Core.Model;
using Shoebox.Core.Session;

namespace Shoebox.Core.Index;

public sealed class TargetIndex : IDisposable, ICopyIndex
{
    private const string IndexFolder = ".shoebox";
    private const string DatabaseName = "index.db";
    private const string FileColumns = "hash, size, rel_path, source_path, source_size, source_write_utc, event_id";

    private readonly SqliteConnection _connection;
    private readonly object _gate = new();

    private TargetIndex(SqliteConnection connection) => _connection = connection;

    public static TargetIndex Open(string targetRoot)
    {
        Directory.CreateDirectory(Path.Combine(targetRoot, IndexFolder));
        return Connect(DatabasePath(targetRoot), SqliteOpenMode.ReadWriteCreate);
    }

    public static TargetIndex OpenExisting(string targetRoot)
    {
        var path = DatabasePath(targetRoot);
        if (!File.Exists(path))
            throw new InvalidOperationException("This folder has no Shoebox backup to verify.");
        return Connect(path, SqliteOpenMode.ReadWrite);
    }

    private static string DatabasePath(string targetRoot) => Path.Combine(targetRoot, IndexFolder, DatabaseName);

    private static TargetIndex Connect(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false,
        }.ToString());
        connection.Open();
        var index = new TargetIndex(connection);
        index.CreateSchema();
        return index;
    }

    public bool TryGetBySource(string sourcePath, long size, DateTime writeUtc, out IndexedFile file)
    {
        lock (_gate)
        {
            using var cmd = Command(
                $"SELECT {FileColumns} FROM files WHERE source_path = $p COLLATE NOCASE AND source_size = $s AND source_write_utc = $w");
            cmd.Parameters.AddWithValue("$p", sourcePath);
            cmd.Parameters.AddWithValue("$s", size);
            cmd.Parameters.AddWithValue("$w", writeUtc.ToUniversalTime().Ticks);
            using var reader = cmd.ExecuteReader();
            file = reader.Read() ? ReadFile(reader) : null!;
            return file is not null;
        }
    }

    public bool HasSize(long size)
    {
        lock (_gate)
        {
            using var cmd = Command("SELECT 1 FROM files WHERE size = $s LIMIT 1");
            cmd.Parameters.AddWithValue("$s", size);
            return cmd.ExecuteScalar() is not null;
        }
    }

    public IndexedFile? FindByHash(string hash)
    {
        lock (_gate)
        {
            using var cmd = Command($"SELECT {FileColumns} FROM files WHERE hash = $h");
            cmd.Parameters.AddWithValue("$h", hash);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadFile(reader) : null;
        }
    }

    public bool TryAddFile(IndexedFile f)
    {
        lock (_gate)
        {
            using var cmd = Command($"INSERT OR IGNORE INTO files ({FileColumns}, copied_at) VALUES ($h, $z, $r, $sp, $ss, $w, $e, $c)");
            cmd.Parameters.AddWithValue("$h", f.Hash);
            cmd.Parameters.AddWithValue("$z", f.Size);
            cmd.Parameters.AddWithValue("$r", f.RelativePath);
            cmd.Parameters.AddWithValue("$sp", f.SourcePath);
            cmd.Parameters.AddWithValue("$ss", f.SourceSize);
            cmd.Parameters.AddWithValue("$w", f.SourceWriteUtc.ToUniversalTime().Ticks);
            cmd.Parameters.AddWithValue("$e", f.EventId?.ToString() ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("$c", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
            return cmd.ExecuteNonQuery() == 1;
        }
    }

    public IReadOnlyList<ExistingEvent> Events()
    {
        lock (_gate)
        {
            using var cmd = Command("SELECT id, folder, start, end, lat, lon FROM events");
            using var reader = cmd.ExecuteReader();
            var events = new List<ExistingEvent>();
            while (reader.Read())
            {
                GeoPoint? centroid = reader.IsDBNull(4) || reader.IsDBNull(5)
                    ? null
                    : new GeoPoint(reader.GetDouble(4), reader.GetDouble(5));
                events.Add(new ExistingEvent(
                    Guid.Parse(reader.GetString(0)),
                    reader.GetString(1),
                    ParseTime(reader.GetString(2)),
                    ParseTime(reader.GetString(3)),
                    centroid));
            }
            return events;
        }
    }

    public void UpsertEvents(IEnumerable<PhotoEvent> events)
    {
        lock (_gate)
        {
            using var tx = _connection.BeginTransaction();
            foreach (var e in events)
            {
                using var cmd = Command(
                    "INSERT INTO events (id, folder, start, end, lat, lon) VALUES ($i, $f, $s, $e, $la, $lo) " +
                    "ON CONFLICT(id) DO UPDATE SET folder = $f, start = $s, end = $e, lat = $la, lon = $lo", tx);
                cmd.Parameters.AddWithValue("$i", e.Id.ToString());
                cmd.Parameters.AddWithValue("$f", e.Folder);
                cmd.Parameters.AddWithValue("$s", FormatTime(e.Start));
                cmd.Parameters.AddWithValue("$e", FormatTime(e.End));
                cmd.Parameters.AddWithValue("$la", e.Centroid?.Lat ?? (object)DBNull.Value);
                cmd.Parameters.AddWithValue("$lo", e.Centroid?.Lon ?? (object)DBNull.Value);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public DriveLocks Locks()
    {
        lock (_gate)
        {
            var eventIds = new HashSet<Guid>();
            using (var cmd = Command("SELECT DISTINCT event_id FROM files WHERE event_id IS NOT NULL"))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                    eventIds.Add(Guid.Parse(reader.GetString(0)));
            }

            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = Command("SELECT rel_path FROM files"))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var path = reader.GetString(0);
                    var slash = path.LastIndexOf('/');
                    if (slash > 0) directories.Add(path[..slash]);
                }
            }

            return new DriveLocks(eventIds, directories);
        }
    }

    public IReadOnlyDictionary<string, string> AssignedFolders()
    {
        lock (_gate)
        {
            using var cmd = Command("SELECT source_path, folder FROM assignments");
            using var reader = cmd.ExecuteReader();
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            while (reader.Read())
                map[reader.GetString(0)] = reader.GetString(1);
            return map;
        }
    }

    public void SaveAssignments(IEnumerable<(string SourcePath, string Folder)> assignments)
    {
        lock (_gate)
        {
            using var tx = _connection.BeginTransaction();
            foreach (var (sourcePath, folder) in assignments)
            {
                using var cmd = Command(
                    "INSERT INTO assignments (source_path, folder) VALUES ($p, $f) " +
                    "ON CONFLICT(source_path) DO UPDATE SET folder = $f", tx);
                cmd.Parameters.AddWithValue("$p", sourcePath);
                cmd.Parameters.AddWithValue("$f", folder);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public IReadOnlyList<IndexedFile> Files()
    {
        lock (_gate)
        {
            using var cmd = Command($"SELECT {FileColumns} FROM files ORDER BY rel_path");
            using var reader = cmd.ExecuteReader();
            var files = new List<IndexedFile>();
            while (reader.Read())
                files.Add(ReadFile(reader));
            return files;
        }
    }

    public IReadOnlyList<IndexedFile> Reconcile(string targetRoot)
    {
        lock (_gate)
        {
            var stale = new List<IndexedFile>();
            using (var cmd = Command($"SELECT {FileColumns} FROM files"))
            using (var reader = cmd.ExecuteReader())
            {
                while (reader.Read())
                {
                    var file = ReadFile(reader);
                    var path = Path.Combine(targetRoot, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                    var info = new FileInfo(path);
                    if (!info.Exists || info.Length != file.Size)
                        stale.Add(file);
                }
            }

            using var tx = _connection.BeginTransaction();
            foreach (var file in stale)
                MoveToDropped(file, tx);
            tx.Commit();
            return stale;
        }
    }

    public void Drop(IndexedFile file)
    {
        lock (_gate)
        {
            using var tx = _connection.BeginTransaction();
            MoveToDropped(file, tx);
            tx.Commit();
        }
    }

    public IReadOnlyList<IndexedFile> Dropped()
    {
        lock (_gate)
        {
            using var cmd = Command($"SELECT {FileColumns} FROM dropped ORDER BY rel_path");
            using var reader = cmd.ExecuteReader();
            var files = new List<IndexedFile>();
            while (reader.Read())
                files.Add(ReadFile(reader));
            return files;
        }
    }

    public void ClearDropped(IEnumerable<string> relativePaths)
    {
        lock (_gate)
        {
            using var tx = _connection.BeginTransaction();
            foreach (var path in relativePaths)
            {
                using var cmd = Command("DELETE FROM dropped WHERE rel_path = $r", tx);
                cmd.Parameters.AddWithValue("$r", path);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public void Remove(string relativePath)
    {
        lock (_gate)
        {
            using var cmd = Command("DELETE FROM files WHERE rel_path = $r");
            cmd.Parameters.AddWithValue("$r", relativePath);
            cmd.ExecuteNonQuery();
        }
    }

    public void Dispose() => _connection.Dispose();

    private void MoveToDropped(IndexedFile file, SqliteTransaction tx)
    {
        using var delete = Command("DELETE FROM files WHERE rel_path = $r", tx);
        delete.Parameters.AddWithValue("$r", file.RelativePath);
        delete.ExecuteNonQuery();

        using var insert = Command(
            $"INSERT OR REPLACE INTO dropped ({FileColumns}, dropped_at) VALUES ($h, $z, $r, $sp, $ss, $w, $e, $d)", tx);
        insert.Parameters.AddWithValue("$h", file.Hash);
        insert.Parameters.AddWithValue("$z", file.Size);
        insert.Parameters.AddWithValue("$r", file.RelativePath);
        insert.Parameters.AddWithValue("$sp", file.SourcePath);
        insert.Parameters.AddWithValue("$ss", file.SourceSize);
        insert.Parameters.AddWithValue("$w", file.SourceWriteUtc.ToUniversalTime().Ticks);
        insert.Parameters.AddWithValue("$e", file.EventId?.ToString() ?? (object)DBNull.Value);
        insert.Parameters.AddWithValue("$d", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        insert.ExecuteNonQuery();
    }

    private void CreateSchema()
    {
        using var cmd = Command("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS files (
                hash TEXT UNIQUE, size INTEGER, rel_path TEXT PRIMARY KEY, source_path TEXT COLLATE NOCASE,
                source_size INTEGER, source_write_utc INTEGER, copied_at TEXT, event_id TEXT);
            DROP INDEX IF EXISTS files_source;
            CREATE INDEX IF NOT EXISTS files_source_nocase
                ON files (source_path COLLATE NOCASE, source_size, source_write_utc);
            CREATE INDEX IF NOT EXISTS files_size ON files (size);
            CREATE TABLE IF NOT EXISTS events (
                id TEXT PRIMARY KEY, folder TEXT, start TEXT, end TEXT, lat REAL, lon REAL);
            CREATE TABLE IF NOT EXISTS assignments (source_path TEXT COLLATE NOCASE PRIMARY KEY, folder TEXT);
            CREATE TABLE IF NOT EXISTS dropped (
                hash TEXT, size INTEGER, rel_path TEXT PRIMARY KEY, source_path TEXT,
                source_size INTEGER, source_write_utc INTEGER, event_id TEXT, dropped_at TEXT);
            """);
        cmd.ExecuteNonQuery();
    }

    private SqliteCommand Command(string sql, SqliteTransaction? tx = null)
    {
        var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        return cmd;
    }

    private static IndexedFile ReadFile(SqliteDataReader r) => new(
        r.GetString(0),
        r.GetInt64(1),
        r.GetString(2),
        r.GetString(3),
        r.GetInt64(4),
        new DateTime(r.GetInt64(5), DateTimeKind.Utc),
        r.IsDBNull(6) ? null : Guid.Parse(r.GetString(6)));

    private static string FormatTime(DateTime t) => t.ToString("O", CultureInfo.InvariantCulture);

    private static DateTime ParseTime(string s) =>
        DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
