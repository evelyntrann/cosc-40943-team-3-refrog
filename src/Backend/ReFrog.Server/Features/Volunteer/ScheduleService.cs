using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Volunteer.Persistence;

namespace ReFrog.Server.Features.Volunteer;

/// <summary>
/// Builds a volunteer's personal schedule and derived hours from held assignments,
/// ADM shift times, and INF location details (VOL.md UC-VOL-view-schedule).
/// </summary>
public sealed class ScheduleService(
    IVolStore volStore,
    ShiftService shiftService,
    EventConfigService eventConfig,
    TimeProvider timeProvider)
{
    public async Task<VolunteerScheduleDto> GetScheduleAsync(
        Guid volunteerId, CancellationToken cancellationToken)
    {
        var assignments = await volStore.ListHeldAssignmentsForVolunteerAsync(volunteerId, cancellationToken);
        if (assignments.Count == 0)
        {
            return new VolunteerScheduleDto([], 0m, 0m);
        }

        var shiftIds = assignments.Select(a => a.ShiftId).Distinct().ToList();
        var shifts = await shiftService.FindByIdsAsync(shiftIds, cancellationToken);
        var shiftsById = shifts.ToDictionary(s => s.ShiftId);

        var locationsById = new Dictionary<Guid, ConfiguredLocation>();
        foreach (var eventId in shifts.Select(s => s.EventId).Distinct())
        {
            var eventLocations = await eventConfig.GetLocationsForEventAsync(eventId, cancellationToken);
            foreach (var loc in eventLocations)
            {
                locationsById[loc.Id] = loc;
            }
        }

        var now = timeProvider.GetUtcNow();
        var upcoming = new List<ScheduledShiftItemDto>();
        decimal finishedHours = 0m;
        decimal plannedHours = 0m;

        foreach (var assignment in assignments)
        {
            if (!shiftsById.TryGetValue(assignment.ShiftId, out var shift))
            {
                continue;
            }

            var durationHours = (decimal)(shift.EndsAt - shift.StartsAt).TotalHours;
            var isActive = assignment.Status == AssignmentStatus.Active;

            if (shift.EndsAt > now)
            {
                locationsById.TryGetValue(shift.LocationId, out var location);
                upcoming.Add(new ScheduledShiftItemDto(
                    shift.ShiftId,
                    shift.EventId,
                    shift.LocationId,
                    location?.Name ?? "Donation Location",
                    location?.Address ?? string.Empty,
                    shift.StartsAt,
                    shift.EndsAt,
                    assignment.Status));

                if (isActive)
                {
                    plannedHours += durationHours;
                }
            }
            else if (isActive)
            {
                finishedHours += durationHours;
            }
        }

        var orderedUpcoming = upcoming
            .OrderBy(s => s.StartsAt)
            .ThenBy(s => s.ShiftId)
            .ToList();

        return new VolunteerScheduleDto(orderedUpcoming, finishedHours, plannedHours);
    }
}
