-- DEMO DATA ONLY: for the December 2026 MVP demo on a local database. Never run against a real deployment.
--
-- Adds one ACTIVE move-out event and seven donation locations so UC-INF-view-event-info shows its main flow and
-- UC-ADM-manage-shifts and UC-ADM-view-dashboard have sites to schedule and cover. Only one event can be current
-- (IX_ReFrogEvents_CurrentEvent), so the "many" here are the event's locations, not events. The dates, the closing
-- time, and the five residence-hall sites and their days are samples, not confirmed event details: say so when
-- presenting. Each site's address is only "TCU campus, Fort Worth, TX", and its map link is a Google Maps search
-- for the building's name, so no street address or coordinates are invented. Facts taken from the requirements:
--   - the event runs Monday through Saturday of finals week, starting around 2 p.m. (vision-and-scope.md)
--   - ReFrog ran seven donation locations in its last event (vision-and-scope.md)
--   - King Family Commons is open Monday to Saturday; Greek Village Monday and Tuesday only (INF.md, 2026-10-02)
--   - what ReFrog collects and who may shop (vision-and-scope.md)
-- Per-location volunteer counts are not seeded: the administrator sets them on /admin/shifts during the demo.
--
-- Safe to run again: each row is added only if it is missing, and the event's hours and overview text and the
-- sites' addresses and map links are refreshed to the values below (statuses are left as they are). It refuses if
-- another current event exists.
--
-- Run from the repository root, with SA_PASSWORD set to the local container's password:
--   docker exec -i refrog-sql /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "$SA_PASSWORD" -C -d ReFrogDev -b < scripts/demo-seed.sql

SET NOCOUNT ON;
SET XACT_ABORT ON;
-- sqlcmd turns this off by default; the current-event index on a computed column needs it on.
SET QUOTED_IDENTIFIER ON;

DECLARE @EventId uniqueidentifier = 'DE400000-0000-0000-0000-000000000001';
DECLARE @DailyHours nvarchar(500) =
    N'2:00 p.m. to 6:00 p.m., Monday through Saturday. Open days differ by location.';
DECLARE @Overview nvarchar(4000) =
    N'During finals week, ReFrog collects usable items TCU students do not want to keep or cannot take home, '
    + N'such as furniture, appliances, clothing, linens, and household goods, so people can use them instead of '
    + N'sending them to the landfill. TCU students, faculty, staff, and volunteers can take donated items at no charge.';

IF EXISTS (SELECT 1 FROM info.ReFrogEvents WHERE Status IN ('PLANNED', 'ACTIVE') AND Id <> @EventId)
BEGIN
    RAISERROR('Another current event already exists; demo data not added.', 16, 1);
    RETURN;
END;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM info.ReFrogEvents WHERE Id = @EventId)
    INSERT INTO info.ReFrogEvents
        (Id, EventYear, StartDate, EndDate, DailyOperatingHoursDescription, CampusOverview, OverallInfographicUrl, Status)
    VALUES
        (@EventId, 2027, '2027-05-03', '2027-05-08', @DailyHours, @Overview, NULL, 'ACTIVE');
ELSE
    UPDATE info.ReFrogEvents
    SET DailyOperatingHoursDescription = @DailyHours, CampusOverview = @Overview
    WHERE Id = @EventId;

-- Each site with the days it is open, 2:00 p.m. to 6:00 p.m. on each of those days.
DECLARE @AllWeek varchar(100) = 'MONDAY,TUESDAY,WEDNESDAY,THURSDAY,FRIDAY,SATURDAY';
DECLARE @Locations TABLE (Id uniqueidentifier PRIMARY KEY, Name nvarchar(200), OpenDays varchar(100));
INSERT INTO @Locations (Id, Name, OpenDays) VALUES
    ('DE400000-0000-0000-0000-000000000101', N'King Family Commons', @AllWeek),
    ('DE400000-0000-0000-0000-000000000102', N'Greek Village', 'MONDAY,TUESDAY'),
    ('DE400000-0000-0000-0000-000000000103', N'Clark Hall', @AllWeek),
    ('DE400000-0000-0000-0000-000000000104', N'Colby Hall', @AllWeek),
    ('DE400000-0000-0000-0000-000000000105', N'Foster Hall', @AllWeek),
    ('DE400000-0000-0000-0000-000000000106', N'Milton Daniel Hall', @AllWeek),
    ('DE400000-0000-0000-0000-000000000107', N'Moncrief Hall', @AllWeek);

DECLARE @CampusAddress nvarchar(500) = N'TCU campus, Fort Worth, TX';

INSERT INTO info.DonationLocations (Id, EventId, Name, Address, Status)
SELECT l.Id, @EventId, l.Name, @CampusAddress, 'OPEN'
FROM @Locations l
WHERE NOT EXISTS (SELECT 1 FROM info.DonationLocations x WHERE x.Id = l.Id);

-- "Open in Maps" searches for the building by name (the app accepts an https map pin when a site has no coordinates).
UPDATE x
SET Address = @CampusAddress,
    MapPinUrl = N'https://www.google.com/maps/search/?api=1&query='
        + REPLACE(REPLACE(l.Name + N', TCU, Fort Worth, TX', N',', N'%2C'), N' ', N'+')
FROM info.DonationLocations x
JOIN @Locations l ON l.Id = x.Id;

INSERT INTO info.LocationSchedules (Id, LocationId, DayOfWeek, OpenTime, CloseTime)
SELECT NEWID(), l.Id, d.value, '14:00', '18:00'
FROM @Locations l
CROSS APPLY STRING_SPLIT(l.OpenDays, ',') d
WHERE NOT EXISTS (SELECT 1 FROM info.LocationSchedules x WHERE x.LocationId = l.Id AND x.DayOfWeek = d.value);

COMMIT TRANSACTION;

SELECT 'Demo event: ' + Status + ', ' + CONVERT(varchar(10), StartDate, 23) + ' to ' + CONVERT(varchar(10), EndDate, 23)
FROM info.ReFrogEvents WHERE Id = @EventId;
SELECT 'Location: ' + l.Name + ' (' + CAST(COUNT(s.Id) AS varchar(2)) + ' open days)'
FROM info.DonationLocations l LEFT JOIN info.LocationSchedules s ON s.LocationId = l.Id
WHERE l.EventId = @EventId GROUP BY l.Name ORDER BY l.Name;
