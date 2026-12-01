using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Client.Features.Info;

/// <summary>
/// State and server call behind <c>LocationDetailPage</c> (UC-INF-view-locations step 4). A location the server does
/// not list answers <c>NOT_FOUND</c>, which is an answer to show, not a failure to retry.
/// </summary>
public sealed class LocationDetailView(HttpClient http)
{
    private static readonly ApiError NoAnswer = new(ApiErrorCategory.Unavailable, "NETWORK_UNAVAILABLE",
        "This location could not be loaded. Check your connection and try again.");

    public LocationDetail? Location { get; private set; }

    public ApiError? Error { get; private set; }

    public bool NotFound => Error?.Code == "NOT_FOUND";

    /// <summary>True after a failed load other than not found; the page offers a retry (architecture §8.2.1).</summary>
    public bool Unavailable => Error is not null && !NotFound;

    public bool Loading => Location is null && Error is null;

    public async Task LoadAsync(Guid locationId)
    {
        Location = null;
        Error = null;
        try
        {
            using var response = await http.GetAsync(new Uri($"api/v1/info/locations/{locationId}", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<LocationDetail>>();
            Location = answer?.Data;
            Error = Location is null ? answer?.Error ?? NoAnswer : null;
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or TaskCanceledException
            or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            Location = null;
            Error = NoAnswer;
        }
    }
}
