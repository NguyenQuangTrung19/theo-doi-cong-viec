using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DangUy;

internal interface IRegisterEntry
{
    string Id { get; }
    string SourceKey { get; }
}

internal interface IWorkStore
{
    IReadOnlyList<WorkItem> Load();
    IReadOnlyList<Petition> LoadPetitions();
    IReadOnlyList<Submission> LoadSubmissions();
    IReadOnlyList<string> History(string itemId);
    int Import(IEnumerable<WorkItem> items);
    int ImportPetitions(IEnumerable<Petition> items);
    int ImportSubmissions(IEnumerable<Submission> items);
    void Save(WorkItem item, WorkItem? previous);
    void SavePetition(Petition item, Petition? previous);
    void SaveSubmission(Submission item, Submission? previous);
    int DeleteWork(IReadOnlyList<WorkItem> items);
    int DeletePetitions(IReadOnlyList<Petition> items);
    int DeleteSubmissions(IReadOnlyList<Submission> items);
    bool HasDeletedWork();
    bool HasDeletedPetitions();
    bool HasDeletedSubmissions();
    int UndoWorkDeletion();
    int UndoPetitionDeletion();
    int UndoSubmissionDeletion();
    string? GetSetting(string key);
    void SetSetting(string key, string value);
}

internal interface ISharedWorkStore : IWorkStore, IDisposable
{
    string? ConnectionError { get; }
    bool HasSnapshot { get; }
    ShareSnapshot Snapshot { get; }
    ShareRole? Role { get; }
    bool SupportsAccounts { get; }
    Task RefreshAsync();
    Task<BackupData> ExportBackupAsync();
    Task RestoreBackupAsync(BackupData backup, string expectedRevision);
    Task<ShareMember[]> ListMembersAsync();
    Task AddMemberAsync(NewShareMember member);
    Task PromoteMemberAsync(Guid memberId);
}
