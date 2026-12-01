using System.Text.Json.Serialization;

namespace ReFrog.Contracts.Info;

public sealed record RoleGuideResponse(
    [property: JsonRequired] bool HasActiveEvent,
    [property: JsonRequired] RoleGuide? Guide);

public sealed record RoleGuide(
    string Role,
    string Title,
    string SummaryText,
    IReadOnlyList<GuideStep> InstructionalSteps,
    string RulesSummary,
    IReadOnlyList<GuideFaq> Faqs);

public sealed record GuideStep(string Title, string Body);

public sealed record GuideFaq(string Question, string Answer);
