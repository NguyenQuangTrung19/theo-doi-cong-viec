using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace DangUy;

internal enum ShareRole { Specialist, Admin }
internal sealed class SharePermissionException() : InvalidOperationException(SharedAccess.Denied) { }

internal sealed record ShareMember(Guid Id, string Name, ShareRole Role, string Username)
{
    public string RoleLabel => Role == ShareRole.Admin ? "Admin" : "Chuyên viên";
}

internal sealed record NewShareMember(Guid Id, string Name, string KeyHash, string Username, string? EncryptedDataKey)
{
    internal bool IsValid => Id != Guid.Empty && Name.Trim().Length is > 0 and <= 100 &&
        SharedAccounts.ValidUsername(Username) && KeyHash.Length == 64 && KeyHash == KeyHash.ToUpperInvariant() &&
        Array.TrueForAll(KeyHash.ToCharArray(), char.IsAsciiHexDigit);
}

internal static class SharedAccess
{
    internal const string Denied = "Thao tác này yêu cầu quyền Admin.";
    internal const string UpdateRequired = "Hãy cập nhật máy chủ dùng chung để sử dụng phân quyền.";
    internal const string Conflict = "Mục này đã được thay đổi trên thiết bị khác. Hãy tải lại danh sách và mở mục để kiểm tra.";
    internal static string NewKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    internal static string HashKey(string key) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key.ToUpperInvariant())));
}

internal sealed record WorkProgress(string Id, DateOnly? Completed, string DueNote, string Result, string Description)
{
    internal static WorkProgress From(WorkItem item) => new(item.Id, item.Completed, item.DueNote, item.Result, item.Description);

    internal WorkItem Apply(WorkItem item) => item with
    {
        Completed = Completed,
        DueNote = DueNote,
        Result = Result,
        Description = Description
    };

    internal bool HasValidCompletion(WorkItem previous) => Completed == previous.Completed || WorkItem.IsCompletionDateValid(Completed, previous.Issued);

    internal static WorkProgress Restrict(WorkItem item, WorkItem? previous)
    {
        var progress = From(item);
        if (previous is null || progress.Apply(previous) != item) throw new SharePermissionException();
        if (!progress.HasValidCompletion(previous)) throw new InvalidOperationException("Ngày hoàn thành phải từ ngày ban hành trở đi.");
        return progress;
    }
}

internal sealed class SharedMembers
{
    private readonly string connectionString;

    internal SharedMembers(string file)
    {
        connectionString = new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS share_members (
                id TEXT PRIMARY KEY, name TEXT NOT NULL, key_hash TEXT NOT NULL UNIQUE,
                role INTEGER NOT NULL CHECK (role IN (0, 1))
            );
            CREATE TABLE IF NOT EXISTS share_accounts (
                member_id TEXT PRIMARY KEY REFERENCES share_members(id), username TEXT NOT NULL UNIQUE
            );
            """;
        command.ExecuteNonQuery();
    }

    internal ShareRole? FindRole(string keyHash)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT role FROM share_members JOIN share_accounts ON member_id = id WHERE key_hash = $key";
        command.Parameters.AddWithValue("$key", keyHash);
        return command.ExecuteScalar() is long role ? (ShareRole)role : null;
    }

    internal ShareMember[] List()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, role, username FROM share_members JOIN share_accounts ON member_id = id ORDER BY name COLLATE NOCASE, id";
        using var reader = command.ExecuteReader();
        var members = new List<ShareMember>();
        while (reader.Read()) members.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), (ShareRole)reader.GetInt32(2), reader.GetString(3)));
        return members.ToArray();
    }

    internal void Add(NewShareMember member)
    {
        if (!member.IsValid || !SharedAccounts.ValidEnvelope(member.EncryptedDataKey, cloud: false))
            throw new InvalidOperationException("Thông tin người dùng không hợp lệ.");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO share_members (id, name, key_hash, role) VALUES ($id, $name, $key, 0);
            INSERT INTO share_accounts (member_id, username) VALUES ($id, $username);
            """;
        command.Parameters.AddWithValue("$id", member.Id.ToString("D"));
        command.Parameters.AddWithValue("$name", member.Name.Trim());
        command.Parameters.AddWithValue("$key", member.KeyHash);
        command.Parameters.AddWithValue("$username", member.Username);
        try { command.ExecuteNonQuery(); transaction.Commit(); }
        catch (SqliteException error) when (error.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException(SharedAccounts.DuplicateUsername, error);
        }
    }

    internal void Promote(Guid memberId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE share_members SET role = 1 WHERE id = $id AND EXISTS (SELECT 1 FROM share_accounts WHERE member_id = $id)";
        command.Parameters.AddWithValue("$id", memberId.ToString("D"));
        if (command.ExecuteNonQuery() == 0) throw new InvalidOperationException("Không tìm thấy chuyên viên.");
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }
}
