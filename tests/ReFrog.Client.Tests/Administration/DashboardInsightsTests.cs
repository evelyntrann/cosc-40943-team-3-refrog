using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;

namespace ReFrog.Client.Tests.Administration;

// Issue #186: display-only views of the dashboard answer (UC-ADM-view-dashboard). The server decides which shift is
// unfilled; these only add up and reorder its figures, in America/Chicago days (architecture §8.2.2, §8.2.4).
// Locations and figures are sample data.
[TestClass]
public sealed class DashboardInsightsTests
{
    // Monday, May 3, 2027, 2:00 to 6:00 p.m. CDT (19:00 to 23:00 UTC).
    private static readonly DateTimeOffset MondayAfternoon = new(2027, 5, 3, 19, 0, 0, TimeSpan.Zero);

    // 6:00 to 8:00 p.m. CDT on Monday, May 3, which is already Tuesday in UTC.
    private static readonly DateTimeOffset MondayEvening = new(2027, 5, 3, 23, 0, 0, TimeSpan.Zero);

    // Tuesday, May 4, 2027, 2:00 to 6:00 p.m. CDT.
    private static readonly DateTimeOffset TuesdayAfternoon = new(2027, 5, 4, 19, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void DaysAreChicagoCalendarDaysAndEveryLocationGetsARow()
    {
        var insights = new DashboardInsights(new DashboardResponse(
        [
            Location("Site A", Shift(MondayAfternoon, 4, required: 2, active: 2, pending: 0), Shift(MondayEvening, 2, required: 1, active: 0, pending: 0)),
            Location("Site B", Shift(TuesdayAfternoon, 4, required: 4, active: 1, pending: 0)),
            Location("Site C"),
        ]));

        CollectionAssert.AreEqual(new List<DateOnly> { new(2027, 5, 3), new(2027, 5, 4) }, insights.Days.ToList(),
            "the 6 p.m. shift is May 3 in Chicago even though it starts on May 4 in UTC");
        Assert.AreEqual("Site A, Site B, Site C", string.Join(", ", insights.Rows.Select(x => x.Location)));
        Assert.AreEqual(new CoverageCell(2, 3, 2), insights.Rows[0].Cells[0], "a day's shifts are summed");
        Assert.IsNull(insights.Rows[0].Cells[1], "no shift that day");
        Assert.AreEqual(new CoverageCell(1, 4, 1), insights.Rows[1].Cells[1]);
        Assert.IsTrue(insights.Rows[2].Cells.All(x => x is null), "a location without shifts keeps its row");
    }

    [TestMethod]
    [DataRow(0, 4, 0, 1)]
    [DataRow(23, 100, 23, 1)]
    [DataRow(1, 4, 25, 2)]
    [DataRow(2, 4, 50, 3)]
    [DataRow(3, 4, 75, 4)]
    [DataRow(99, 100, 99, 4)]
    [DataRow(4, 4, 100, 5)]
    public void CellsShowTheShareHeldAndItsStep(int held, int required, int percent, int step)
    {
        var cell = new CoverageCell(held, required, 1);

        Assert.AreEqual(percent, cell.Percent);
        Assert.AreEqual(step, cell.Step);
    }

    [TestMethod]
    public void NeedsAttentionListsOnlyTheServersUnfilledShiftsSoonestFirst()
    {
        var later = Shift(TuesdayAfternoon, 4, required: 2, active: 0, pending: 0);
        var sooner = Shift(MondayAfternoon, 4, required: 2, active: 1, pending: 0);
        var covered = Shift(MondayEvening, 2, required: 1, active: 1, pending: 0);
        var insights = new DashboardInsights(new DashboardResponse(
        [
            Location("Site A", later),
            Location("Site B", sooner, covered),
        ]));

        Assert.AreEqual("Site B, Site A", string.Join(", ", insights.Attention.Select(x => x.Location)));
        Assert.AreEqual(sooner.ShiftId, insights.Attention[0].Shift.ShiftId);
        Assert.IsFalse(insights.Attention.Any(x => x.Shift.ShiftId == covered.ShiftId));
    }

    [TestMethod]
    public void HoursAreShiftLengthTimesSignUpsRankedByApprovedHours()
    {
        var insights = new DashboardInsights(new DashboardResponse(
        [
            Location("Site A", Shift(MondayAfternoon, 4, required: 3, active: 1, pending: 2)),
            Location("Site B", Shift(TuesdayAfternoon, 4, required: 2, active: 2, pending: 0), Shift(MondayEvening, 2, required: 1, active: 1, pending: 0)),
            Location("Site C"),
        ]));

        Assert.AreEqual("Site B, Site A", string.Join(", ", insights.Hours.Select(x => x.Location)), "most approved first; no row without shifts");
        Assert.AreEqual(new LocationVolunteerHours("Site B", 10, 10), insights.Hours[0], "4 h × 2 + 2 h × 1");
        Assert.AreEqual(new LocationVolunteerHours("Site A", 4, 12), insights.Hours[1], "4 h × 1 approved; × 3 with the 2 awaiting");
        Assert.AreEqual(14, insights.ApprovedHours);
        Assert.AreEqual(2, insights.AwaitingApproval);
    }

    [TestMethod]
    [DataRow(10.0, "10")]
    [DataRow(2.5, "2.5")]
    [DataRow(1.25, "1.3")]
    [DataRow(0.0, "0")]
    public void HoursShowAtMostOneDecimal(double hours, string expected)
    {
        Assert.AreEqual(expected, DashboardInsights.FormatHours(hours));
    }

    [TestMethod]
    public void FactsNameTheGapsTheNextUnfilledShiftTheWeakestLocationAndTheWaitingSignUps()
    {
        var insights = new DashboardInsights(new DashboardResponse(
        [
            Location("Site A", Shift(MondayAfternoon, 4, required: 4, active: 3, pending: 0)),
            Location("Site B", Shift(TuesdayAfternoon, 4, required: 4, active: 0, pending: 1), Shift(MondayEvening, 2, required: 1, active: 1, pending: 0)),
        ]));

        CollectionAssert.AreEqual(new List<string>
        {
            "2 of 3 shifts still need volunteers: 4 open spots.",
            "Next unfilled shift: Site A, Monday, May 3, 2027, 2:00 p.m. to 6:00 p.m.",
            "Lowest coverage: Site B, 2 of 5 spots held (40%).",
            "1 sign-up is awaiting approval.",
        }, insights.Facts.ToList());
    }

    [TestMethod]
    public void FactsSayWhenEverythingIsCoveredOrNothingIsScheduled()
    {
        var covered = new DashboardInsights(new DashboardResponse([Location("Site A", Shift(MondayAfternoon, 4, required: 1, active: 1, pending: 0))]));
        var empty = new DashboardInsights(new DashboardResponse([Location("Site A")]));

        CollectionAssert.AreEqual(new List<string> { "Every shift is covered." }, covered.Facts.ToList());
        CollectionAssert.AreEqual(new List<string> { "No shifts have been created yet." }, empty.Facts.ToList());
        Assert.IsEmpty(empty.Days);
        Assert.IsEmpty(empty.Hours);
    }

    private static DashboardLocation Location(string name, params DashboardShift[] shifts)
    {
        var required = shifts.Sum(x => x.Coverage.RequiredCount);
        var active = shifts.Sum(x => x.Coverage.ActiveCount);
        var pending = shifts.Sum(x => x.Coverage.PendingCount);
        var held = active + pending;
        return new DashboardLocation(Guid.NewGuid(), name, "OPEN", held > 0, shifts.Any(x => x.Unfilled),
            new DashboardCoverage(required, active, pending, held, Math.Max(0, required - held)), shifts);
    }

    // As the server builds them: held is approved plus awaiting, open is what is left, unfilled when any is left.
    private static DashboardShift Shift(DateTimeOffset starts, int hours, int required, int active, int pending)
    {
        var held = active + pending;
        var open = Math.Max(0, required - held);
        return new DashboardShift(Guid.NewGuid(), starts, starts.AddHours(hours), open > 0,
            new DashboardCoverage(required, active, pending, held, open));
    }
}
