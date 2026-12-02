using System.Diagnostics;
using System.Text.Json;
using ReFrog.Contracts.Info;

namespace ReFrog.Server.Features.Info;

public sealed class RoleGuideService(IRoleGuideStore store, ILogger<RoleGuideService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Action<ILogger, string?, int, string, string?, Exception?> LogReadFailure =
        LoggerMessage.Define<string?, int, string, string?>(LogLevel.Error, new EventId(7171, "RoleGuideReadFailure"),
            "Role guide read failed ({FailureType}, {FailureCode}) at {CodeLocations}; trace {TraceId}");

    public async Task<RoleGuideResponse> GetAsync(string role, CancellationToken cancellationToken)
    {
        try
        {
            return await ReadAsync(role, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            var locations = string.Join(";", new StackTrace(failure).GetFrames()
                .Select(frame => frame.GetMethod())
                .Where(method => method?.DeclaringType?.Namespace?.StartsWith("ReFrog", StringComparison.Ordinal) == true)
                .Select(method => $"{method!.DeclaringType!.FullName}.{method.Name}"));
            LogReadFailure(logger, failure.GetType().FullName, failure.HResult, locations,
                Activity.Current?.TraceId.ToString(), null);
            throw;
        }
    }

    private async Task<RoleGuideResponse> ReadAsync(string role, CancellationToken cancellationToken)
    {
        var result = await store.FindActiveGuideAsync(role, cancellationToken);
        if (result.Guide is not { } guide)
        {
            return new RoleGuideResponse(result.HasActiveEvent, null);
        }

        var steps = JsonSerializer.Deserialize<List<GuideStep>>(guide.DetailedStepsJson, JsonOptions);
        var faqs = JsonSerializer.Deserialize<List<GuideFaq>>(guide.FaqsJson, JsonOptions);
        if (steps is null || steps.Count == 0 || steps.Any(s => s is null ||
                string.IsNullOrWhiteSpace(s.Title) || string.IsNullOrWhiteSpace(s.Body)) ||
            faqs is null || faqs.Any(f => f is null || string.IsNullOrWhiteSpace(f.Question) || string.IsNullOrWhiteSpace(f.Answer)) ||
            string.IsNullOrWhiteSpace(guide.Title) || string.IsNullOrWhiteSpace(guide.SummaryText) ||
            string.IsNullOrWhiteSpace(guide.RulesSummary))
        {
            throw new InvalidOperationException("Stored role guide is incomplete.");
        }

        return new RoleGuideResponse(result.HasActiveEvent,
            new RoleGuide(guide.Role, guide.Title, guide.SummaryText, steps, guide.RulesSummary, faqs));
    }
}
