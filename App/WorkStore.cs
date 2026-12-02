using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DangUy;

internal sealed class WorkStore(string path)
{
    internal static readonly JsonSerializerOptions ModelJson = new() { IgnoreReadOnlyProperties = true };
    private const string AppVersion = "dang-uy-work-v1";

    public void Initialize()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS work_items (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS petitions (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS changes (sequence INTEGER PRIMARY KEY, item_id TEXT NOT NULL, moment TEXT NOT NULL, action TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS work_items_deleted (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS petitions_deleted (id TEXT PRIMARY KEY, source_key TEXT UNIQUE, payload TEXT NOT NULL);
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
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM work_items";
        using var reader = command.ExecuteReader();
        var rows = new List<WorkItem>();
        while (reader.Read()) rows.Add(JsonSerializer.Deserialize<WorkItem>(reader.GetString(0), ModelJson)!);
        return rows;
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
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT payload FROM petitions";
        using var reader = command.ExecuteReader();
        var rows = new List<Petition>();
        while (reader.Read()) rows.Add(JsonSerializer.Deserialize<Petition>(reader.GetString(0), ModelJson)!);
        return rows;
    }

    public int ImportPetitions(IEnumerable<Petition> petitions)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO petitions (id, source_key, payload) VALUES ($id, $key, $payload) ON CONFLICT(source_key) DO NOTHING";
        var count = 0;
        foreach (var petition in petitions)
        {
            command.Parameters.Clear();
            AddPetitionParameters(command, petition);
            count += command.ExecuteNonQuery();
        }
        transaction.Commit();
        return count;
    }

    public void SavePetition(Petition petition)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO petitions (id, source_key, payload) VALUES ($id, $key, $payload)
            ON CONFLICT(id) DO UPDATE SET payload=excluded.payload;
            """;
        AddPetitionParameters(command, petition);
        command.ExecuteNonQuery();
    }

    public int DeletePetitions(IEnumerable<string> ids) => DeleteRecords(ids, "petitions");

    public bool HasDeletedPetitions() => HasDeletedRecords("petitions");

    public int UndoPetitionDeletion() => UndoDeletion("petitions");

    private static void AddPetitionParameters(SqliteCommand command, Petition petition)
    {
        command.Parameters.AddWithValue("$id", petition.Id);
        command.Parameters.AddWithValue("$key", petition.SourceKey.Length == 0 ? DBNull.Value : petition.SourceKey);
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(petition, ModelJson));
    }

    public void Save(WorkItem item, WorkItem? previous)
    {
        if (item == previous) return;
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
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
            : item.State != previous.State ? $"Đổi trạng thái thành {item.DeadlineLabel(WorkItem.Today).ToLowerInvariant()}"
            : item.Origin != previous.Origin ? $"Đổi nguồn nhiệm vụ thành {item.OriginLabel}" : "Cập nhật thông tin nhiệm vụ";
        AddHistory(connection, transaction, item.Id, action);
        transaction.Commit();
    }

    public int DeleteWork(IEnumerable<string> ids) => DeleteRecords(ids, "work_items", """
        DELETE FROM changes_deleted;
        INSERT INTO changes_deleted (sequence, item_id, moment, action)
        SELECT sequence, item_id, moment, action FROM changes WHERE item_id IN (SELECT id FROM work_items_deleted);
        DELETE FROM changes WHERE item_id IN (SELECT id FROM work_items_deleted);
        """);

    public bool HasDeletedWork() => HasDeletedRecords("work_items");

    public int UndoWorkDeletion() => UndoDeletion("work_items", """
        INSERT INTO changes (item_id, moment, action)
        SELECT item_id, moment, action FROM changes_deleted ORDER BY sequence;
        DELETE FROM changes_deleted;
        """);

    private int DeleteRecords(IEnumerable<string> ids, string table, string saveHistory = "")
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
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
        transaction.Commit();
        return (int)deleted;
    }

    private bool HasDeletedRecords(string table)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT EXISTS(SELECT 1 FROM {table}_deleted)";
        return (long)command.ExecuteScalar()! != 0;
    }

    private int UndoDeletion(string table, string restoreHistory = "")
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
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
        using var source = Open(backup, SqliteOpenMode.ReadOnly);
        using var check = source.CreateCommand();
        check.CommandText = "PRAGMA quick_check";
        if (!string.Equals(check.ExecuteScalar() as string, "ok", StringComparison.Ordinal) || ReadSetting(source, "schema") != AppVersion)
            throw new InvalidDataException("Tệp đã chọn không phải bản sao lưu hợp lệ của ứng dụng.");
        _ = ReadSetting(source, "seeded") ?? throw new InvalidDataException("Bản sao lưu thiếu thông tin khởi tạo.");
        using (var destination = Open(path)) source.BackupDatabase(destination);
        Initialize();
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

    private static void AddHistory(SqliteConnection connection, SqliteTransaction transaction, string id, string action)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO changes (item_id, moment, action) VALUES ($id, $moment, $action)";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$moment", DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture));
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
