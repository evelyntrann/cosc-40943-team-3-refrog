using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Features.Administration;

public sealed class VolunteerRequestReviewForm(HttpClient http)
{
    public VolunteerRequestReviewList? List { get; private set; }
    public VolunteerRequestReviewDetail? Detail { get; private set; }
    public string? PendingDecision { get; private set; }
    public string? Message { get; private set; }
    public Guid? RecoveryRequestId { get; private set; }
    public bool Busy { get; private set; }

    public Task LoadAsync() => RunAsync(async () =>
    {
        Message = null;
        using var response = await http.GetAsync(new Uri(VolunteerRequestReviewApi.Path, UriKind.Relative));
        var answer = await ReadAsync<VolunteerRequestReviewList>(response);
        List = response.IsSuccessStatusCode ? answer?.Data : null;
        Message = List is null ? answer?.Error?.Message ?? "Volunteer requests are unavailable. Try again." : null;
    });

    public Task SelectAsync(Guid requestId) => RunAsync(async () =>
    {
        PendingDecision = null;
        RecoveryRequestId = null;
        Message = null;
        await ReadDetailAsync(requestId);
    });

    public void BeginDecision(string decision)
    {
        if (Detail?.CanDecide == true)
        {
            PendingDecision = decision;
        }
    }

    public void CancelDecision() => PendingDecision = null;

    public Task ConfirmDecisionAsync() => RunAsync(async () =>
    {
        if (RecoveryRequestId.HasValue || Detail is not { CanDecide: true } detail ||
            PendingDecision is not { } decision)
        {
            return;
        }

        string? token;
        try
        {
            token = await AntiforgeryRequests.FetchTokenAsync(http);
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            token = null;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            Message = "The decision could not be submitted. Try again.";
            return;
        }

        var outcomeUnknown = false;
        try
        {
            using var request = AntiforgeryRequests.Create(
                HttpMethod.Post,
                $"{VolunteerRequestReviewApi.Path}/{detail.RequestId:D}/decision",
                token,
                new VolunteerRequestDecisionRequest(decision));
            using var response = await http.SendAsync(request);
            var answer = await ReadAsync<VolunteerRequestReviewDetail>(response);
            if (response.IsSuccessStatusCode && answer?.Data is { } saved)
            {
                Detail = saved;
                PendingDecision = null;
                Message = saved.Status == VolunteerRequestStatus.Approved
                    ? "Volunteer access approved."
                    : "Volunteer request declined.";
                await RefreshListAsync();
                return;
            }

            outcomeUnknown = answer?.Error?.Code == "REQUEST_OUTCOME_UNKNOWN" || answer?.Error is null;
            if (!outcomeUnknown)
            {
                Message = answer?.Error?.Message ?? "The decision could not be saved. Try again.";
                PendingDecision = null;
                if (answer?.Error?.Code is "VOLUNTEER_REQUEST_ALREADY_DECIDED" or "NOT_FOUND")
                {
                    await ReadDetailAsync(detail.RequestId);
                }

                return;
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            outcomeUnknown = true;
        }

        if (outcomeUnknown)
        {
            RecoveryRequestId = detail.RequestId;
            await RecoverAsync(detail.RequestId);
        }
    });

    public Task CheckSavedDecisionAsync() => RunAsync(async () =>
    {
        if (RecoveryRequestId is { } id)
        {
            await RecoverAsync(id);
        }
    });

    private async Task RecoverAsync(Guid requestId)
    {
        await ReadDetailAsync(requestId);
        if (Detail is { Status: VolunteerRequestStatus.Approved or VolunteerRequestStatus.Declined } saved &&
            saved.RequestId == requestId)
        {
            RecoveryRequestId = null;
            PendingDecision = null;
            Message = saved.Status == VolunteerRequestStatus.Approved
                ? "Volunteer access approved." : "Volunteer request declined.";
            await RefreshListAsync();
        }
        else
        {
            Message = "The decision could not be confirmed. Check the saved decision again.";
        }
    }

    private async Task ReadDetailAsync(Guid requestId)
    {
        try
        {
            using var response = await http.GetAsync(
                new Uri($"{VolunteerRequestReviewApi.Path}/{requestId:D}", UriKind.Relative));
            var answer = await ReadAsync<VolunteerRequestReviewDetail>(response);
            Detail = response.IsSuccessStatusCode ? answer?.Data : null;
            if (Detail is null)
            {
                Message = answer?.Error?.Message ?? "The volunteer request is unavailable. Try again.";
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            Detail = null;
            Message = "The volunteer request is unavailable. Try again.";
        }
    }

    private async Task RefreshListAsync()
    {
        try
        {
            using var response = await http.GetAsync(new Uri(VolunteerRequestReviewApi.Path, UriKind.Relative));
            var answer = await ReadAsync<VolunteerRequestReviewList>(response);
            if (response.IsSuccessStatusCode)
            {
                List = answer?.Data;
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            // The saved detail is authoritative; a list refresh failure does not undo it.
        }
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (Busy)
        {
            return;
        }

        Busy = true;
        try
        {
            await operation();
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            Message = "Volunteer requests are unavailable. Try again.";
        }
        finally
        {
            Busy = false;
        }
    }

    private static Task<ApiResponse<T>?> ReadAsync<T>(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<ApiResponse<T>>();

    private static bool IsResponseFailure(Exception failure) =>
        failure is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException;
}
