using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;

namespace DangUy;

internal sealed record HistoryEntry(long Sequence, string ItemId, string Moment, string Action);
internal sealed record BackupData(WorkItem[] Work, Petition[] Petitions, Submission[] Submissions,
    WorkItem[] DeletedWork, Petition[] DeletedPetitions, Submission[] DeletedSubmissions,
    HistoryEntry[] History, HistoryEntry[] DeletedHistory, Dictionary<string, string> Settings)
{
    internal const string Conflict = "Dữ liệu đã thay đổi trong lúc chuẩn bị khôi phục. Hãy kiểm tra lại rồi nhập lại bản sao.";
    internal string Revision
    {
        get
        {
            var ordered = this with { Settings = Settings.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary() };
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(ordered, WorkStore.ModelJson)));
        }
    }
    internal string Counts => $"{Work.Length} nhiệm vụ, {Petitions.Length} hồ sơ đơn thư, {Submissions.Length} nội dung trình";

    internal void Validate()
    {
        if (Work.Concat(DeletedWork).Any(item => item is null || !Enum.IsDefined(item.Scope) ||
                !Enum.IsDefined(item.Origin) || !Enum.IsDefined(item.State)) ||
            Petitions.Concat(DeletedPetitions).Any(item => item is null || item.Steps.Any(step => step is null)) ||
            Submissions.Concat(DeletedSubmissions).Any(item => item is null) ||
            History.Concat(DeletedHistory).Any(entry => entry is null) ||
            Settings.Any(entry => entry.Value is null))
            throw new InvalidDataException("Bản sao lưu có dữ liệu không hợp lệ.");
        foreach (var key in SelectionCatalog.SharedKeys)
            if (Settings.TryGetValue(key, out var value)) SelectionCatalog.Validate(value);
    }

    internal void SaveFile(string destination)
    {
        var full = Path.GetFullPath(destination);
        var temp = Path.Combine(Path.GetDirectoryName(full)!, $".backup-{Guid.NewGuid():N}.tmp");
        try
        {
            var store = new WorkStore(temp);
            store.Initialize();
            store.ReplaceData(this);
            if (store.ReadBackup().Revision != Revision)
                throw new InvalidDataException("Không xác minh được nội dung tệp sao lưu.");
            File.Move(temp, full, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
            File.Delete(temp + "-wal");
            File.Delete(temp + "-shm");
        }
    }
}

internal sealed partial class WorkStore
{
    private static readonly string[] DeviceSettings = ["dark-mode", "notifications", "reminder-acknowledged-date"];

