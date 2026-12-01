using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using AngleSharp.Dom;
using Bunit;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Administration;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;
using ReFrog.Contracts.Volunteer;

namespace ReFrog.Client.Tests.Administration;

// The rendered admin shift page for UC-ADM-manage-shifts. Client halves of the ADM.md Tests rows "main", "2a",
// "4a", "4b", "duplicate submission", "no current event", "Location default count", "6a", "6a1 affected
// volunteers", "6a count change on a held shift", "6a shift with no held volunteers", and "Time-zone boundary";
// with ADM.md "As built (#111)", "Settled for extension 6a (#134)", FR-SAVE-confirmed-success, and
// architecture §8.2.1, §8.2.2, §8.2.5. 6a2 is not built (OI-34).
[TestClass]
public sealed class ShiftAdminPageTests
{
    private const string Version = "00000000000007D0";
    private const string SavedVersion = "00000000000007D1";
    private const string AffectedVersion = "9F3C";
    private const string Confirmed = "open for sign-up";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid Commons = Guid.NewGuid();
    private static readonly Guid Library = Guid.NewGuid();

    // Monday, May 3, 2027, 2:00 to 6:00 p.m. CDT; two volunteers hold it.
    private static readonly ManagedShift Held = new(Guid.NewGuid(), Commons, "King Family Commons",
        new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero), 3, 2, Version);

    // Tuesday, May 4, 2027, 9:00 a.m. to 12:00 p.m. CDT; nobody has signed up.
    private static readonly ManagedShift Unheld = new(Guid.NewGuid(), Library, "Mary Couts Burnett Library",
        new DateTimeOffset(2027, 5, 4, 14, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 5, 4, 17, 0, 0, TimeSpan.Zero), 2, 0, Version);

    private static readonly ShiftImpactResponse Allowed = new(Held.ShiftId, Version, 2,
        [
            new AffectedVolunteer("ana.volunteer@example.org", AssignmentStatus.Active),
            new AffectedVolunteer("ben.volunteer@example.org", AssignmentStatus.Pending),
        ],
        true, null, AffectedVersion);

    private static readonly ShiftResponse Created = new(Guid.NewGuid(), Commons,
        new DateTimeOffset(2027, 5, 3, 19, 0, 0, TimeSpan.Zero), new DateTimeOffset(2027, 5, 3, 23, 0, 0, TimeSpan.Zero), 3);

    // Main, step 2.
    [TestMethod]
    public void LoadedOptionsShowEachLocationWithItsHoursAndDefaultCount()
    {
        using var context = new BunitContext();
        var cut = Render(context, new ScriptedServer());
        cut.WaitForAssertion(() => cut.Find($"#default-{Commons}"));

        StringAssert.Contains(Text(LocationItem(cut, "King Family Commons")), "Monday 2:00 p.m. to 8:00 p.m.");
        Assert.AreEqual("3", cut.Find($"#default-{Commons}").GetAttribute("value"));
        StringAssert.Contains(Text(LocationItem(cut, "Mary Couts Burnett Library")),
            "Monday 9:00 a.m. to 5:00 p.m.; Tuesday 9:00 a.m. to 12:00 p.m.");
        Assert.AreEqual("2", cut.Find($"#default-{Library}").GetAttribute("value"));

        var choices = cut.FindAll("#shift-location option").Select(Text).ToList();
        CollectionAssert.Contains(choices, "King Family Commons");
        CollectionAssert.Contains(choices, "Mary Couts Burnett Library");
        foreach (var field in (string[])["shift-location", "shift-date", "shift-start", "shift-end", "shift-count"])
        {
            Assert.HasCount(1, cut.FindAll($"label[for={field}]"), $"the page asks for {field}");
        }
    }

    // Main, step 5, and FR-SAVE-confirmed-success; ADM.md key decision 13 (one requestId per form fill).
    [TestMethod]
    public async Task CreatedShiftIsConfirmedAsOpenForSignupOnlyAfterTheServerAnswers()
    {
        var gate = new Gate();
        var server = new ScriptedServer()
            .Reply(ScriptedServer.Create, HttpStatusCode.Created, ApiResponse.Success(Created), gate)
            .Reply(ScriptedServer.Create, HttpStatusCode.Created, ApiResponse.Success(Created with { ShiftId = Guid.NewGuid() }));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await FillCreateFormAsync(cut);

        var submitted = SubmitCreateAsync(cut);
        await gate.Arrived.WaitAsync(Timeout);

        cut.WaitForAssertion(() =>
        {
            Assert.AreEqual("Creating…", Text(SubmitButton(cut)));
            Assert.IsTrue(SubmitButton(cut).HasAttribute("disabled"), "no second submit while the first is unanswered");
            Assert.DoesNotContain(Confirmed, cut.Markup, "no confirmation before the server answers");
        });

        gate.Release();
        await submitted;

        Assert.AreEqual("Shift created and open for sign-up: King Family Commons, Monday, May 3, 2027, 2:00 p.m. to 6:00 p.m., 3 volunteers.",
            Text(CreateStatus(cut)));
        var sent = server.Creates.Single();
        Assert.AreEqual(new CreateShiftRequest(sent.RequestId, Commons, "2027-05-03", "14:00", "18:00", null), sent);
        Assert.AreEqual("token-1", server.WriteTokens.Single());

        await EnterAsync(cut, "#shift-start", "15:00");
        await EnterAsync(cut, "#shift-end", "19:00");
        await SubmitCreateAsync(cut);

        Assert.HasCount(2, server.Creates);
        Assert.AreNotEqual(server.Creates[0].RequestId, server.Creates[1].RequestId, "a new form fill is a new request");
    }

    // 2a, 2a1.
    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized, "AUTHENTICATION_REQUIRED", "Sign in to continue.")]
    [DataRow(HttpStatusCode.Forbidden, "ADMINISTRATOR_REQUIRED", "Only ReFrog administrators can do this.")]
    public void ARefusedCallerSeesTheServersMessageAndNoShiftControls(HttpStatusCode status, string code, string message)
    {
        var server = new ScriptedServer().Fail(ScriptedServer.Options, status, code, message);
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual(message, Text(cut.Find("[role=alert]"))));
        AssertNoShiftControls(cut, server);
    }

    // ADM.md "no current event" (client half) and §8.2.1: options that cannot be served are not shown as an empty event.
    [TestMethod]
    [DataRow(HttpStatusCode.Conflict, "NO_CURRENT_EVENT", "There is no planned or active event to add shifts to.")]
    [DataRow(HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "Shift setup is temporarily unavailable. Try again.")]
    [DataRow((HttpStatusCode)0, null, "Shift setup is temporarily unavailable. Try again.")]
    public void OptionsThatCannotBeServedShowWhyAndOfferNoShiftControls(HttpStatusCode status, string? code, string message)
    {
        var server = new ScriptedServer();
        if (code is null)
        {
            server.Drop(ScriptedServer.Options);
        }
        else
        {
            server.Fail(ScriptedServer.Options, status, code, message);
        }

        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => Assert.AreEqual(message, Text(cut.Find("[role=alert]"))));
        AssertNoShiftControls(cut, server);
    }

    // 4a, 4a1, and §8.2.5.
    [TestMethod]
    public async Task RefusedDetailsShowEachMessageBesideItsFieldAndKeepEverythingEntered()
    {
        const string StartMessage = "King Family Commons is open 2:00 p.m. to 8:00 p.m. on Mondays.";
        const string CountMessage = "Enter a number of volunteers greater than zero.";
        var server = new ScriptedServer().Fail(ScriptedServer.Create, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED",
            "Check the highlighted fields.", new Dictionary<string, string> { ["startTime"] = StartMessage, ["requiredCount"] = CountMessage });
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await FillCreateFormAsync(cut, start: "13:00", count: "0");

        await SubmitCreateAsync(cut);

        Assert.AreEqual(StartMessage, FieldMessage(cut, "shift-start"));
        Assert.AreEqual(CountMessage, FieldMessage(cut, "shift-count"));
        Assert.IsNull(FieldMessage(cut, "shift-location"));
        Assert.IsNull(FieldMessage(cut, "shift-date"));
        Assert.IsNull(FieldMessage(cut, "shift-end"));

        Assert.AreEqual(Commons.ToString(), cut.Find("#shift-location").GetAttribute("value"));
        Assert.AreEqual("2027-05-03", cut.Find("#shift-date").GetAttribute("value"));
        Assert.AreEqual("13:00", cut.Find("#shift-start").GetAttribute("value"));
        Assert.AreEqual("18:00", cut.Find("#shift-end").GetAttribute("value"));
        Assert.AreEqual("0", cut.Find("#shift-count").GetAttribute("value"));
        Assert.DoesNotContain(Confirmed, cut.Markup);
        Assert.AreEqual(0, server.Creates.Single().RequiredCount, "the server decides, not the page");
    }

    // 4b, 4b1, 4b2: the server said nothing was stored.
    [TestMethod]
    public async Task ANotRecordedReplySaysTheShiftWasNotCreatedAndTheRetryReusesTheRequest()
    {
        var server = new ScriptedServer()
            .Fail(ScriptedServer.Create, HttpStatusCode.ServiceUnavailable, "NOT_RECORDED", "The change was not saved. Try again.")
            .Reply(ScriptedServer.Create, HttpStatusCode.Created, ApiResponse.Success(Created));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await FillCreateFormAsync(cut);

        await SubmitCreateAsync(cut);

        Assert.AreEqual("The shift was not created. Try again.", Text(CreateAlert(cut)));
        Assert.DoesNotContain(Confirmed, cut.Markup);
        AssertCreateFormKept(cut);

        await SubmitCreateAsync(cut);

        StringAssert.Contains(Text(CreateStatus(cut)), Confirmed);
        Assert.HasCount(2, server.Creates);
        Assert.AreEqual(server.Creates[0], server.Creates[1], "the retry sends the same requestId and details");
    }

    // 4b with a lost response: ADM.md "As built (#111)" says unconfirmed, not "not created"; §8.2.1.
    [TestMethod]
    public async Task ADroppedResponseIsReportedAsUnconfirmedAndTheRetryReusesTheRequest()
    {
        var server = new ScriptedServer()
            .Drop(ScriptedServer.Create)
            .Reply(ScriptedServer.Create, HttpStatusCode.Created, ApiResponse.Success(Created));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await FillCreateFormAsync(cut);

        await SubmitCreateAsync(cut);

        StringAssert.Contains(Text(CreateAlert(cut)), "could not confirm whether the shift was created");
        Assert.DoesNotContain("was not created", cut.Markup, "the request may have reached the server");
        Assert.DoesNotContain(Confirmed, cut.Markup);
        AssertCreateFormKept(cut);

        await SubmitCreateAsync(cut);

        StringAssert.Contains(Text(CreateStatus(cut)), Confirmed);
        Assert.HasCount(2, server.Creates);
        Assert.AreEqual(server.Creates[0], server.Creates[1], "the retry sends the same requestId and details");
    }

    // 4b, 4b1, 4b2 with no antiforgery token: nothing was sent, so ADM.md "As built (#111)" says "not created", and
    // the retry creates the shift once.
    [TestMethod]
    [DataRow(false, DisplayName = "token request refused")]
    [DataRow(true, DisplayName = "token request dropped")]
    public async Task AFailedTokenRequestSaysTheShiftWasNotCreatedAndSendsNothing(bool dropped)
    {
        var server = new ScriptedServer()
            .Reply(ScriptedServer.Create, HttpStatusCode.Created, ApiResponse.Success(Created));
        _ = dropped
            ? server.Drop(ScriptedServer.Token)
            : server.Fail(ScriptedServer.Token, HttpStatusCode.ServiceUnavailable, "UNAVAILABLE", "Try again.");
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await FillCreateFormAsync(cut);

        await SubmitCreateAsync(cut);

        Assert.AreEqual("The shift was not created. Try again.", Text(CreateAlert(cut)));
        Assert.IsEmpty(server.Creates, "nothing is sent without a token");
        Assert.DoesNotContain(Confirmed, cut.Markup);
        AssertCreateFormKept(cut);

        await SubmitCreateAsync(cut);

        StringAssert.Contains(Text(CreateStatus(cut)), Confirmed);
        Assert.HasCount(1, server.Creates);
    }

    // ADM.md "Location default count" with no antiforgery token: nothing was sent, so the save says not saved.
    [TestMethod]
    public async Task AFailedTokenRequestSaysTheDefaultWasNotSavedAndSendsNothing()
    {
        var server = new ScriptedServer().Drop(ScriptedServer.Token);
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        await EnterAsync(cut, $"#default-{Commons}", "4");
        await PressAsync(ButtonIn(LocationItem(cut, "King Family Commons"), "Save"));

        Assert.AreEqual("The change was not saved. Try again.",
            Text(LocationItem(cut, "King Family Commons").QuerySelector(".field-error")!));
        Assert.IsEmpty(server.StaffingWrites, "nothing is sent without a token");
        Assert.AreEqual("4", cut.Find($"#default-{Commons}").GetAttribute("value"));
    }

    // ADM.md "Location default count" (client half): saved only on the server's answer; a refusal names the field.
    [TestMethod]
    public async Task SavingALocationDefaultConfirmsItAndARefusalIsShownBesideThatLocation()
    {
        var route = ScriptedServer.Staffing(EventId, Commons);
        var server = new ScriptedServer()
            .Reply(route, HttpStatusCode.OK, ApiResponse.Success(new LocationStaffingResponse(EventId, Commons, 4)))
            .Fail(route, HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED", "Check the highlighted fields.",
                new Dictionary<string, string> { ["defaultRequiredCount"] = "Enter a number of volunteers greater than zero." });
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        await EnterAsync(cut, $"#default-{Commons}", "4");
        await PressAsync(ButtonIn(LocationItem(cut, "King Family Commons"), "Save"));

        Assert.AreEqual("Saved.", Text(LocationItem(cut, "King Family Commons").QuerySelector("[role=status]")!));
        Assert.AreEqual(new SetLocationStaffingRequest(4), server.StaffingWrites.Single());
        Assert.IsNull(LocationItem(cut, "Mary Couts Burnett Library").QuerySelector("[role=status]"));

        await EnterAsync(cut, $"#default-{Commons}", "0");
        await PressAsync(ButtonIn(LocationItem(cut, "King Family Commons"), "Save"));

        Assert.AreEqual("Enter a number of volunteers greater than zero.",
            Text(LocationItem(cut, "King Family Commons").QuerySelector(".field-error")!));
        Assert.AreEqual("0", cut.Find($"#default-{Commons}").GetAttribute("value"));
        Assert.IsNull(LocationItem(cut, "King Family Commons").QuerySelector("[role=status]"), "no stale Saved.");
        Assert.IsNull(LocationItem(cut, "Mary Couts Burnett Library").QuerySelector(".field-error"));
    }

    // 6a, 6a1: the affected volunteers are on screen before any confirm control exists; ADM.md "6a1 affected volunteers".
    [TestMethod]
    public async Task ReviewingAChangeShowsTheAffectedVolunteersBeforeAnyConfirm()
    {
        var gate = new Gate();
        var server = new ScriptedServer().Reply(ScriptedServer.Impact(Held.ShiftId), HttpStatusCode.OK, ApiResponse.Success(Allowed), gate);
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        await PressAsync(ButtonIn(ListedShift(cut, "King Family Commons"), "Edit"));

        Assert.AreEqual("2027-05-03", cut.Find("#change-date").GetAttribute("value"), "Chicago date");
        Assert.AreEqual("14:00", cut.Find("#change-start").GetAttribute("value"), "Chicago time");
        Assert.AreEqual("18:00", cut.Find("#change-end").GetAttribute("value"));
        Assert.AreEqual("3", cut.Find("#change-count").GetAttribute("value"));
        Assert.IsEmpty(ButtonsNamed(cut, "Confirm change"), "nothing can be confirmed before a review");

        await EnterAsync(cut, "#change-count", "4");
        var reviewed = PressAsync(ButtonIn(cut.Find(".change-panel"), "Review change"));
        await gate.Arrived.WaitAsync(Timeout);

        cut.WaitForAssertion(() =>
        {
            Assert.HasCount(1, ButtonsNamed(cut, "Checking…"));
            Assert.IsEmpty(ButtonsNamed(cut, "Confirm change"), "nothing can be confirmed while the review is unanswered");
        });

        gate.Release();
        await reviewed;

        var affected = cut.FindAll(".change-panel ul.affected li").Select(Text).ToList();
        Assert.HasCount(2, affected);
        StringAssert.Contains(affected[0], "ana.volunteer@example.org");
        StringAssert.Contains(affected[0], "Approved");
        StringAssert.Contains(affected[1], "ben.volunteer@example.org");
        StringAssert.Contains(affected[1], "Pending approval");
        Assert.IsFalse(ButtonsNamed(cut, "Confirm change").Single().HasAttribute("disabled"));

        var query = server.ImpactQueries.Single();
        StringAssert.Contains(query, "action=edit");
        StringAssert.Contains(query, $"expectedVersion={Version}");
        StringAssert.Contains(query, "requiredCount=4");
        Assert.IsEmpty(server.WriteTokens, "a review stores nothing");

        await EnterAsync(cut, "#change-count", "5");

        Assert.IsEmpty(ButtonsNamed(cut, "Confirm change"), "a changed detail needs a new review");
        Assert.IsEmpty(cut.FindAll(".change-panel ul.affected"));
    }

    // 6a, 6a1: ADM.md "What a change may do" refusals are shown with the volunteers, and nothing can be confirmed.
    [TestMethod]
    [DataRow("ASSIGNED_SHIFT_CHANGE_UNRESOLVED", "#change-date", "2027-05-04", "cannot be moved or removed yet")]
    [DataRow("CAPACITY_BELOW_HELD", "#change-count", "1", "Enter at least 2.")]
    public async Task ARefusedReviewShowsTheVolunteersAndTheReasonAndOffersNoConfirm(string refusal, string input, string value, string reason)
    {
        var server = new ScriptedServer().Reply(ScriptedServer.Impact(Held.ShiftId), HttpStatusCode.OK,
            ApiResponse.Success(Allowed with { Permitted = false, RefusalCode = refusal }));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await PressAsync(ButtonIn(ListedShift(cut, "King Family Commons"), "Edit"));
        await EnterAsync(cut, input, value);

        await PressAsync(ButtonIn(cut.Find(".change-panel"), "Review change"));

        StringAssert.Contains(Text(cut.Find(".change-panel .form-alert")), reason);
        Assert.HasCount(2, cut.FindAll(".change-panel ul.affected li"));
        Assert.IsEmpty(ButtonsNamed(cut, "Confirm change"));
        Assert.IsEmpty(server.WriteTokens);
    }

    // 6a, 6a1: ADM.md "6a" row (removal of a held shift is previewed and refused).
    [TestMethod]
    public async Task RemovingAShiftWithVolunteersShowsThemAndOffersNoConfirm()
    {
        var server = new ScriptedServer().Reply(ScriptedServer.Impact(Held.ShiftId), HttpStatusCode.OK,
            ApiResponse.Success(Allowed with { Permitted = false, RefusalCode = "ASSIGNED_SHIFT_CHANGE_UNRESOLVED" }));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        await PressAsync(ButtonIn(ListedShift(cut, "King Family Commons"), "Remove"));

        var affected = Text(cut.Find(".change-panel ul.affected"));
        StringAssert.Contains(affected, "ana.volunteer@example.org");
        StringAssert.Contains(affected, "ben.volunteer@example.org");
        StringAssert.Contains(Text(cut.Find(".change-panel .form-alert")), "cannot be moved or removed yet");
        Assert.IsEmpty(ButtonsNamed(cut, "Confirm removal"));
        StringAssert.Contains(server.ImpactQueries.Single(), "action=remove");
        Assert.IsEmpty(server.WriteTokens);
    }

    // 6a: ADM.md "6a count change on a held shift" (client half) and FR-SAVE-confirmed-success.
    [TestMethod]
    public async Task ConfirmingAPermittedChangeSendsTheReviewedVersionAndReloadsTheList()
    {
        var gate = new Gate();
        var saved = Held with { RequiredCount = 4, Version = SavedVersion };
        var server = new ScriptedServer()
            .Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([Held])))
            .Reply(ScriptedServer.Impact(Held.ShiftId), HttpStatusCode.OK, ApiResponse.Success(Allowed))
            .Reply(ScriptedServer.Patch(Held.ShiftId), HttpStatusCode.OK, ApiResponse.Success(saved), gate)
            .Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([saved])));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await PressAsync(ButtonIn(ListedShift(cut, "King Family Commons"), "Edit"));
        await EnterAsync(cut, "#change-count", "4");
        await PressAsync(ButtonIn(cut.Find(".change-panel"), "Review change"));

        var confirmed = PressAsync(ButtonsNamed(cut, "Confirm change").Single());
        await gate.Arrived.WaitAsync(Timeout);

        cut.WaitForAssertion(() => Assert.DoesNotContain("Shift saved.", cut.Markup, "no confirmation before the server answers"));

        gate.Release();
        await confirmed;

        Assert.AreEqual("Shift saved.", Text(cut.Find("section[aria-labelledby=shifts-heading] p[role=status]")));
        Assert.AreEqual(new ChangeShiftRequest(Version, Commons, "2027-05-03", "14:00", "18:00", 4, AffectedVersion),
            server.Patches.Single());
        Assert.AreEqual("token-1", server.WriteTokens.Single());
        Assert.AreEqual(2, server.ListReads, "the list is read again after the change");
        StringAssert.Contains(Text(ListedShift(cut, "King Family Commons")), "2 of 4 volunteers signed up");
        Assert.IsEmpty(cut.FindAll(".change-panel"));
    }

    // 6a: ADM.md "6a shift with no held volunteers" (client half).
    [TestMethod]
    public async Task RemovingAShiftWithNoVolunteersSaysSoAndDeletesWithTheVersion()
    {
        var server = new ScriptedServer()
            .Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([Unheld])))
            .Reply(ScriptedServer.Impact(Unheld.ShiftId), HttpStatusCode.OK, ApiResponse.Success(
                new ShiftImpactResponse(Unheld.ShiftId, Version, 0, [], true, null, AffectedVersion)))
            .Reply(ScriptedServer.Delete(Unheld.ShiftId), HttpStatusCode.OK, ApiResponse.Success(new ShiftRemovedResponse(Unheld.ShiftId)))
            .Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([])));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        await PressAsync(ButtonIn(ListedShift(cut, "Mary Couts Burnett Library"), "Remove"));

        StringAssert.Contains(Text(cut.Find(".change-panel")), "No volunteers are signed up for this shift.");
        Assert.IsEmpty(server.WriteTokens);

        await PressAsync(ButtonsNamed(cut, "Confirm removal").Single());

        Assert.AreEqual("Shift removed.", Text(cut.Find("section[aria-labelledby=shifts-heading] p[role=status]")));
        Assert.AreEqual($"?expectedVersion={Version}", server.DeleteQueries.Single());
        StringAssert.Contains(Text(cut.Find("section[aria-labelledby=shifts-heading]")), "No shifts have been created yet.");
    }

    // 6a: ADM.md "Settled for extension 6a (#134)": a lost response is unconfirmed and the list is read again; §8.2.1.
    [TestMethod]
    public async Task ALostChangeResponseIsReportedAsUnconfirmedAndTheListIsReadAgain()
    {
        var server = new ScriptedServer()
            .Reply(ScriptedServer.Impact(Held.ShiftId), HttpStatusCode.OK, ApiResponse.Success(Allowed))
            .Drop(ScriptedServer.Patch(Held.ShiftId));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);
        await PressAsync(ButtonIn(ListedShift(cut, "King Family Commons"), "Edit"));
        await EnterAsync(cut, "#change-count", "4");
        await PressAsync(ButtonIn(cut.Find(".change-panel"), "Review change"));

        await PressAsync(ButtonsNamed(cut, "Confirm change").Single());

        StringAssert.Contains(Text(cut.Find("section[aria-labelledby=shifts-heading] .form-alert")),
            "could not confirm whether this change was saved");
        Assert.DoesNotContain("Shift saved.", cut.Markup);
        Assert.AreEqual(2, server.ListReads);
    }

    // §8.2.2 and ADM.md "Time-zone boundary" (display half): one daylight-time and one standard-time shift.
    [TestMethod]
    [DataRow("2027-05-03T19:00:00Z", "2027-05-03T23:00:00Z", "Monday, May 3, 2027, 2:00 p.m. to 6:00 p.m.")]
    [DataRow("2027-12-13T15:30:00Z", "2027-12-13T18:00:00Z", "Monday, December 13, 2027, 9:30 a.m. to 12:00 p.m.")]
    public void ListedShiftTimesShowInCentralTimeOnATwelveHourClock(string startsAt, string endsAt, string expected)
    {
        var starts = DateTimeOffset.Parse(startsAt, CultureInfo.InvariantCulture);
        var day = DateOnly.FromDateTime(starts.UtcDateTime);
        var shift = Held with { StartsAt = starts, EndsAt = DateTimeOffset.Parse(endsAt, CultureInfo.InvariantCulture) };
        var server = new ScriptedServer
        {
            OptionsReply = OptionsFor(day, day.AddDays(5)),
        }.Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([shift])));
        using var context = new BunitContext();
        var cut = Render(context, server);

        cut.WaitForAssertion(() => StringAssert.Contains(Text(ListedShift(cut, "King Family Commons")), expected));
    }

    // Presentation (#167), main step 2: the summary and tags only restate what the page loaded.
    [TestMethod]
    public async Task TheSummaryAndTagsRestateTheLoadedDefaultsAndShifts()
    {
        var options = OptionsFor(new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 8));
        options = options with { Locations = [options.Locations[0], options.Locations[1] with { DefaultRequiredCount = null }] };
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, new ScriptedServer { OptionsReply = options });

        var stats = cut.FindAll(".stat").Select(Text).ToList();
        CollectionAssert.AreEqual(new List<string> { "Locations 2", "Defaults set 1 of 2", "Shifts 1", "Spots filled 2 of 3" }, stats);
        Assert.AreEqual("3 per shift", Text(LocationItem(cut, "King Family Commons").QuerySelector(".chip")!));
        Assert.AreEqual("Not set", Text(LocationItem(cut, "Mary Couts Burnett Library").QuerySelector(".chip")!));
        Assert.AreEqual("Not set", cut.Find($"#default-{Library}").GetAttribute("placeholder"));

        var row = ListedShift(cut, "King Family Commons");
        Assert.AreEqual("Needs 1 more", Text(row.QuerySelector(".chip")!));
        Assert.AreEqual("May 3 Mon", Text(row.QuerySelector(".cal")!), "the tile shows the Central-time date");
        Assert.AreEqual("Shifts", Text(cut.Find("#shifts-heading")).Replace(" 1", string.Empty, StringComparison.Ordinal));
        Assert.AreEqual("true", cut.Find("#shifts-heading .count-pill").GetAttribute("aria-hidden"), "the count is not part of the section's name");
    }

    // Presentation (#167): a shift whose sign-ups reach its count is tagged full.
    [TestMethod]
    public async Task AShiftWithEverySpotTakenIsTaggedFull()
    {
        var server = new ScriptedServer()
            .Reply(ScriptedServer.List, HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([Held with { HeldCount = 3 }])));
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, server);

        Assert.AreEqual("Full", Text(ListedShift(cut, "King Family Commons").QuerySelector(".chip")!));
    }

    // Presentation (#167), steps 3-4: choosing a location shows its hours and default; the date picker is limited to
    // the event, while the server's check still decides (§8.2.5).
    [TestMethod]
    public async Task ChoosingALocationShowsItsHoursAndDefaultAndTheDateIsLimitedToTheEvent()
    {
        using var context = new BunitContext();
        var cut = await LoadedAsync(context, new ScriptedServer());
        Assert.IsEmpty(cut.FindAll(".choice-info"), "nothing to show before a location is chosen");
        Assert.AreEqual("2027-05-03", cut.Find("#shift-date").GetAttribute("min"));
        Assert.AreEqual("2027-05-08", cut.Find("#shift-date").GetAttribute("max"));

        await EnterAsync(cut, "#shift-location", Commons.ToString());

        var info = Text(cut.Find(".choice-info"));
        StringAssert.Contains(info, "Monday 2:00 p.m. to 8:00 p.m.");
        StringAssert.Contains(info, "3 per shift");
        Assert.AreEqual("Default: 3", cut.Find("#shift-count").GetAttribute("placeholder"));
    }

    private static IRenderedComponent<ShiftAdminPage> Render(BunitContext context, ScriptedServer server)
    {
        context.Services.AddSingleton(server.Client());
        return context.Render<ShiftAdminPage>();
    }

    /// <summary>Renders the page and waits until the options and the shift list have both been shown.</summary>
    private static async Task<IRenderedComponent<ShiftAdminPage>> LoadedAsync(BunitContext context, ScriptedServer server)
    {
        var cut = Render(context, server);
        cut.WaitForAssertion(() => cut.Find("#shifts-heading"));
        // Lets the render that showed the page finish before the test interacts with it.
        await cut.InvokeAsync(() => { });
        return cut;
    }

    // Each interaction completes when the page's handler has finished, so the assertions after it see its result.
    private static Task EnterAsync(IRenderedComponent<ShiftAdminPage> cut, string selector, string value) =>
        cut.Find(selector).ChangeAsync(value).WaitAsync(Timeout);

    private static Task PressAsync(IElement button) => button.ClickAsync(new MouseEventArgs()).WaitAsync(Timeout);

    private static Task SubmitCreateAsync(IRenderedComponent<ShiftAdminPage> cut) => CreateForm(cut).SubmitAsync().WaitAsync(Timeout);

    private static async Task FillCreateFormAsync(IRenderedComponent<ShiftAdminPage> cut, string start = "14:00", string? count = null)
    {
        await EnterAsync(cut, "#shift-location", Commons.ToString());
        await EnterAsync(cut, "#shift-date", "2027-05-03");
        await EnterAsync(cut, "#shift-start", start);
        await EnterAsync(cut, "#shift-end", "18:00");
        if (count is not null)
        {
            await EnterAsync(cut, "#shift-count", count);
        }
    }

    private static void AssertCreateFormKept(IRenderedComponent<ShiftAdminPage> cut)
    {
        Assert.AreEqual(Commons.ToString(), cut.Find("#shift-location").GetAttribute("value"));
        Assert.AreEqual("2027-05-03", cut.Find("#shift-date").GetAttribute("value"));
        Assert.AreEqual("14:00", cut.Find("#shift-start").GetAttribute("value"));
        Assert.AreEqual("18:00", cut.Find("#shift-end").GetAttribute("value"));
        Assert.IsFalse(SubmitButton(cut).HasAttribute("disabled"), "the administrator can retry");
    }

    private static void AssertNoShiftControls(IRenderedComponent<ShiftAdminPage> cut, ScriptedServer server)
    {
        Assert.IsEmpty(cut.FindAll("form"));
        Assert.IsEmpty(cut.FindAll("input"));
        Assert.IsEmpty(cut.FindAll("#shifts-heading"));
        Assert.AreEqual(0, server.ListReads, "the shift list is not even requested");
        Assert.IsEmpty(server.WriteTokens);
    }

    private static IElement CreateForm(IRenderedComponent<ShiftAdminPage> cut) =>
        cut.Find("section[aria-labelledby=create-heading] form");

    private static IElement SubmitButton(IRenderedComponent<ShiftAdminPage> cut) =>
        cut.Find("section[aria-labelledby=create-heading] button[type=submit]");

    private static IElement CreateStatus(IRenderedComponent<ShiftAdminPage> cut) =>
        cut.Find("section[aria-labelledby=create-heading] [role=status]");

    private static IElement CreateAlert(IRenderedComponent<ShiftAdminPage> cut) =>
        cut.Find("section[aria-labelledby=create-heading] .form-alert");

    private static IElement LocationItem(IRenderedComponent<ShiftAdminPage> cut, string name) =>
        cut.FindAll("section[aria-labelledby=defaults-heading] li").Single(x => Text(x.QuerySelector("h3")!) == name);

    private static IElement ListedShift(IRenderedComponent<ShiftAdminPage> cut, string name) =>
        cut.FindAll("section[aria-labelledby=shifts-heading] > ul > li").Single(x => Text(x.QuerySelector("h3")!) == name);

    private static List<IElement> ButtonsNamed(IRenderedComponent<ShiftAdminPage> cut, string name) =>
        cut.FindAll("button").Where(x => Text(x) == name).ToList();

    private static IElement ButtonIn(IElement scope, string name) =>
        scope.QuerySelectorAll("button").Single(x => Text(x) == name);

    /// <summary>The field's own message: the one inside the same field group as the input.</summary>
    private static string? FieldMessage(IRenderedComponent<ShiftAdminPage> cut, string inputId) =>
        cut.Find($"#{inputId}").ParentElement!.QuerySelector(".field-error") is { } message ? Text(message) : null;

    private static string Text(IElement element) =>
        string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static ShiftOptionsResponse OptionsFor(DateOnly start, DateOnly end) => new(
        new ShiftOptionsEvent(EventId, start.Year, start, end, "PLANNED"),
        [
            new ShiftOptionsLocation(Commons, "King Family Commons", "OPEN",
                [new LocationHours(DayOfWeek.Monday, new TimeOnly(14, 0), new TimeOnly(20, 0))], 3),
            new ShiftOptionsLocation(Library, "Mary Couts Burnett Library", "OPEN",
                [
                    new LocationHours(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0)),
                    new LocationHours(DayOfWeek.Tuesday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
                ],
                2),
        ]);

    /// <summary>Holds one reply until the test releases it, so the page can be checked while a request is unanswered.</summary>
    private sealed class Gate
    {
        private readonly TaskCompletionSource arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Arrived => arrived.Task;

        public void Release() => released.TrySetResult();

        public async Task PassAsync()
        {
            arrived.TrySetResult();
            await released.Task;
        }
    }

    /// <summary>
    /// A scripted server for the admin shift routes, answering by method and path. Each route's replies are used in
    /// order; shift options and the shift list fall back to the fixtures, and the antiforgery token is served unless a
    /// test scripts its failure.
    /// </summary>
    private sealed class ScriptedServer : HttpMessageHandler
    {
        public const string Options = "GET /api/v1/admin/shift-options";
        public const string List = "GET /api/v1/admin/shifts";
        public const string Create = "POST /api/v1/admin/shifts";
        public const string Token = "GET /api/v1/auth/antiforgery";

        private readonly Dictionary<string, Queue<Func<Task<HttpResponseMessage>>>> replies = [];
        private int tokens;

        public ShiftOptionsResponse OptionsReply { get; init; } = OptionsFor(new DateOnly(2027, 5, 3), new DateOnly(2027, 5, 8));

        public List<CreateShiftRequest> Creates { get; } = [];
        public List<ChangeShiftRequest> Patches { get; } = [];
        public List<SetLocationStaffingRequest> StaffingWrites { get; } = [];
        public List<string> DeleteQueries { get; } = [];
        public List<string> ImpactQueries { get; } = [];

        /// <summary>The antiforgery header of every write, in order.</summary>
        public List<string?> WriteTokens { get; } = [];

        public int ListReads { get; private set; }

        public static string Impact(Guid shiftId) => $"GET /api/v1/admin/shifts/{shiftId}/impact";

        public static string Patch(Guid shiftId) => $"PATCH /api/v1/admin/shifts/{shiftId}";

        public static string Delete(Guid shiftId) => $"DELETE /api/v1/admin/shifts/{shiftId}";

        public static string Staffing(Guid eventId, Guid locationId) =>
            $"PUT /api/v1/admin/events/{eventId}/locations/{locationId}/staffing";

        public HttpClient Client() => new(this) { BaseAddress = new Uri("https://localhost/") };

        public ScriptedServer Reply<T>(string route, HttpStatusCode status, ApiResponse<T> body, Gate? gate = null)
        {
            Queue(route).Enqueue(async () =>
            {
                if (gate is not null)
                {
                    await gate.PassAsync();
                }

                return Json(status, body);
            });
            return this;
        }

        public ScriptedServer Fail(string route, HttpStatusCode status, string code, string message,
            IReadOnlyDictionary<string, string>? fields = null)
        {
            var category = status switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => ApiErrorCategory.Authorization,
                HttpStatusCode.ServiceUnavailable => ApiErrorCategory.Unavailable,
                _ => ApiErrorCategory.Validation,
            };
            return Reply(route, status, ApiResponse.Failure<object>(new ApiError(category, code, message, fields)));
        }

        public ScriptedServer Drop(string route)
        {
            Queue(route).Enqueue(() => throw new HttpRequestException("Connection dropped."));
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var route = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            if (route == Token)
            {
                return replies.TryGetValue(route, out var scripted) && scripted.TryDequeue(out var tokenReply)
                    ? await tokenReply()
                    : Json(HttpStatusCode.OK, ApiResponse.Success(new AntiforgeryTokenResponse($"token-{++tokens}")));
            }

            if (request.Method != HttpMethod.Get)
            {
                WriteTokens.Add(request.Headers.TryGetValues("RequestVerificationToken", out var values) ? values.Single() : null);
            }

            if (route == Create)
            {
                Creates.Add((await request.Content!.ReadFromJsonAsync<CreateShiftRequest>(cancellationToken))!);
            }
            else if (route == List)
            {
                ListReads++;
            }
            else if (request.Method == HttpMethod.Patch)
            {
                Patches.Add((await request.Content!.ReadFromJsonAsync<ChangeShiftRequest>(cancellationToken))!);
            }
            else if (request.Method == HttpMethod.Put)
            {
                StaffingWrites.Add((await request.Content!.ReadFromJsonAsync<SetLocationStaffingRequest>(cancellationToken))!);
            }
            else if (request.Method == HttpMethod.Delete)
            {
                DeleteQueries.Add(request.RequestUri.Query);
            }
            else if (route.EndsWith("/impact", StringComparison.Ordinal))
            {
                ImpactQueries.Add(request.RequestUri.Query);
            }

            if (replies.TryGetValue(route, out var queue) && queue.TryDequeue(out var reply))
            {
                return await reply();
            }

            return route switch
            {
                Options => Json(HttpStatusCode.OK, ApiResponse.Success(OptionsReply)),
                List => Json(HttpStatusCode.OK, ApiResponse.Success(new ShiftListResponse([Held]))),
                _ => throw new InvalidOperationException($"Unscripted call {route}"),
            };
        }

        private Queue<Func<Task<HttpResponseMessage>>> Queue(string route) =>
            replies.TryGetValue(route, out var queue) ? queue : replies[route] = new();

        private static HttpResponseMessage Json<T>(HttpStatusCode status, ApiResponse<T> body) =>
            new(status) { Content = JsonContent.Create(body) };
    }
}
