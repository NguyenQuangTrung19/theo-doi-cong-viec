using System;

namespace DangUy;

internal sealed record Submission : IRegisterEntry
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string SourceKey { get; init; } = "";
    public string Number { get; init; } = "";
    public string Code { get; init; } = "";
    public DateOnly? Issued { get; init; }
    public string Content { get; init; } = "";
    public string Agency { get; init; } = "";
    public string StandingResult { get; init; } = "";
    public string StandingCommitteeResult { get; init; } = "";
    public string ExecutiveCommitteeResult { get; init; } = "";
    public string Status { get; init; } = "";

    public string IssuedText => WorkItem.Format(Issued);
    public string SearchText => WorkItem.SearchKey($"{Number} {Code} {IssuedText} {Content} {Agency} " +
        $"{StandingResult} {StandingCommitteeResult} {ExecutiveCommitteeResult} {Status}");
}
