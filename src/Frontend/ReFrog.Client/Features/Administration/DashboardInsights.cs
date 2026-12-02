using System.Globalization;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Time;

namespace ReFrog.Client.Features.Administration;

/// <summary>
/// Display-only views of the dashboard answer (issue #186, <c>UC-ADM-view-dashboard</c>): key facts, the unfilled shifts
/// soonest first, coverage by location and day, and scheduled volunteer hours. Everything here adds up or reorders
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
        Hours = [.. summary.Locations.Where(location => location.Shifts.Count > 0)
            .Select(location => new LocationVolunteerHours(location.Name,
                location.Shifts.Sum(shift => Length(shift) * shift.Coverage.ActiveCount),
                location.Shifts.Sum(shift => Length(shift) * shift.Coverage.HeldCount)))
            .OrderByDescending(x => x.Approved).ThenBy(x => x.Location, StringComparer.Ordinal)];

        ShiftCount = placed.Count;
        AwaitingApproval = summary.Locations.Sum(x => x.Coverage.PendingCount);
        ApprovedHours = Hours.Sum(x => x.Approved);
        Facts = BuildFacts(summary, placed);
    }

    /// <summary>The calendar days that have at least one shift, in order.</summary>
    public IReadOnlyList<DateOnly> Days { get; }

    /// <summary>One row per location, in the server's order; a null cell means no shift that day.</summary>
    public IReadOnlyList<CoverageRow> Rows { get; }

    /// <summary>Every shift the server marks unfilled, soonest first. No time window is applied.</summary>
    public IReadOnlyList<AttentionItem> Attention { get; }

    /// <summary>Locations with shifts, most approved hours first.</summary>
    public IReadOnlyList<LocationVolunteerHours> Hours { get; }

    public int ShiftCount { get; }

    public int AwaitingApproval { get; }

    /// <summary>Shift length times approved (<c>ACTIVE</c>) sign-ups, summed. An assumption until <c>OI-37</c>.</summary>
    public double ApprovedHours { get; }

    public IReadOnlyList<string> Facts { get; }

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

    private static List<string> BuildFacts(DashboardResponse summary, List<PlacedShift> placed)
    {
        if (placed.Count == 0)
        {
            return ["No shifts have been created yet."];
        }

        var facts = new List<string>();
        var unfilled = placed.Where(x => x.Shift.Unfilled).ToList();
        if (unfilled.Count == 0)
        {
            facts.Add("Every shift is covered.");
        }
        else
        {
            var open = unfilled.Sum(x => x.Shift.Coverage.OpenCount);
            facts.Add($"{unfilled.Count} of {placed.Count} {Plural(placed.Count, "shift")} still need volunteers: {open} open {Plural(open, "spot")}.");
            var next = unfilled.OrderBy(x => x.Shift.StartsAt).First();
            // The time already ends with "a.m." or "p.m.", so no second period is added.
            facts.Add($"Next unfilled shift: {next.LocationName}, {DashboardView.When(next.Shift)}");
        }

        var lowest = summary.Locations
            .Where(x => x.Shifts.Count > 0 && x.Coverage.RequiredCount > 0)
            .Select((location, order) => (location, order, share: (double)location.Coverage.HeldCount / location.Coverage.RequiredCount))
            .OrderBy(x => x.share).ThenBy(x => x.order)
            .FirstOrDefault();
        if (lowest.location is { } weakest && unfilled.Count > 0)
        {
            var coverage = weakest.Coverage;
            facts.Add($"Lowest coverage: {weakest.Name}, {coverage.HeldCount} of {coverage.RequiredCount} {Plural(coverage.RequiredCount, "spot")} held ({Percent(coverage.HeldCount, coverage.RequiredCount)}%).");
        }

        var awaiting = summary.Locations.Sum(x => x.Coverage.PendingCount);
        if (awaiting > 0)
        {
            facts.Add($"{awaiting} {Plural(awaiting, "sign-up")} {(awaiting == 1 ? "is" : "are")} awaiting approval.");
        }

        return facts;
    }

    internal static int Percent(int part, int whole) => whole <= 0 ? 0 : Math.Min(100, part * 100 / whole);

    private static string Plural(int count, string word) => count == 1 ? word : word + "s";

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

/// <summary>Scheduled hours: approved sign-ups only, and including those awaiting approval.</summary>
public sealed record LocationVolunteerHours(string Location, double Approved, double IncludingAwaiting);
