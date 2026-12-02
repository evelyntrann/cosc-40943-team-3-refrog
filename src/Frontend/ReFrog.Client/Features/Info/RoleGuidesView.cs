using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Features.Info;

public sealed class RoleGuidesView(HttpClient http)
{
    private long requestVersion;

    public string SelectedRole { get; private set; } = "DONOR";
    public RoleGuideResponse? Response { get; private set; }
    public bool Loading { get; private set; } = true;
    public bool Unavailable { get; private set; }

    public async Task LoadAsync(string role)
    {
        var version = ++requestVersion;
        SelectedRole = role;
        Response = null;
        Unavailable = false;
        Loading = true;
        RoleGuideResponse? result = null;
        try
        {
            using var response = await http.GetAsync(new Uri($"api/v1/info/guides?role={Uri.EscapeDataString(role)}", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<RoleGuideResponse>>();
            if (response.IsSuccessStatusCode && answer?.Data is { } data &&
                (data.Guide is null || data.HasActiveEvent && ValidGuide(data.Guide, role)))
            {
                result = data;
            }
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or TaskCanceledException
            or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // UC-INF-view-role-guides failure; the view offers retry without changing selection.
        }

        if (version != requestVersion)
        {
            return;
        }

        Response = result;
        Unavailable = result is null;
        Loading = false;
    }

    private static bool ValidGuide(RoleGuide guide, string role) =>
        guide.Role == role && !string.IsNullOrWhiteSpace(guide.Title) &&
        !string.IsNullOrWhiteSpace(guide.SummaryText) && !string.IsNullOrWhiteSpace(guide.RulesSummary) &&
        guide.InstructionalSteps is { Count: > 0 } steps &&
        steps.All(s => s is not null && !string.IsNullOrWhiteSpace(s.Title) && !string.IsNullOrWhiteSpace(s.Body)) &&
        guide.Faqs is { } faqs &&
        faqs.All(f => f is not null && !string.IsNullOrWhiteSpace(f.Question) && !string.IsNullOrWhiteSpace(f.Answer));
}
