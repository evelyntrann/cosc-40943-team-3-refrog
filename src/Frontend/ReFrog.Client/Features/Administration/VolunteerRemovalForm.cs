using System.Net.Http.Json;
using System.Text.Json;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using static ReFrog.Contracts.Administration.VolunteerAccessRemovalApi;

namespace ReFrog.Client.Features.Administration;

public sealed class VolunteerRemovalForm(HttpClient http)
{
    private const string Route = VolunteerAccessRemovalApi.Path;
    public IReadOnlyList<VolunteerRemovalTarget>? Targets { get; private set; }
    public VolunteerRemovalContext? Context { get; private set; }
    public VolunteerRemovalRequest? Attempt { get; private set; }
    public string? Choice { get; set; }
    public string? Message { get; private set; }
    public string? Error { get; private set; }
    public bool Busy { get; private set; }
    public bool Uncertain { get; private set; }

    public Task LoadAsync() => RunAsync(async () =>
    {
        var response = await GetAsync<IReadOnlyList<VolunteerRemovalTarget>>(Route + "/targets");
        Targets = response?.Data;
        Error = response?.Error?.Message;
    });

    public Task SelectAsync(VolunteerRemovalTarget target) => RunAsync(async () =>
    {
        Message = null;
        Context = null;
        Choice = null;
        var response = await GetAsync<VolunteerRemovalContext>(
            $"{Route}/context?targetKind={target.TargetKind}&targetId={target.TargetId}");
        Context = response?.Data;
        Choice = Context?.AllowedChoices.Count == 1 ? Context.AllowedChoices[0] : null;
        Error = response?.Error?.Message;
    });

    public void Cancel()
    {
        if (Busy || Uncertain)
        {
            return;
        }

        Context = null;
        Attempt = null;
        Choice = null;
        Error = null;
    }

    public Task ConfirmAsync() => RunAsync(async () =>
    {
        if (Context is null || Choice is null || !Context.AllowedChoices.Contains(Choice))
        {
            return;
        }

        var token = await AntiforgeryRequests.FetchTokenAsync(http);
        if (string.IsNullOrEmpty(token))
        {
            Error = Uncertain ? "The removal outcome is still unconfirmed." : "Removal was not sent. Try again.";
            return;
        }

        Attempt ??= new VolunteerRemovalRequest(Context.Confirmation, Choice, Guid.NewGuid());
        using var request = AntiforgeryRequests.Create(HttpMethod.Post, Route, token, Attempt);
        var wasUncertain = Uncertain;
        Uncertain = true;
        try
        {
            using var reply = await http.SendAsync(request);
            var response = await reply.Content.ReadFromJsonAsync<ApiResponse<VolunteerRemovalResult>>();
            if (reply.IsSuccessStatusCode && TryAccept(response?.Data))
            {
                return;
            }
            if (response?.Error is { } error &&
                ((int)reply.StatusCode < 500 || error.Code is "NOT_RECORDED" or "UNAVAILABLE"))
            {
                if (!wasUncertain)
                {
                    Uncertain = false;
                    Error = error.Message;
                    if (error.Code is "REMOVAL_CONTEXT_STALE" or "NOT_FOUND" or "REQUEST_ID_REUSED")
                    {
                        Context = null;
                        Attempt = null;
                        Choice = null;
                    }
                    return;
                }
            }
        }
        catch (Exception failure) when (IsTransportFailure(failure))
        {
            // The request could already have committed.
        }
        await CheckAsync();
    });

    public Task RecoverAsync() => RunAsync(CheckAsync);

    private async Task CheckAsync()
    {
        if (Attempt is not { } attempt)
        {
            return;
        }

        var response = await GetAsync<VolunteerRemovalResult>($"{Route}/attempts/{attempt.AttemptId}");
        if (!TryAccept(response?.Data))
        {
            Error = "The removal outcome is unconfirmed. Check the original attempt again.";
        }
    }

    private bool TryAccept(VolunteerRemovalResult? saved)
    {
        if (saved is null || Context is null || Attempt is null || saved.AttemptId != Attempt.AttemptId ||
            saved.EventId != Context.EventId || saved.TargetId != Context.TargetId ||
            saved.TargetKind != Context.TargetKind || saved.Choice != Attempt.Choice ||
            saved.Outcome is not (Removed or AlreadyRemoved))
        {
            return false;
        }

        Message = saved.Outcome == AlreadyRemoved ? "The access was already removed." :
            saved.Choice == RevokeApproval ? "Email approval revoked." : "Volunteer access removed.";
        if (saved.Restricted == true)
        {
            Message += " The account is restricted.";
        }
        CancelAfterSave(saved.TargetId);
        return true;
    }

    private void CancelAfterSave(Guid targetId)
    {
        Targets = Targets?.Where(target => target.TargetId != targetId).ToList();
        Uncertain = false;
        Attempt = null;
        Context = null;
        Choice = null;
        Error = null;
    }

    private async Task<ApiResponse<T>?> GetAsync<T>(string path)
    {
        using var response = await http.GetAsync(new Uri(path, UriKind.Relative));
        return await response.Content.ReadFromJsonAsync<ApiResponse<T>>();
    }

    private async Task RunAsync(Func<Task> operation)
    {
        if (Busy)
        {
            return;
        }
        Busy = true;
        Error = null;
        try
        {
            await operation();
        }
        catch (Exception failure) when (IsTransportFailure(failure))
        {
            Error = Uncertain ? "The removal outcome is unconfirmed. Check the original attempt again." :
                "Volunteer removal is temporarily unavailable. Try again.";
        }
        finally
        {
            Busy = false;
        }
    }

    private static bool IsTransportFailure(Exception failure) =>
        failure is HttpRequestException or OperationCanceledException or JsonException or NotSupportedException;
}
