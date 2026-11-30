using System.Net.Http.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Features.Volunteer;

public sealed class OpenShiftsForm(HttpClient http)
{
    public IReadOnlyList<OpenShiftDto> Shifts { get; private set; } = [];
    public bool Loading { get; private set; }
    public bool Busy { get; private set; }
    public ApiError? LoadError { get; private set; }
    public ApiError? SignUpError { get; private set; }
    public ApiError? CancelError { get; private set; }
    public OpenShiftDto? PendingCancelShift { get; private set; }
    public string? FeedbackMessage { get; private set; }

    public async Task LoadAsync()
    {
        Loading = true;
        LoadError = null;
        try
        {
            using var response = await http.GetAsync(new Uri("api/v1/shifts/open", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<OpenShiftDto>>>();
            if (response.IsSuccessStatusCode && answer?.Data is not null)
            {
                Shifts = answer.Data;
            }
            else
            {
                LoadError = answer?.Error ?? Unavailable("UNAVAILABLE", "Open shifts could not be loaded. Try again.");
            }
        }
        catch (Exception)
        {
            LoadError = Unavailable("NETWORK_UNAVAILABLE", "Open shifts could not be loaded. Check connection and retry.");
        }
        finally
        {
            Loading = false;
        }
    }

    public void RequestCancel(OpenShiftDto shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        CancelError = null;
        SignUpError = null;
        FeedbackMessage = null;
        PendingCancelShift = shift;
    }

    public void DismissCancel()
    {
        PendingCancelShift = null;
    }

    public async Task<bool> ConfirmCancelAsync()
    {
        if (PendingCancelShift is null)
        {
            return false;
        }

        var shiftId = PendingCancelShift.ShiftId;
        Busy = true;
        CancelError = null;
        SignUpError = null;
        FeedbackMessage = null;

        try
        {
            using var response = await http.DeleteAsync(new Uri($"api/v1/shifts/{shiftId}/assignments/me", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<CancelResultDto>>();

            if (response.IsSuccessStatusCode && answer?.Data is { Assigned: false })
            {
                PendingCancelShift = null;
                FeedbackMessage = "Cancelled.";
                await LoadAsync();
                return true;
            }

            PendingCancelShift = null;
            CancelError = answer?.Error ?? Unavailable("SAVE_FAILED", "Cancellation did not complete. You remain assigned to this shift.");
            await LoadAsync();
            return false;
        }
        catch (Exception)
        {
            // FR-SAVE-unknown-outcome: re-check current state rather than assuming failure when response is lost.
            PendingCancelShift = null;
            await LoadAsync();
            if (LoadError is null && !Shifts.Any(s => s.ShiftId == shiftId && s.AssignedToMe))
            {
                FeedbackMessage = "Cancelled.";
                return true;
            }

            CancelError = Unavailable("SAVE_FAILED", "Cancellation did not complete. You remain assigned to this shift.");
            return false;
        }
        finally
        {
            Busy = false;
        }
    }

    public async Task<SignUpResultDto?> SignUpAsync(Guid shiftId)
    {
        Busy = true;
        SignUpError = null;
        CancelError = null;
        PendingCancelShift = null;
        FeedbackMessage = null;

        try
        {
            using var response = await http.PostAsync(new Uri($"api/v1/shifts/{shiftId}/assignments", UriKind.Relative), null);
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<SignUpResultDto>>();

            if (response.IsSuccessStatusCode && answer?.Data is not null)
            {
                var result = answer.Data;
                if (result.AlreadyAssigned)
                {
                    FeedbackMessage = "You are already signed up for this shift.";
                }
                else if (result.Status == AssignmentStatus.Pending)
                {
                    FeedbackMessage = "Signed up, awaiting administrator approval.";
                }
                else
                {
                    FeedbackMessage = "Sign-up confirmed!";
                }

                await LoadAsync();
                return result;
            }

            SignUpError = answer?.Error ?? Unavailable("SAVE_FAILED", "Sign-up did not complete. No assignment was made.");
            await LoadAsync();
            return null;
        }
        catch (Exception)
        {
            SignUpError = Unavailable("SAVE_FAILED", "Sign-up did not complete. Check connection and try again.");
            return null;
        }
        finally
        {
            Busy = false;
        }
    }

    private static ApiError Unavailable(string code, string message) =>
        new(ApiErrorCategory.Unavailable, code, message);
}
