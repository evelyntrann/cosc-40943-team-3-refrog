using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.IdentityVerification;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Features.Volunteer;

public sealed class VolunteerAccessRequestForm(HttpClient http)
{
    private Guid? unconfirmedAttempt;

    public VolunteerRequestStatusResponse? Status { get; private set; }
    public VolunteerRequestReceipt? SavedResult { get; private set; }
    public string? Message { get; private set; }
    public bool Busy { get; private set; }
    public bool OutcomeUnknown => unconfirmedAttempt.HasValue;

    public Task RefreshAsync() => RunAsync(async () =>
    {
        Message = null;
        await ReadStatusAsync();
    });

    public Task CheckSubmissionAsync() => RunAsync(async () =>
    {
        if (unconfirmedAttempt is { } attempt)
        {
            await RecoverAsync(attempt);
            await ReadStatusAsync();
        }
    });

    public Task SubmitAsync() => RunAsync(async () =>
    {
        if (Status is not { CanRequest: true })
        {
            return;
        }

        Message = null;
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
            Message = "Could not submit your request. Try again.";
            return;
        }

        var attempt = Guid.NewGuid();
        SavedResult = null;
        unconfirmedAttempt = attempt;
        await SendAsync(attempt, token);
        if (OutcomeUnknown)
        {
            await RecoverAsync(attempt);
        }
        await ReadStatusAsync();
    });

    private async Task SendAsync(Guid attempt, string token)
    {
        try
        {
            using var request = AntiforgeryRequests.Create(HttpMethod.Post, VolunteerAccessRequestApi.Path, token);
            request.Headers.Add(VolunteerAccessRequestApi.AttemptHeader, attempt.ToString("D", CultureInfo.InvariantCulture));
            using var response = await http.SendAsync(request);
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerRequestSubmission>>();
            if (response.IsSuccessStatusCode && answer?.Data is { } result)
            {
                if (result.Receipt is { } receipt && receipt.AttemptId == attempt)
                {
                    SavedResult = receipt;
                    unconfirmedAttempt = null;
                }
                else if (result.VolunteerAccess == VolunteerAccessValues.RoleActive)
                {
                    unconfirmedAttempt = null;
                    Message = "You already have volunteer access.";
                }
            }
            else if (answer?.Error is { Code: not "REQUEST_OUTCOME_UNKNOWN" } error)
            {
                unconfirmedAttempt = null;
                Message = error.Message;
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            // The POST may have arrived. Only a receipt for this attempt confirms the result.
        }
    }

    private async Task RecoverAsync(Guid attempt)
    {
        try
        {
            var uri = new Uri($"{VolunteerAccessRequestApi.Path}/attempts/{attempt:D}", UriKind.Relative);
            using var response = await http.GetAsync(uri);
            if (response.StatusCode == HttpStatusCode.OK &&
                (await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerRequestReceipt>>())?.Data is { } receipt &&
                receipt.AttemptId == attempt)
            {
                SavedResult = receipt;
                unconfirmedAttempt = null;
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            // A read failure gives no evidence about the POST.
        }
    }

    private async Task ReadStatusAsync()
    {
        Status = null;
        try
        {
            using var response = await http.GetAsync(new Uri(VolunteerAccessRequestApi.Path, UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerRequestStatusResponse>>();
            Status = response.IsSuccessStatusCode ? answer?.Data : null;
            if (Status is null)
            {
                Message ??= answer?.Error?.Message ?? "Volunteer access status is unavailable. Try again.";
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            Message ??= "Volunteer access status is unavailable. Try again.";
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
        finally
        {
            Busy = false;
        }
    }

    private static bool IsResponseFailure(Exception failure) =>
        failure is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException;
}
