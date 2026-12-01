using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;

namespace ReFrog.Client.Tests.Administration;

// The shift page's one-line hours summary (UC-ADM-manage-shifts step 2 shows each location's operating hours,
// BR-event-schedule; 12-hour display, architecture §8.2.2). Hours are sample data.
[TestClass]
public sealed class OpeningHoursTextTests
{
    private static readonly TimeOnly Two = new(14, 0);
    private static readonly TimeOnly Six = new(18, 0);

    [TestMethod]
    public void ConsecutiveDaysWithTheSameHoursAreGrouped()
    {
        var week = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday }
            .Select(day => new LocationHours(day, Two, Six)).ToList();

        Assert.AreEqual("Monday–Saturday 2:00 p.m. to 6:00 p.m.", OpeningHoursText.Describe(week));
    }

    [TestMethod]
    public void UnorderedInputIsGroupedInWeekdayOrder()
    {
        List<LocationHours> hours = [new(DayOfWeek.Tuesday, Two, Six), new(DayOfWeek.Monday, Two, Six)];

        Assert.AreEqual("Monday–Tuesday 2:00 p.m. to 6:00 p.m.", OpeningHoursText.Describe(hours));
    }

    [TestMethod]
    public void DaysWithDifferentHoursStaySeparate()
    {
        List<LocationHours> hours =
        [
            new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0)),
            new(DayOfWeek.Tuesday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
        ];

        Assert.AreEqual("Monday 9:00 a.m. to 5:00 p.m.; Tuesday 9:00 a.m. to 12:00 p.m.", OpeningHoursText.Describe(hours));
    }

    [TestMethod]
    public void AGapInTheWeekStartsANewGroup()
    {
        List<LocationHours> hours =
        [
            new(DayOfWeek.Monday, Two, Six),
            new(DayOfWeek.Tuesday, Two, Six),
            new(DayOfWeek.Thursday, Two, Six),
        ];

        Assert.AreEqual("Monday–Tuesday 2:00 p.m. to 6:00 p.m.; Thursday 2:00 p.m. to 6:00 p.m.", OpeningHoursText.Describe(hours));
    }

    [TestMethod]
    public void TwoPeriodsOnOneDayAreBothShown()
    {
        List<LocationHours> hours =
        [
            new(DayOfWeek.Monday, new TimeOnly(13, 0), new TimeOnly(17, 0)),
            new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
        ];

        Assert.AreEqual("Monday 9:00 a.m. to 12:00 p.m.; Monday 1:00 p.m. to 5:00 p.m.", OpeningHoursText.Describe(hours));
    }

    [TestMethod]
    public void NoHoursSaysSo()
    {
        Assert.AreEqual("No operating hours set.", OpeningHoursText.Describe([]));
    }
}
