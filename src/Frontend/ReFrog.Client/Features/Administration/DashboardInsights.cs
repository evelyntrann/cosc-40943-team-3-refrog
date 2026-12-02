using System.Globalization;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Time;

namespace ReFrog.Client.Features.Administration;

/// <summary>
/// Display-only views of the dashboard answer (issue #186, <c>UC-ADM-view-dashboard</c>): the unfilled shifts soonest
/// first, coverage by location and day, and the approved volunteer hours total. Everything here adds up or reorders
/// the server's figures; which shift is unfilled stays the server's decision (architecture §8.2.4), and days are
/// America/Chicago calendar days (§8.2.2). Which figures the client wants, and how volunteer hours are counted, are
/// open (<c>OI-37</c>).
/// </summary>
public sealed class DashboardInsights
{
    public DashboardInsights(DashboardResponse summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var placed = summary.Locations
            .SelectMany(location => location.Shifts.Select(shift => new PlacedShift(location.Name, shift)))
            .ToList();

        Days = [.. placed.Select(x => x.Day).Distinct().Order()];
        Rows = [.. summary.Locations.Select(location => new CoverageRow(location.Name,
            [.. Days.Select(day => Cell(location.Shifts.Where(shift => DayOf(shift) == day).ToList()))]))];
        Attention = [.. placed.Where(x => x.Shift.Unfilled).OrderBy(x => x.Shift.StartsAt).ThenBy(x => x.LocationName, StringComparer.Ordinal)
            .Select(x => new AttentionItem(x.LocationName, x.Shift))];
        ShiftCount = placed.Count;
        AwaitingApproval = summary.Locations.Sum(x => x.Coverage.PendingCount);
        ApprovedHours = placed.Sum(x => Length(x.Shift) * x.Shift.Coverage.ActiveCount);
    }

    /// <summary>The calendar days that have at least one shift, in order.</summary>
    public IReadOnlyList<DateOnly> Days { get; }

    /// <summary>One row per location, in the server's order; a null cell means no shift that day.</summary>
    public IReadOnlyList<CoverageRow> Rows { get; }

    /// <summary>Every shift the server marks unfilled, soonest first. No time window is applied.</summary>
    public IReadOnlyList<AttentionItem> Attention { get; }

    public int ShiftCount { get; }

    public int AwaitingApproval { get; }

    /// <summary>Shift length times approved (<c>ACTIVE</c>) sign-ups, summed. An assumption until <c>OI-37</c>.</summary>
    public double ApprovedHours { get; }

    /// <summary>"12.5" style, invariant, at most one decimal.</summary>
    public static string FormatHours(double hours) =>
        Math.Round(hours, 1, MidpointRounding.AwayFromZero).ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>"Mon May 3" for a column heading.</summary>
    public static string ShortDay(DateOnly day) => day.ToString("ddd MMM d", CultureInfo.InvariantCulture);

    private static DateOnly DayOf(DashboardShift shift) => DateOnly.FromDateTime(EventTime.ToEventLocal(shift.StartsAt).DateTime);

    private static double Length(DashboardShift shift) => Math.Max(0, (shift.EndsAt - shift.StartsAt).TotalHours);

    private static CoverageCell? Cell(List<DashboardShift> shifts) =>
        shifts.Count == 0
            ? null
            : new CoverageCell(shifts.Sum(x => x.Coverage.HeldCount), shifts.Sum(x => x.Coverage.RequiredCount), shifts.Count);

    internal static int Percent(int part, int whole) => whole <= 0 ? 0 : Math.Min(100, part * 100 / whole);

    private sealed record PlacedShift(string LocationName, DashboardShift Shift)
    {
        public DateOnly Day => DayOf(Shift);
    }
}

/// <summary>A location's held and required spots on one day.</summary>
public sealed record CoverageCell(int Held, int Required, int Shifts)
{
    public int Percent => DashboardInsights.Percent(Held, Required);

    /// <summary>The heatmap step, 1 (under a quarter held) to 5 (every spot held).</summary>
    public int Step => Percent switch
    {
        >= 100 => 5,
        >= 75 => 4,
        >= 50 => 3,
        >= 25 => 2,
        _ => 1,
    };
}

public sealed record CoverageRow(string Location, IReadOnlyList<CoverageCell?> Cells);

public sealed record AttentionItem(string Location, DashboardShift Shift);
