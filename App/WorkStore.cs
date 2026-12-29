using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DangUy;

internal sealed partial class WorkStore(string path, string device = "local") : IWorkStore
{
    internal static readonly JsonSerializerOptions ModelJson = new() { IgnoreReadOnlyProperties = true };
    private const string AppVersion = "dang-uy-work-v1";
    private const string ConflictMessage = "Mục này đã được thay đổi trên thiết bị khác. Dữ liệu hiện tại đã được giữ lại. Hãy tải lại danh sách và mở mục để kiểm tra.";

    internal WorkStore ForDevice(Guid id) => new(path, id.ToString("N"));

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS work_items (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS petitions (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS submissions (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS changes (sequence INTEGER PRIMARY KEY, item_id TEXT NOT NULL, moment TEXT NOT NULL, action TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS work_items_deleted (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS petitions_deleted (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS submissions_deleted (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS changes_deleted (sequence INTEGER PRIMARY KEY, item_id TEXT NOT NULL, moment TEXT NOT NULL, action TEXT NOT NULL);
            INSERT OR IGNORE INTO settings VALUES ('schema', $version);
            INSERT OR IGNORE INTO settings VALUES ('seeded', 'true');
            """;
        command.Parameters.AddWithValue("$version", AppVersion);
        command.ExecuteNonQuery();
    }

    public IReadOnlyList<WorkItem> Load()
    {
        using var connection = Open(path);
        return ReadRows<WorkItem>(connection, null, "work_items");
    }

    public int Import(IEnumerable<WorkItem> items)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        var count = ImportRows(connection, transaction, items);
        transaction.Commit();
        return count;
    }

    public IReadOnlyList<Petition> LoadPetitions()
    {
        using var connection = Open(path);
        return ReadRows<Petition>(connection, null, "petitions");
    }

    public IReadOnlyList<Submission> LoadSubmissions()
    {
        using var connection = Open(path);
        return ReadRows<Submission>(connection, null, "submissions");
    }

    internal ShareSnapshot ReadSharedSnapshot()
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction(deferred: true);
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in SelectionCatalog.SharedKeys)
            if (ReadSetting(connection, name, transaction) is { } value) options.Add(name, value);
        return new(ReadRows<WorkItem>(connection, transaction, "work_items"), ReadRows<Petition>(connection, transaction, "petitions"),
            HasDeletedRecords(connection, transaction, "work_items"), HasDeletedRecords(connection, transaction, "petitions"), options)
        {
            Submissions = ReadRows<Submission>(connection, transaction, "submissions"),
            UndoSubmissions = HasDeletedRecords(connection, transaction, "submissions")
        };
    }

    private static T[] ReadRows<T>(SqliteConnection connection, SqliteTransaction? transaction, string table)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT payload FROM {table} ORDER BY rowid";
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(JsonSerializer.Deserialize<T>(reader.GetString(0), ModelJson)!);
        return rows.ToArray();
    }

    public int ImportPetitions(IEnumerable<Petition> items) => ImportEntries("petitions", items);
    public int ImportSubmissions(IEnumerable<Submission> items)
    {
        // Also skip rows exported from manual entries or from previously edited imports.
        var existing = LoadSubmissions().Select(SubmissionWorkbook.Signature).ToHashSet(StringComparer.Ordinal);
        return ImportEntries("submissions", items.Where(item => !existing.Contains(item.SourceKey)));
    }

    private int ImportEntries<T>(string table, IEnumerable<T> items) where T : IRegisterEntry
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"INSERT INTO {table} (id, source_key, payload) VALUES ($id, $key, $payload) ON CONFLICT(source_key) DO NOTHING";
        var count = 0;
        foreach (var item in items)
        {
            command.Parameters.Clear();
            AddEntryParameters(command, item);
            count += command.ExecuteNonQuery();
        }
        transaction.Commit();
        return count;
    }

    public void SavePetition(Petition item) => WriteEntry("petitions", item, null, checkPrevious: false);
    public void SavePetition(Petition item, Petition? previous) => WriteEntry("petitions", item, previous);
    public void SaveSubmission(Submission item, Submission? previous) => WriteEntry("submissions", item, previous);

    private void WriteEntry<T>(string table, T item, T? previous, bool checkPrevious = true) where T : class, IRegisterEntry
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        if (checkPrevious && !CanSave(connection, transaction, table, item.Id, item, previous)) return;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"""
            INSERT INTO {table} (id, source_key, payload) VALUES ($id, $key, $payload)
            ON CONFLICT(id) DO UPDATE SET payload=excluded.payload;
            """;
        AddEntryParameters(command, item);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public int DeletePetitions(IEnumerable<string> ids) => DeleteRecords(ids, "petitions");
    public int DeletePetitions(IReadOnlyList<Petition> rows) => DeleteRecords(rows.Select(row => row.Id), "petitions",
        validate: (connection, transaction) => CheckDelete(connection, transaction, "petitions", rows, row => row.Id));
    public int DeleteSubmissions(IReadOnlyList<Submission> rows) => DeleteRecords(rows.Select(row => row.Id), "submissions",
        validate: (connection, transaction) => CheckDelete(connection, transaction, "submissions", rows, row => row.Id));

    public bool HasDeletedPetitions() => HasDeletedRecords("petitions");
    public bool HasDeletedSubmissions() => HasDeletedRecords("submissions");

    public int UndoPetitionDeletion() => UndoDeletion("petitions");
    public int UndoSubmissionDeletion() => UndoDeletion("submissions");

    private static void AddEntryParameters<T>(SqliteCommand command, T item) where T : IRegisterEntry
    {
        command.Parameters.AddWithValue("$id", item.Id);
        command.Parameters.AddWithValue("$key", item.SourceKey.Length == 0 ? DBNull.Value : item.SourceKey);
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(item, ModelJson));
    }

    public void Save(WorkItem item, WorkItem? previous)
    {
        if (item == previous) return;
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        if (!CanSave(connection, transaction, "work_items", item.Id, item, previous)) return;
        WriteWork(connection, transaction, item, previous);
        transaction.Commit();
    }

    internal void ReplayProgress(IReadOnlyList<(WorkProgress Progress, DateTimeOffset Moment)> updates)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        foreach (var (progress, moment) in updates)
        {
            if (ReadPayload<WorkItem>(connection, transaction, "work_items", progress.Id) is not { } payload) continue;
            var previous = JsonSerializer.Deserialize<WorkItem>(payload, ModelJson)!;
            var item = progress.Apply(previous);
            if (item != previous && progress.HasValidCompletion(previous)) WriteWork(connection, transaction, item, previous, moment);
        }
        transaction.Commit();
    }

    private static void WriteWork(SqliteConnection connection, SqliteTransaction transaction, WorkItem item, WorkItem? previous,
        DateTimeOffset? moment = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO work_items (id, source_key, payload) VALUES ($id, $key, $payload)
            ON CONFLICT(id) DO UPDATE SET payload=excluded.payload;
            """;
        AddItemParameters(command, item);
        command.ExecuteNonQuery();
        var action = previous is null ? "Tạo nhiệm vụ" : item.Completed != previous.Completed && item.Completed.HasValue
            ? $"Ghi nhận ngày hoàn thành {WorkItem.Format(item.Completed)}"
            : item.Due != previous.Due ? $"Đổi thời hạn thành {item.DueLabel}"
            : item.StateChoice != previous.StateChoice ? $"Đổi trạng thái thành {item.ProgressLabel(WorkItem.Today)}"
            : item.OriginLabel != previous.OriginLabel ? $"Đổi nguồn nhiệm vụ thành {item.OriginLabel}" : "Cập nhật thông tin nhiệm vụ";
        AddHistory(connection, transaction, item.Id, action, moment);
    }

    private static bool CanSave<T>(SqliteConnection connection, SqliteTransaction transaction,
        string table, string id, T current, T? previous) where T : class
    {
        var stored = ReadPayload<T>(connection, transaction, table, id);
        if (stored == JsonSerializer.Serialize(current, ModelJson)) return false;
        var expected = previous is null ? null : JsonSerializer.Serialize(previous, ModelJson);
        if (stored != expected) throw new InvalidOperationException(ConflictMessage);
        return true;
    }

    private const string DeleteWorkHistory = """
        DELETE FROM changes_deleted;
        INSERT INTO changes_deleted (sequence, item_id, moment, action)
        SELECT sequence, item_id, moment, action FROM changes WHERE item_id IN (SELECT id FROM work_items_deleted);
        DELETE FROM changes WHERE item_id IN (SELECT id FROM work_items_deleted);
        """;

    public int DeleteWork(IEnumerable<string> ids) => DeleteRecords(ids, "work_items", DeleteWorkHistory);
    public int DeleteWork(IReadOnlyList<WorkItem> rows) => DeleteRecords(rows.Select(row => row.Id), "work_items", DeleteWorkHistory,
        (connection, transaction) => CheckDelete(connection, transaction, "work_items", rows, row => row.Id));

    public bool HasDeletedWork() => HasDeletedRecords("work_items");

    public int UndoWorkDeletion() => UndoDeletion("work_items", """
        INSERT INTO changes (item_id, moment, action)
        SELECT item_id, moment, action FROM changes_deleted ORDER BY sequence;
        DELETE FROM changes_deleted;
        """);

    private static string? ReadPayload<T>(SqliteConnection connection, SqliteTransaction transaction, string table, string id)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT payload FROM {table} WHERE id=$id";
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() is string payload
            ? JsonSerializer.Serialize(JsonSerializer.Deserialize<T>(payload, ModelJson), ModelJson)
            : null;
    }

    private static void CheckDelete<T>(SqliteConnection connection, SqliteTransaction transaction, string table,
        IReadOnlyList<T> rows, Func<T, string> id)
    {
        foreach (var row in rows)
            if (ReadPayload<T>(connection, transaction, table, id(row)) is { } stored &&
                stored != JsonSerializer.Serialize(row, ModelJson)) throw new InvalidOperationException(ConflictMessage);
    }

    private int DeleteRecords(IEnumerable<string> ids, string table, string saveHistory = "",
        Action<SqliteConnection, SqliteTransaction>? validate = null)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        validate?.Invoke(connection, transaction);
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.Parameters.AddWithValue("$ids", JsonSerializer.Serialize(ids));
        command.CommandText = $"SELECT EXISTS(SELECT 1 FROM {table} WHERE id IN (SELECT value FROM json_each($ids)))";
        if ((long)command.ExecuteScalar()! == 0) return 0;

        command.CommandText = $"""
            DELETE FROM {table}_deleted;
            INSERT INTO {table}_deleted (id, source_key, payload)
            SELECT id, source_key, payload FROM {table} WHERE id IN (SELECT value FROM json_each($ids));
            {saveHistory}
            DELETE FROM {table} WHERE id IN (SELECT id FROM {table}_deleted);
            SELECT changes();
            """;
        var deleted = (long)command.ExecuteScalar()!;
        WriteSetting(connection, $"deletion:{table}", device, transaction);
        transaction.Commit();
        return (int)deleted;
    }

    private bool HasDeletedRecords(string table)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction(deferred: true);
        return HasDeletedRecords(connection, transaction, table);
    }

    private bool HasDeletedRecords(SqliteConnection connection, SqliteTransaction transaction, string table)
    {
        if (!OwnsDeletion(connection, transaction, table)) return false;
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT EXISTS(SELECT 1 FROM {table}_deleted)";
        return (long)command.ExecuteScalar()! != 0;
    }

    private int UndoDeletion(string table, string restoreHistory = "")
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        if (!OwnsDeletion(connection, transaction, table))
            throw new InvalidOperationException("Thiết bị khác đã thực hiện đợt xóa mới hơn. Hãy tải lại danh sách.");
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = $"SELECT COUNT(*) FROM {table}_deleted";
        var count = (int)(long)command.ExecuteScalar()!;
        if (count == 0) return 0;

        command.CommandText = $"""
            INSERT INTO {table} (id, source_key, payload)
            SELECT id, source_key, payload FROM {table}_deleted;
            {restoreHistory}
            DELETE FROM {table}_deleted;
            """;
        try { command.ExecuteNonQuery(); }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("Có mục đã tồn tại trong danh sách. Đợt xóa vẫn được giữ nguyên để hoàn tác.", error);
        }
        transaction.Commit();
        return count;
    }

    private bool OwnsDeletion(SqliteConnection connection, SqliteTransaction transaction, string table) =>
        (ReadSetting(connection, $"deletion:{table}", transaction) ?? "local") == device;

    public IReadOnlyList<string> History(string itemId)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT moment, action FROM changes WHERE item_id=$id ORDER BY sequence DESC";
        command.Parameters.AddWithValue("$id", itemId);
        using var reader = command.ExecuteReader();
        var lines = new List<string>();
        while (reader.Read()) lines.Add($"{reader.GetString(0)}  ·  {reader.GetString(1)}");
        return lines;
    }

