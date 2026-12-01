using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;

namespace ReFrog.Client.Layout;

/// <summary>What the navigation knows about the visitor, from <c>GET /api/v1/me/session</c>.</summary>
public enum NavSessionState
{
    /// <summary>The first answer has not arrived; the account area stays empty rather than guess.</summary>
    Loading,

    SignedOut,

    SignedIn,

    /// <summary>No usable answer (for example 503 AUTHENTICATION_UNAVAILABLE); both Sign in and Account are offered.</summary>
    Unknown,
}

/// <summary>
/// The session as the sidebar shows it. Display only: it decides which links appear, never what a request may do.
/// The server checks every administrator request itself (architecture §8.1; browser state is not authorization
/// evidence). A reload keeps the last answer on screen until the new one arrives, and an answer that arrives after a
/// newer request is ignored.
/// </summary>
public sealed class NavSession(HttpClient http)
{
    private int latest;

    public NavSessionState State { get; private set; } = NavSessionState.Loading;

    public CurrentSessionResponse? Session { get; private set; }

    public bool IsAdministrator => State == NavSessionState.SignedIn && Session?.IsAdministrator == true;

    public async Task LoadAsync()
    {
        var request = Interlocked.Increment(ref latest);
        NavSessionState state;
        CurrentSessionResponse? session = null;
        try
        {
            using var response = await http.GetAsync(new Uri("api/v1/me/session", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<CurrentSessionResponse>>();
            session = answer?.Data;
            state = session is not null ? NavSessionState.SignedIn
                : answer?.Error?.Code == "AUTHENTICATION_REQUIRED" ? NavSessionState.SignedOut
                : NavSessionState.Unknown;
        }
        catch (Exception failure) when (failure is HttpRequestException or JsonException or TaskCanceledException
            or NotSupportedException or InvalidOperationException)
        {
            state = NavSessionState.Unknown;
        }

        if (request == latest)
        {
            State = state;
            Session = session;
        }
    }
}
