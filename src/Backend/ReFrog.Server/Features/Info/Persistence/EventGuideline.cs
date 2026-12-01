namespace ReFrog.Server.Features.Info.Persistence;

/// <summary>UC-INF-view-role-guides; docs/design/INF.md data model.</summary>
public sealed class EventGuideline
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public required string TargetRole { get; set; }
    public required string Title { get; set; }
    public required string SummaryText { get; set; }
    public required string DetailedStepsJson { get; set; }
    public required string RulesSummary { get; set; }
    public required string FaqsJson { get; set; }
}
