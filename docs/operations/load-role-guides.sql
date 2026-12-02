-- UC-INF-view-role-guides, docs/design/INF.md; owner-approved default for OI-36.
-- Source: https://www.tcusustainability.com/refrog-move-out (checked 2026-12-01).
-- Run after INF migrations, with sqlcmd variable EventId set to the reviewed event GUID.
SET XACT_ABORT ON;
DECLARE @EventId uniqueidentifier = TRY_CONVERT(uniqueidentifier, '$(EventId)');
IF @EventId IS NULL THROW 50001, 'Supply a valid EventId.', 1;
BEGIN TRANSACTION;
IF NOT EXISTS (SELECT 1 FROM info.ReFrogEvents WITH (UPDLOCK, HOLDLOCK) WHERE Id = @EventId)
BEGIN
    ROLLBACK;
    THROW 50002, 'The selected event does not exist.', 1;
END;

INSERT INTO info.EventGuidelines
    (Id, EventId, TargetRole, Title, SummaryText, DetailedStepsJson, RulesSummary, FaqsJson)
SELECT NEWID(), @EventId, content.TargetRole, content.Title, content.SummaryText,
    content.DetailedStepsJson, content.RulesSummary, content.FaqsJson
FROM (VALUES
    (N'DONOR', N'For Donors', N'Give usable move-out items another home through ReFrog.',
     N'[{"title":"Choose your items","body":"Bring items in good condition: office, school and art supplies; clean, gently used clothing, shoes and accessories; clean sheets and towels; desk and floor lamps; dishes, cutlery, cookware and storage containers; unopened nonperishable food and hygiene products; desk chairs; nonfragile decorations; games; electronics (working or not); headboards; mattress toppers and pillows."},{"title":"Check what cannot be donated","body":"Leave out opened food, hygiene or cleaning products; broken or fragile items; items missing parts or pairs; used underwear and socks; and mattresses. The website explicitly accepts electronics whether working or not."},{"title":"Find a location and record your donation","body":"Check the locations page for event sites and hours. Record the receiving location and item count. You do not need to sign in; category selection is optional."}]',
     N'Donation records need a receiving location and a non-negative whole-number item count. A volunteer may record a donation on your behalf.',
     N'[{"question":"Do I need an account to donate?","answer":"No. You can record a donation without signing in."},{"question":"Where can I ask about an item?","answer":"Contact ReFrog@tcu.edu."}]'),
    (N'SHOPPER', N'For Shoppers', N'ReFrog makes donated items available without charge.',
     N'[{"title":"Establish shopping eligibility","body":"Sign in with verified TCU email or a current administrator-approved volunteer role. TCU email verification uses a one-time code for an exact tcu.edu address. Account restrictions take precedence over either eligibility path."},{"title":"Find a location","body":"Check the locations page for the active event sites and their hours."},{"title":"Record your visit","body":"Record the shopping location and number of items taken for your visit."}]',
     N'Shopping is free. TCU students, faculty, staff and approved volunteers are eligible under the app rules. A visual ID check does not grant app shopping access.',
     N'[{"question":"Does shopping cost anything?","answer":"No. ReFrog items are free."},{"question":"Can an approved volunteer shop without verified TCU email?","answer":"Yes, with a current approved volunteer role and no account restriction."}]'),
    (N'VOLUNTEER', N'For Volunteers', N'Help ReFrog keep usable items in circulation.',
     N'[{"title":"Arrange volunteer access","body":"Volunteer access requires administrator approval. A request alone does not grant the volunteer role, and role approval is separate from shift assignment."},{"title":"Check your assignment","body":"Work the location and shift assigned to you. Use the volunteer schedule to check your shift details."},{"title":"Ask a question","body":"For volunteer inquiries or general questions, contact ReFrog@tcu.edu."}]',
     N'Volunteer roles apply to an annual event and require approval again for a new event. A current approved volunteer role can establish shopping eligibility, subject to account restrictions.',
     N'[{"question":"Does requesting access make me an approved volunteer?","answer":"No. An administrator must approve volunteer access."},{"question":"Who can answer volunteer questions?","answer":"Contact ReFrog@tcu.edu."}]')
) AS content(TargetRole, Title, SummaryText, DetailedStepsJson, RulesSummary, FaqsJson)
WHERE NOT EXISTS (
    SELECT 1 FROM info.EventGuidelines existing WITH (UPDLOCK, HOLDLOCK)
    WHERE existing.EventId = @EventId AND existing.TargetRole = content.TargetRole
);
COMMIT;
