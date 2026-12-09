using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DangUy;

internal interface IWorkStore
{
    IReadOnlyList<WorkItem> Load();
    IReadOnlyList<Petition> LoadPetitions();
    IReadOnlyList<string> History(string itemId);
    int Import(IEnumerable<WorkItem> items);
    int ImportPetitions(IEnumerable<Petition> items);
    void Save(WorkItem item, WorkItem? previous);
    void SavePetition(Petition item, Petition? previous);
    int DeleteWork(IReadOnlyList<WorkItem> items);
    int DeletePetitions(IReadOnlyList<Petition> items);
    bool HasDeletedWork();
    bool HasDeletedPetitions();
    int UndoWorkDeletion();
    int UndoPetitionDeletion();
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
    Task<ShareMember[]> ListMembersAsync();
    Task AddMemberAsync(NewShareMember member);
    Task PromoteMemberAsync(Guid memberId);
}
