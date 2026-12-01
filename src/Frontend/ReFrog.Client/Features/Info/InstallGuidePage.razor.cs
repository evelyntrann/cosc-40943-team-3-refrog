using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace ReFrog.Client.Features.Info;

public partial class InstallGuidePage : IAsyncDisposable
{
    [Inject] private IJSRuntime JS { get; set; } = default!;
    [Inject] private ILogger<InstallGuidePage> Logger { get; set; } = default!;

    private InstallEnvironment environment = new();
    private string selectedPlatform = "UNKNOWN";
    private string? statusMessage;
    private readonly HashSet<string> expandedQuestions = [];
    private DotNetObjectReference<InstallGuidePage>? reference;
    private int? subscription;
    private bool initialized;
    private bool prompting;
    private bool disposed;

    private bool CanPrompt => environment.IsPromptAvailable &&
        (selectedPlatform == environment.Platform || selectedPlatform == "UNKNOWN");

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender) return;
        reference = DotNetObjectReference.Create(this);
        try
        {
            subscription = await JS.InvokeAsync<int>("refrogInstall.subscribe", reference);
            if (disposed)
            {
                await UnsubscribeAsync();
                return;
            }
            var snapshot = await JS.InvokeAsync<InstallEnvironment>("refrogInstall.getSnapshot");
            if (disposed) return;
            ApplySnapshot(snapshot);
        }
        catch (JSException exception)
        {
            BrowserUnavailable(exception);
        }
        if (!disposed) StateHasChanged();
    }

    [JSInvokable]
    public Task InstallStateChanged(InstallEnvironment snapshot) => InvokeAsync(() =>
    {
        if (disposed) return;
        ApplySnapshot(snapshot);
        StateHasChanged();
    });

    private void ApplySnapshot(InstallEnvironment snapshot)
    {
        environment = snapshot;
        if (!initialized)
        {
            selectedPlatform = InstallGuideContent.Platforms.Any(platform => platform.Id == snapshot.Platform)
                ? snapshot.Platform : "UNKNOWN";
            initialized = true;
        }
        if (environment.IsInstalled) statusMessage = null;
    }

    private void SelectPlatform(string platform)
    {
        selectedPlatform = platform;
        statusMessage = null;
    }

    private void ToggleQuestion(string id)
    {
        if (!expandedQuestions.Add(id)) expandedQuestions.Remove(id);
    }

    private async Task InstallAsync()
    {
        if (prompting || !CanPrompt || environment.IsInstalled) return;
        prompting = true;
        statusMessage = null;
        try
        {
            var result = await JS.InvokeAsync<string>("refrogInstall.triggerNativePrompt");
            if (disposed) return;
            if (result == "ACCEPTED")
            {
                environment = environment with { IsInstalled = true, IsPromptAvailable = false };
            }
            else if (!environment.IsInstalled)
            {
                var snapshot = await JS.InvokeAsync<InstallEnvironment>("refrogInstall.getSnapshot");
                if (disposed) return;
                ApplySnapshot(snapshot);
                if (!environment.IsInstalled)
                {
                    statusMessage = result == "DISMISSED"
                        ? "Installation was cancelled. You can keep using ReFrog here or follow the manual steps."
                        : "Installation couldn't be opened. Follow the manual steps or keep using ReFrog in your browser.";
                }
                if (result == "FAILED") LogPromptFailed(Logger);
            }
        }
        catch (JSException exception)
        {
            BrowserUnavailable(exception);
        }
        finally
        {
            prompting = false;
        }
    }

    private void BrowserUnavailable(JSException exception)
    {
        environment = environment with { IsPromptAvailable = false };
        statusMessage = "Installation detection is unavailable. Choose your device and follow the manual steps.";
        LogAdapterUnavailable(Logger, exception.GetType().Name);
    }

    private async Task UnsubscribeAsync()
    {
        if (subscription is not { } id) return;
        subscription = null;
        try
        {
            await JS.InvokeVoidAsync("refrogInstall.unsubscribe", id);
        }
        catch (JSException exception)
        {
            var failureType = exception.GetType().Name;
            LogCleanupUnavailable(Logger, failureType);
        }
    }

    public async ValueTask DisposeAsync()
    {
        disposed = true;
        await UnsubscribeAsync();
        reference?.Dispose();
        GC.SuppressFinalize(this);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Native installation prompt failed.")]
    private static partial void LogPromptFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Installation browser adapter unavailable ({FailureType}).")]
    private static partial void LogAdapterUnavailable(ILogger logger, string failureType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Installation subscription cleanup unavailable ({FailureType}).")]
    private static partial void LogCleanupUnavailable(ILogger logger, string failureType);
}
