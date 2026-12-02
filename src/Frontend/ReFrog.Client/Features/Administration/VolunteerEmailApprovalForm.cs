using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;

namespace ReFrog.Client.Features.Administration;

public sealed class VolunteerEmailApprovalForm(HttpClient http)
{
    private Guid? currentAttemptId;
    public VolunteerEmailApprovalContext? Context { get; private set; }
    public VolunteerEmailApprovalConfirmation? Confirmation { get; private set; }
    public VolunteerEmailApprovalResult? Result { get; private set; }
    public Guid? RecoveryAttemptId { get; private set; }
    public string Email { get; set; } = string.Empty;
    public ApiError? Error { get; private set; }
    public string? Message { get; private set; }
    public bool Busy { get; private set; }

    public string? FieldError(string name) =>
        Error?.Fields?.TryGetValue(name, out var message) == true ? message : null;

    public Task LoadAsync() => RunAsync(async () =>
    {
        using var response = await http.GetAsync(new Uri(
            VolunteerEmailApprovalApi.Path + "/context", UriKind.Relative));
        var answer = await ReadAsync<VolunteerEmailApprovalContext>(response);
        Context = response.IsSuccessStatusCode ? answer?.Data : null;
        Error = Context is null ? answer?.Error ?? Unavailable() : null;
    });

    public Task ReviewAsync() => RunAsync(async () =>
    {
        if (Context is null)
        {
            return;
        }

        ResetFeedback();
        var token = await FetchTokenAsync();
        if (token is null)
        {
            Error = Unavailable();
            return;
        }

        using var request = AntiforgeryRequests.Create(
            HttpMethod.Post,
            VolunteerEmailApprovalApi.Path + "/context",
            token,
            new PrepareVolunteerEmailApprovalRequest(Context.EventId, Email));
        using var response = await http.SendAsync(request);
        var answer = await ReadAsync<VolunteerEmailApprovalConfirmation>(response);
        if (response.IsSuccessStatusCode && answer?.Data is { } confirmation)
        {
            Confirmation = confirmation;
            Email = confirmation.Email;
            currentAttemptId = null;
            return;
        }

        Error = answer?.Error ?? Unavailable();
    });

    public void Cancel()
    {
        Confirmation = null;
        currentAttemptId = null;
        Error = null;
        Message = null;
    }

    public Task ConfirmAsync() => RunAsync(async () =>
    {
        if (Confirmation is not { } confirmation)
        {
            return;
        }

        ResetFeedback();
        var token = await FetchTokenAsync();
        if (token is null)
        {
            Error = Unavailable();
            return;
        }

        var attemptId = currentAttemptId ??= Guid.NewGuid();
        try
        {
            using var request = AntiforgeryRequests.Create(
                HttpMethod.Post,
                VolunteerEmailApprovalApi.Path,
                token,
                new GrantVolunteerEmailApprovalRequest(attemptId, confirmation.Confirmation));
            using var response = await http.SendAsync(request);
            var answer = await ReadAsync<VolunteerEmailApprovalResult>(response);
            if (response.IsSuccessStatusCode && answer?.Data is { } saved)
            {
                Apply(saved);
                return;
            }

            if (answer?.Error?.Code == "REQUEST_OUTCOME_UNKNOWN" || answer?.Error is null)
            {
                RecoveryAttemptId = attemptId;
                await RecoverAsync(attemptId, confirmation.EventId);
                return;
            }

            Error = answer.Error;
            if (answer.Error.Code == "EVENT_CONTEXT_STALE")
            {
                Confirmation = null;
                currentAttemptId = null;
                await RefreshContextAsync();
            }
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            RecoveryAttemptId = attemptId;
            await RecoverAsync(attemptId, confirmation.EventId);
        }
    });

    public Task CheckSavedAttemptAsync() => RunAsync(async () =>
    {
        if (RecoveryAttemptId is { } attemptId && Context is { } context)
        {
            await RecoverAsync(attemptId, context.EventId);
        }
    });

    private async Task RecoverAsync(Guid attemptId, Guid eventId)
    {
        try
        {
            using var response = await http.GetAsync(new Uri(
                $"{VolunteerEmailApprovalApi.Path}/attempts/{attemptId:D}?eventId={eventId:D}",
                UriKind.Relative));
            var answer = await ReadAsync<VolunteerEmailApprovalResult>(response);
            if (response.IsSuccessStatusCode && answer?.Data is { } saved && saved.AttemptId == attemptId)
            {
                Apply(saved);
                return;
            }

            Error = answer?.Error;
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            Error = null;
        }

        Message = "The approval could not be confirmed. Check the saved attempt again.";
    }

    private void Apply(VolunteerEmailApprovalResult saved)
    {
        Result = saved;
        currentAttemptId = null;
        RecoveryAttemptId = null;
        Confirmation = null;
        Error = null;
        Message = saved.Outcome switch
        {
            VolunteerEmailApprovalOutcome.Granted => "Volunteer access granted.",
            VolunteerEmailApprovalOutcome.AwaitingVerifiedSignIn =>
                "Approval saved. Access will begin after a matching verified sign-in.",
            _ => "The existing volunteer access or approval was found.",
        };
    }

    private async Task<string?> FetchTokenAsync()
    {
        try
        {
            return await AntiforgeryRequests.FetchTokenAsync(http);
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            return null;
        }
    }

    private async Task RefreshContextAsync()
    {
        using var response = await http.GetAsync(new Uri(
            VolunteerEmailApprovalApi.Path + "/context", UriKind.Relative));
        var answer = await ReadAsync<VolunteerEmailApprovalContext>(response);
        if (response.IsSuccessStatusCode && answer?.Data is { } context)
        {
            Context = context;
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (Busy)
        {
            return;
        }

        Busy = true;
        try
        {
            await action();
        }
        catch (Exception failure) when (IsResponseFailure(failure))
        {
            Error = Unavailable();
        }
        finally
        {
            Busy = false;
        }
    }

    private void ResetFeedback()
    {
        Error = null;
        Message = null;
        Result = null;
    }

    private static Task<ApiResponse<T>?> ReadAsync<T>(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<ApiResponse<T>>();

    private static bool IsResponseFailure(Exception failure) =>
        failure is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException;

    private static ApiError Unavailable() => new(
        ApiErrorCategory.Unavailable,
        "UNAVAILABLE",
        "Volunteer approval is temporarily unavailable. Try again.");
}