    public string? GetSetting(string key)
    {
        using var connection = Open(path);
        return ReadSetting(connection, key);
    }

    public void SetSetting(string key, string value)
    {
        using var connection = Open(path);
        WriteSetting(connection, key, value);
    }

    public void Backup(string destination)
    {
        CheckOtherFile(destination);
        using var source = Open(path);
        using var copy = Open(destination);
        source.BackupDatabase(copy);
    }

    public void Restore(string backup)
    {
        CheckOtherFile(backup);
        var data = new WorkStore(backup).ReadBackup();
        Initialize();
        ReplaceData(data, restore: true);
    }

    internal void ValidateBackup()
    {
        using var source = Open(path, SqliteOpenMode.ReadOnly);
        ValidateBackup(source);
    }

    private static void ValidateBackup(SqliteConnection source)
    {
        using var check = source.CreateCommand();
        check.CommandText = "PRAGMA quick_check";
        if (!string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal) || ReadSetting(source, "schema") != AppVersion)
            throw new InvalidDataException("Tệp đã chọn không phải bản sao lưu hợp lệ của ứng dụng.");
        _ = ReadSetting(source, "seeded") ?? throw new InvalidDataException("Bản sao lưu thiếu thông tin khởi tạo.");
    }

    private void CheckOtherFile(string other)
    {
        if (string.Equals(Path.GetFullPath(other), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Hãy chọn tệp khác với tệp dữ liệu đang sử dụng.");
    }

    private static int ImportRows(SqliteConnection connection, SqliteTransaction transaction, IEnumerable<WorkItem> items)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO work_items (id, source_key, payload) VALUES ($id, $key, $payload) ON CONFLICT(source_key) DO NOTHING";
        var count = 0;
        foreach (var item in items)
        {
            command.Parameters.Clear();
            AddItemParameters(command, item);
            if (command.ExecuteNonQuery() == 0) continue;
            AddHistory(connection, transaction, item.Id, $"Nhập từ Excel ({item.SourceLabel})");
            count++;
        }
        return count;
    }

    private static void AddItemParameters(SqliteCommand command, WorkItem item)
    {
        command.Parameters.AddWithValue("$id", item.Id);
        command.Parameters.AddWithValue("$key", item.SourceKey.Length == 0 ? DBNull.Value : item.SourceKey);
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(item, ModelJson));
    }

    private static void AddHistory(SqliteConnection connection, SqliteTransaction transaction, string id, string action, DateTimeOffset? moment = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO changes (item_id, moment, action) VALUES ($id, $moment, $action)";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$moment", (moment ?? DateTimeOffset.UtcNow).ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$action", action);
        command.ExecuteNonQuery();
    }

    private static string? ReadSetting(SqliteConnection connection, string key, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT value FROM settings WHERE key=$key";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    private static void WriteSetting(SqliteConnection connection, string key, string value, SqliteTransaction? transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO settings VALUES ($key, $value) ON CONFLICT(key) DO UPDATE SET value=excluded.value";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    private static SqliteConnection Open(string file, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, Mode = mode }.ToString());
        connection.Open();
        return connection;
    }
}
