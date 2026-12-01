using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;
using ReFrog.Contracts.Time;

namespace ReFrog.Client.Features.Info;

/// <summary>
/// State and server call behind <c>LocationsPage</c> (UC-INF-view-locations steps 1–3). Which locations are listed is
/// decided by the server; this class only displays its answer.
/// </summary>
public sealed class LocationsView(HttpClient http)
{
    private static readonly ApiError NoAnswer = new(ApiErrorCategory.Unavailable, "NETWORK_UNAVAILABLE",
        "Locations could not be loaded. Check your connection and try again.");

    public IReadOnlyList<LocationSummary>? Locations { get; private set; }

    /// <summary>The server's error from the shared envelope, or NETWORK_UNAVAILABLE when no readable answer arrived.</summary>
    public ApiError? Error { get; private set; }

    /// <summary>True after a failed load; the page offers a retry (architecture §8.2.1).</summary>
    public bool Unavailable => Error is not null;

    public bool Loading => Locations is null && Error is null;

    /// <summary>Extension 2a: the server answered, and no location is listed yet.</summary>
    public bool IsEmpty => Locations is { Count: 0 };

    public async Task LoadAsync()
    {
        Locations = null;
        Error = null;
        try
        {
            // Read the shared envelope for every status, so a server error keeps its category and code.
            using var response = await http.GetAsync(new Uri("api/v1/info/locations", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<LocationsResponse>>();
            Locations = answer?.Data?.Locations;
            Error = Locations is null ? answer?.Error ?? NoAnswer : null;
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or TaskCanceledException
            or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // Includes non-JSON replies (for example a captive portal) and a malformed envelope.
            Locations = null;
            Error = NoAnswer;
        }
    }

    /// <summary>One opening period on a 12-hour clock, for example "2:00 p.m. to 6:00 p.m." (architecture §8.2.2).</summary>
    public static string FormatHours(LocationOpeningHours hours) =>
        $"{EventTime.FormatTime(hours.OpenTime)} to {EventTime.FormatTime(hours.CloseTime)}";

    /// <summary>
    /// A schedule's open days in one phrase for the home page summary: "Monday", "Monday and Tuesday",
    /// "Monday–Saturday" for three or more days in a row, otherwise a comma list. Empty when no hours are published.
    /// </summary>
    public static string DescribeDays(IReadOnlyList<LocationOpeningHours> schedule)
    {
        var days = schedule.Select(x => x.DayOfWeek).Distinct().Order().ToList();
        var consecutive = days.Zip(days.Skip(1), (earlier, later) => later - earlier).All(step => step == 1);
        return days.Count switch
        {
            0 => string.Empty,
            1 => $"{days[0]}",
            2 => $"{days[0]} and {days[1]}",
            _ when consecutive => $"{days[0]}–{days[^1]}",
            _ => string.Join(", ", days),
        };
    }

    /// <summary>The one opening period every listed day shares, or "Hours vary by day"; empty when none is published.</summary>
    public static string DescribeHours(IReadOnlyList<LocationOpeningHours> schedule)
    {
        var periods = schedule.Select(x => (x.OpenTime, x.CloseTime)).Distinct().ToList();
        return periods.Count switch
        {
            0 => string.Empty,
            1 => FormatHours(schedule[0]),
            _ => "Hours vary by day",
        };
    }
}
