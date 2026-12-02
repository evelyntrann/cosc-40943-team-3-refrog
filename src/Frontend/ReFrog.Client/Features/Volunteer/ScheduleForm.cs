using System.Net.Http.Json;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Features.Volunteer;

public sealed class ScheduleForm(HttpClient http)
{
    public VolunteerScheduleDto? Schedule { get; private set; }
    public bool Loading { get; private set; }
    public bool Busy { get; private set; }
    public ApiError? LoadError { get; private set; }
    public ApiError? CancelError { get; private set; }
    public ScheduledShiftItemDto? PendingCancelShift { get; private set; }
    public string? FeedbackMessage { get; private set; }

    public async Task LoadAsync()
    {
        Loading = true;
        LoadError = null;
        try
        {
            using var response = await http.GetAsync(new Uri("api/v1/me/schedule", UriKind.Relative));
            var answer = await response.Content.ReadFromJsonAsync<ApiResponse<VolunteerScheduleDto>>();
            if (response.IsSuccessStatusCode && answer?.Data is not null)
            {
                Schedule = answer.Data;
            }
            else
            {
                LoadError = answer?.Error ?? Unavailable("UNAVAILABLE", "Your schedule could not be loaded. Try again.");
            }
        }
        catch (Exception)
        {
            LoadError = Unavailable("NETWORK_UNAVAILABLE", "Your schedule could not be loaded. Check connection and retry.");
        }
        finally
        {
            Loading = false;
        }
    }

    public void RequestCancel(ScheduledShiftItemDto shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        CancelError = null;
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
            // FR-SAVE-unknown-outcome: re-check /api/v1/me/schedule when DELETE response is lost.
            PendingCancelShift = null;
            await LoadAsync();
            if (LoadError is null && Schedule is not null && !Schedule.UpcomingShifts.Any(s => s.ShiftId == shiftId))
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

    private static ApiError Unavailable(string code, string message) =>
        new(ApiErrorCategory.Unavailable, code, message);
}