    internal void CheckBackupDestination(string destination)
    {
        CheckOtherFile(destination);
        var name = Path.GetFileName(destination);
        if (!Path.GetExtension(name).Equals(".db", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("thanh-vien-", StringComparison.OrdinalIgnoreCase) ||
            File.Exists(destination + "-wal") || File.Exists(destination + "-shm") || File.Exists(destination + "-journal"))
            throw new IOException("Hãy chọn tên tệp .db khác, không dùng tệp dữ liệu đang mở hoặc tệp tài khoản.");
    }

    internal BackupData WithDeviceSettings(BackupData data)
    {
        var settings = new Dictionary<string, string>(data.Settings);
        foreach (var key in DeviceSettings)
        {
            if (GetSetting(key) is { } value) settings[key] = value;
            else settings.Remove(key);
        }
        return data with { Settings = settings };
    }

    internal void ApplyDeviceSettings(BackupData data)
    {
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        foreach (var key in DeviceSettings)
        {
            if (data.Settings.TryGetValue(key, out var value)) WriteSetting(connection, key, value, transaction);
            else
            {
                using var clear = connection.CreateCommand();
                clear.Transaction = transaction;
                clear.CommandText = "DELETE FROM settings WHERE key=$key";
                clear.Parameters.AddWithValue("$key", key);
                clear.ExecuteNonQuery();
            }
        }
        transaction.Commit();
    }

    internal BackupData ReadBackup()
    {
        using var connection = Open(path, SqliteOpenMode.ReadOnly);
        using var transaction = connection.BeginTransaction(deferred: true);
        return ReadBackup(connection, transaction);
    }

    // Read known columns only. Never install an imported database's SQL schema,
    // triggers, views or auxiliary tables into the live application database.
    private static BackupData ReadBackup(SqliteConnection connection, SqliteTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA quick_check";
        if (command.ExecuteScalar() as string != "ok") throw new InvalidDataException("Tệp sao lưu bị hỏng.");
        command.CommandText = "SELECT name FROM sqlite_schema WHERE type='table'";
        var tables = new HashSet<string>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) tables.Add(reader.GetString(0));
        if (!tables.IsSupersetOf(["settings", "work_items", "changes"]) ||
            ReadSetting(connection, "schema", transaction) != AppVersion || ReadSetting(connection, "seeded", transaction) is null)
            throw new InvalidDataException("Tệp không phải bản sao lưu của Theo dõi công việc.");

        T[] Rows<T>(string table, Func<T, string> id, Func<T, string> key) where T : class
        {
            if (!tables.Contains(table)) return []; // Earlier versions predate the additional registers.
            command.CommandText = $"SELECT id, source_key, payload FROM {table} ORDER BY rowid";
            using var reader = command.ExecuteReader();
            var result = new List<T>();
            while (reader.Read())
            {
                var item = JsonSerializer.Deserialize<T>(reader.GetString(2), SharedProtocol.Json);
                if (item is null || string.IsNullOrWhiteSpace(id(item)) || id(item) != reader.GetString(0) ||
                    key(item) != (reader.IsDBNull(1) ? "" : reader.GetString(1)))
                    throw new InvalidDataException("Dòng dữ liệu trong bản sao lưu không hợp lệ.");
                result.Add(item);
            }
            return result.ToArray();
        }

        HistoryEntry[] Changes(string table)
        {
            if (!tables.Contains(table)) return [];
            command.CommandText = $"SELECT sequence, item_id, moment, action FROM {table} ORDER BY sequence";
            using var reader = command.ExecuteReader();
            var result = new List<HistoryEntry>();
            while (reader.Read()) result.Add(new(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
            return result.ToArray();
        }

        command.CommandText = "SELECT key, value FROM settings ORDER BY key";
        var settings = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var reader = command.ExecuteReader())
            while (reader.Read()) settings.Add(reader.GetString(0), reader.GetString(1));
        var data = new BackupData(Rows<WorkItem>("work_items", x => x.Id, x => x.SourceKey),
            Rows<Petition>("petitions", x => x.Id, x => x.SourceKey), Rows<Submission>("submissions", x => x.Id, x => x.SourceKey),
            Rows<WorkItem>("work_items_deleted", x => x.Id, x => x.SourceKey),
            Rows<Petition>("petitions_deleted", x => x.Id, x => x.SourceKey), Rows<Submission>("submissions_deleted", x => x.Id, x => x.SourceKey),
            Changes("changes"), Changes("changes_deleted"), settings);
        data.Validate();
        return data;
    }

    internal void ReplaceData(BackupData data, string? expectedRevision = null, bool restore = false)
    {
        data.Validate();
        using var connection = Open(path);
        using var transaction = connection.BeginTransaction();
        if (expectedRevision is not null && ReadBackup(connection, transaction).Revision != expectedRevision)
            throw new InvalidOperationException(BackupData.Conflict);

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            DELETE FROM changes; DELETE FROM changes_deleted; DELETE FROM settings;
            DELETE FROM work_items; DELETE FROM work_items_deleted; DELETE FROM petitions; DELETE FROM petitions_deleted;
            DELETE FROM submissions; DELETE FROM submissions_deleted;
            """;
        command.ExecuteNonQuery();

        void Store<T>(string table, T[] items) where T : IRegisterEntry
        {
            command.CommandText = $"INSERT INTO {table} (id,source_key,payload) VALUES ($id,$key,$payload)";
            foreach (var item in items)
            {
                command.Parameters.Clear();
                AddEntryParameters(command, item);
                command.ExecuteNonQuery();
            }
        }

        void SaveHistory(string table, HistoryEntry[] entries)
        {
            command.CommandText = $"INSERT INTO {table} (sequence,item_id,moment,action) VALUES ($seq,$id,$moment,$action)";
            foreach (var entry in entries)
            {
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$seq", entry.Sequence);
                command.Parameters.AddWithValue("$id", entry.ItemId);
                command.Parameters.AddWithValue("$moment", entry.Moment);
                command.Parameters.AddWithValue("$action", entry.Action);
                command.ExecuteNonQuery();
            }
        }

        Store("work_items", data.Work);
        Store("petitions", data.Petitions);
        Store("submissions", data.Submissions);
        Store("work_items_deleted", data.DeletedWork);
        Store("petitions_deleted", data.DeletedPetitions);
        Store("submissions_deleted", data.DeletedSubmissions);
        SaveHistory("changes", data.History);
        SaveHistory("changes_deleted", data.DeletedHistory);
        foreach (var pair in data.Settings) WriteSetting(connection, pair.Key, pair.Value, transaction);
        WriteSetting(connection, "schema", AppVersion, transaction);
        WriteSetting(connection, "seeded", "true", transaction);
        if (restore)
            foreach (var table in new[] { "work_items", "petitions", "submissions" })
                WriteSetting(connection, $"deletion:{table}", device, transaction);
        transaction.Commit();
    }
}
