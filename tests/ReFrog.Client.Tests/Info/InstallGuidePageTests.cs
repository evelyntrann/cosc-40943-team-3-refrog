using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using ReFrog.Client.Features.Info;
using ReFrog.Client.Layout;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;

namespace ReFrog.Client.Tests.Info;

// UC-INF-view-install-guide: all installation rows in INF.md Tests; browser mechanics are in pwa-install.test.mjs.
[TestClass]
public sealed class InstallGuidePageTests
{
    [TestMethod]
    public void AndroidWithCapturedPromptSelectsDeviceAndOffersInstallWithoutAnAccount()
    {
        using var context = new BunitContext();
        // MainLayout's navigation reads the session (#172); a visitor without an account is signed out.
        context.Services.AddSingleton(SignedOutSession.Client());
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true));
        var cut = Render(context, bridge);
        Assert.AreEqual("true", cut.Find("[data-platform=ANDROID]").GetAttribute("aria-pressed"));
        Assert.AreEqual("Install App", cut.Find(".install-action").TextContent);
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Chrome on your Android");
        Assert.AreEqual(0, bridge.PromptCalls);
        Assert.HasCount(7, cut.FindAll(".faq-item"));
        Assert.IsEmpty(typeof(InstallGuidePage).GetCustomAttributes<AuthorizeAttribute>());
        Assert.AreEqual("/get-app", typeof(InstallGuidePage).GetCustomAttribute<RouteAttribute>()!.Template);
        Assert.AreEqual("/get-app", context.Render<MainLayout>().Find("a[href='/get-app']").GetAttribute("href"));
    }

    [TestMethod]
    public void IosSafariShowsNumberedShareAndHomeScreenVisualsWithNoNativeButton()
    {
        using var context = new BunitContext();
        var cut = Render(context, new(new("IOS", "SAFARI")));
        Assert.AreEqual("true", cut.Find("[data-platform=IOS]").GetAttribute("aria-pressed"));
        Assert.HasCount(4, cut.FindAll(".instructions ol li"));
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Share");
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Add to Home Screen");
        Assert.HasCount(1, cut.FindAll(".instructions svg"));
        Assert.IsEmpty(cut.FindAll(".install-action"));
    }

    [TestMethod]
    public void SwitchingEveryPlatformUpdatesInstructionsWithoutAnotherBrowserRead()
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true));
        var cut = Render(context, bridge);
        foreach (var (platform, expected) in new[]
        {
            ("WINDOWS", "the Start menu"), ("MACOS", "Applications"), ("LINUX", "desktop's app launcher"),
            ("IOS", "Add to Home Screen"), ("ANDROID", "Chrome on your Android")
        })
        {
            cut.Find($"[data-platform={platform}]").Click();
            Assert.AreEqual("true", cut.Find($"[data-platform={platform}]").GetAttribute("aria-pressed"));
            Assert.HasCount(1, cut.FindAll("[aria-pressed=true]"));
            StringAssert.Contains(cut.Find(".instructions").TextContent, expected);
            Assert.HasCount(platform == "ANDROID" ? 1 : 0, cut.FindAll(".install-action"));
        }
        Assert.AreEqual(1, bridge.SnapshotCalls);
        Assert.AreEqual(0, bridge.PromptCalls);
    }

    [TestMethod]
    public void MacSafariUsesAddToDockInstructions()
    {
        using var context = new BunitContext();
        var cut = Render(context, new(new("MACOS", "SAFARI")));
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Add to Dock");
        Assert.IsEmpty(cut.FindAll(".install-action"));
    }

    [TestMethod]
    public void UnknownPlatformUsesGeneralGuidanceAndAllowsManualSelection()
    {
        using var context = new BunitContext();
        var cut = Render(context, new(new()));
        Assert.HasCount(1, cut.FindAll(".general-guidance"));
        Assert.IsEmpty(cut.FindAll("[aria-pressed=true]"));
        cut.Find("[data-platform=IOS]").Click();
        Assert.IsEmpty(cut.FindAll(".general-guidance"));
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Add to Home Screen");
    }

    [TestMethod]
    public void StandaloneShowsInstalledAndManagementTipsWhileFaqRemainsUsable()
    {
        using var context = new BunitContext();
        var cut = Render(context, new(new("IOS", "SAFARI", IsInstalled: true, IsPromptAvailable: true)));
        StringAssert.Contains(cut.Find(".installed").TextContent, "ReFrog is installed");
        StringAssert.Contains(cut.Find(".installed").TextContent, "reopen or reload");
        StringAssert.Contains(cut.Find(".installed").TextContent, "remove");
        Assert.IsEmpty(cut.FindAll(".install-action"));
        cut.Find("#question-pwa").Click();
        Assert.IsFalse(cut.Find("#answer-pwa").HasAttribute("hidden"));
    }

    [TestMethod]
    public void EveryFaqExpandsAndCollapsesWithAccessibleRelationships()
    {
        using var context = new BunitContext();
        var cut = Render(context, new(new()));
        foreach (var id in new[] { "pwa", "stores", "offline", "storage", "updates", "troubleshooting", "manage" })
        {
            Assert.AreEqual("false", cut.Find($"#question-{id}").GetAttribute("aria-expanded"));
            Assert.IsTrue(cut.Find($"#answer-{id}").HasAttribute("hidden"));
            cut.Find($"#question-{id}").Click();
            Assert.AreEqual("true", cut.Find($"#question-{id}").GetAttribute("aria-expanded"));
            Assert.AreEqual($"answer-{id}", cut.Find($"#question-{id}").GetAttribute("aria-controls"));
            Assert.IsFalse(cut.Find($"#answer-{id}").HasAttribute("hidden"));
            Assert.IsFalse(string.IsNullOrWhiteSpace(cut.Find($"#answer-{id}").TextContent));
            cut.Find($"#question-{id}").Click();
            Assert.IsTrue(cut.Find($"#answer-{id}").HasAttribute("hidden"));
        }
        StringAssert.Contains(cut.Find("#answer-offline").TextContent, "does not enable offline submissions");
        StringAssert.Contains(cut.Find("#answer-stores").TextContent, "installed directly from the web");
    }

    [TestMethod]
    public void AcceptedPromptShowsInstalledAndRemovesInstallAction()
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("WINDOWS", "EDGE", IsPromptAvailable: true)) { Result = "ACCEPTED" };
        var cut = Render(context, bridge);
        cut.Find(".install-action").Click();
        cut.WaitForAssertion(() => Assert.HasCount(1, cut.FindAll(".installed")));
        Assert.IsEmpty(cut.FindAll(".install-action"));
        Assert.AreEqual(1, bridge.PromptCalls);
    }

    [TestMethod]
    [DataRow("DISMISSED", "cancelled")]
    [DataRow("UNAVAILABLE", "couldn't be opened")]
    [DataRow("FAILED", "couldn't be opened")]
    public void CancelledOrFailedPromptRetainsManualGuidanceWithoutClaimingSuccess(string result, string message)
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true)) { Result = result };
        var cut = Render(context, bridge);
        cut.Find(".install-action").Click();
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=status]").TextContent, message));
        Assert.IsEmpty(cut.FindAll(".installed"));
        Assert.IsEmpty(cut.FindAll(".install-action"));
        Assert.HasCount(1, cut.FindAll(".manual-guidance"));
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Install app or Add to Home screen");
    }

    [TestMethod]
    public async Task LatePromptPreservesManualDeviceSelectionAndSupportsFreshPromptAfterDismissal()
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME")) { Result = "DISMISSED" };
        var cut = Render(context, bridge);
        cut.Find("[data-platform=IOS]").Click();
        await bridge.PublishAsync(new("ANDROID", "CHROME", IsPromptAvailable: true));
        Assert.AreEqual("true", cut.Find("[data-platform=IOS]").GetAttribute("aria-pressed"));
        Assert.IsEmpty(cut.FindAll(".install-action"));
        cut.Find("[data-platform=ANDROID]").Click();
        cut.Find(".install-action").Click();
        Assert.IsEmpty(cut.FindAll(".install-action"));
        await bridge.PublishAsync(new("ANDROID", "CHROME", IsPromptAvailable: true));
        cut.Find(".install-action").Click();
        Assert.AreEqual(2, bridge.PromptCalls);
    }

    [TestMethod]
    public async Task InstalledBrowserEventUpdatesAnOpenPage()
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("LINUX", "CHROME", IsPromptAvailable: true));
        var cut = Render(context, bridge);
        await bridge.PublishAsync(new("LINUX", "CHROME", IsInstalled: true));
        Assert.HasCount(1, cut.FindAll(".installed"));
        Assert.IsEmpty(cut.FindAll(".install-action"));
    }

    [TestMethod]
    [DataRow("subscribe")]
    [DataRow("snapshot")]
    [DataRow("prompt")]
    public void BrokenInteropKeepsDeviceSelectionAndFaqWithoutLeakingErrors(string phase)
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true)) { FailurePhase = phase };
        var cut = Render(context, bridge);
        if (phase == "prompt") cut.Find(".install-action").Click();
        cut.WaitForAssertion(() => StringAssert.Contains(cut.Find("[role=status]").TextContent, "unavailable"));
        Assert.DoesNotContain("private browser detail", cut.Markup);
        Assert.IsEmpty(cut.FindAll(".installed"));
        cut.Find("[data-platform=IOS]").Click();
        StringAssert.Contains(cut.Find(".instructions").TextContent, "Share");
        cut.Find("#question-troubleshooting").Click();
        Assert.IsFalse(cut.Find("#answer-troubleshooting").HasAttribute("hidden"));
    }

    [TestMethod]
    public async Task RepeatedClickDuringPromptDoesNotInvokeBrowserTwice()
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true))
        {
            PendingPrompt = new(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var cut = Render(context, bridge);
        var click = cut.Find(".install-action").ClickAsync(new());
        cut.WaitForAssertion(() => Assert.IsTrue(cut.Find(".install-action").HasAttribute("disabled")));
        await cut.Find(".install-action").ClickAsync(new());
        Assert.AreEqual(1, bridge.PromptCalls);
        bridge.PendingPrompt.SetResult("ACCEPTED");
        await click;
        Assert.HasCount(1, cut.FindAll(".installed"));
    }

    [TestMethod]
    [DataRow("DISMISSED")]
    [DataRow("FAILED")]
    public async Task FinishingAnEarlierPromptPreservesANewerAvailablePrompt(string result)
    {
        using var context = new BunitContext();
        var bridge = new BrowserBridge(new("ANDROID", "CHROME", IsPromptAvailable: true))
        {
            PendingPrompt = new(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var cut = Render(context, bridge);
        var click = cut.Find(".install-action").ClickAsync(new());
        cut.WaitForAssertion(() => Assert.AreEqual(1, bridge.PromptCalls));
        await bridge.PublishAsync(new("ANDROID", "CHROME", IsPromptAvailable: true));
        bridge.PendingPrompt.SetResult(result);
        await click;
        Assert.HasCount(1, cut.FindAll(".install-action"));
        Assert.IsFalse(cut.Find(".install-action").HasAttribute("disabled"));
        Assert.IsEmpty(cut.FindAll(".installed"));
    }

    [TestMethod]
    public async Task DisposingPageRemovesBrowserSubscription()
    {
        var context = new BunitContext();
        var bridge = new BrowserBridge(new());
        Render(context, bridge);
        await context.DisposeAsync();
        Assert.AreEqual(1, bridge.UnsubscribeCalls);
    }

    private static IRenderedComponent<InstallGuidePage> Render(BunitContext context, BrowserBridge bridge)
    {
        context.Services.AddSingleton<IJSRuntime>(bridge);
        var cut = context.Render<InstallGuidePage>();
        cut.WaitForAssertion(() => Assert.IsTrue(bridge.SubscriptionAttempted));
        return cut;
    }

    /// <summary>Answers the navigation's <c>GET /api/v1/me/session</c> as signed out (#172).</summary>
    private sealed class SignedOutSession : HttpMessageHandler
    {
        public static HttpClient Client() => new(new SignedOutSession()) { BaseAddress = new Uri("https://localhost/") };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("GET /api/v1/me/session", $"{request.Method} {request.RequestUri!.AbsolutePath}");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = JsonContent.Create(ApiResponse.Failure<CurrentSessionResponse>(
                    new ApiError(ApiErrorCategory.Authorization, "AUTHENTICATION_REQUIRED", "Sign in to continue."))),
            });
        }
    }

    private sealed class BrowserBridge(InstallEnvironment snapshot) : IJSRuntime
    {
        public string Result { get; init; } = "ACCEPTED";
        public string? FailurePhase { get; init; }
        public TaskCompletionSource<string>? PendingPrompt { get; init; }
        public int PromptCalls { get; private set; }
        public int SnapshotCalls { get; private set; }
        public int UnsubscribeCalls { get; private set; }
        public bool SubscriptionAttempted { get; private set; }
        private InstallGuidePage? page;

        public Task PublishAsync(InstallEnvironment state)
        {
            snapshot = state;
            return page!.InstallStateChanged(state);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            object? result = null;
            switch (identifier)
            {
                case "refrogInstall.subscribe":
                    SubscriptionAttempted = true;
                    if (FailurePhase == "subscribe") throw new JSException("private browser detail");
                    page = ((DotNetObjectReference<InstallGuidePage>)args![0]!).Value;
                    result = 1;
                    break;
                case "refrogInstall.getSnapshot":
                    SnapshotCalls++;
                    if (FailurePhase == "snapshot") throw new JSException("private browser detail");
                    result = snapshot;
                    break;
                case "refrogInstall.triggerNativePrompt":
                    PromptCalls++;
                    snapshot = snapshot with { IsPromptAvailable = false };
                    if (FailurePhase == "prompt") throw new JSException("private browser detail");
                    if (PendingPrompt is not null) return new(PendingResult<TValue>());
                    result = Result;
                    break;
                case "refrogInstall.unsubscribe":
                    UnsubscribeCalls++;
                    break;
                default:
                    throw new InvalidOperationException($"Unexpected browser call: {identifier}");
            }
            return ValueTask.FromResult(result is null ? default! : (TValue)result);
        }

        private async Task<TValue> PendingResult<TValue>() => (TValue)(object)await PendingPrompt!.Task;
    }
}
