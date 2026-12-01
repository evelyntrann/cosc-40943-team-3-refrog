using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Time;

namespace ReFrog.Client.Features.Administration;

/// <summary>
/// A location's weekly operating hours in one line for the shift page (<c>BR-event-schedule</c>, architecture
/// §8.2.2). Consecutive days that share one period are grouped, so "Monday–Saturday 2:00 p.m. to 6:00 p.m." replaces
/// six repeated entries; days with different hours stay separate, for example
/// "Monday 9:00 a.m. to 5:00 p.m.; Tuesday 9:00 a.m. to 12:00 p.m.". Display only: the server checks shifts
/// against the hours themselves.
/// </summary>
public static class OpeningHoursText
{
    public const string NoHours = "No operating hours set.";

    public static string Describe(IReadOnlyList<LocationHours> hours)
    {
        if (hours.Count == 0)
        {
            return NoHours;
        }

        var groups = new List<(DayOfWeek First, DayOfWeek Last, TimeOnly Opens, TimeOnly Closes)>();
        foreach (var period in hours.OrderBy(x => x.Day).ThenBy(x => x.Opens))
        {
            if (groups.Count > 0 && groups[^1] is var last && last.Opens == period.Opens && last.Closes == period.Closes &&
                period.Day - last.Last == 1)
            {
                groups[^1] = last with { Last = period.Day };
            }
            else
            {
                groups.Add((period.Day, period.Day, period.Opens, period.Closes));
            }
        }

        return string.Join("; ", groups.Select(group =>
            $"{(group.First == group.Last ? $"{group.First}" : $"{group.First}–{group.Last}")} " +
            $"{EventTime.FormatTime(group.Opens)} to {EventTime.FormatTime(group.Closes)}"));
    }
}
