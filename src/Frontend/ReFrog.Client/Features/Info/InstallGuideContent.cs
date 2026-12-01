namespace ReFrog.Client.Features.Info;

public sealed record InstallEnvironment(
    string Platform = "UNKNOWN", string Browser = "UNKNOWN", bool IsInstalled = false, bool IsPromptAvailable = false);

internal sealed record InstallStep(string Title, string Body, string Symbol);
internal sealed record InstallQuestion(string Id, string Question, string Answer);

internal static class InstallGuideContent
{
    public static readonly (string Id, string Label)[] Platforms =
        [("ANDROID", "Android"), ("IOS", "iOS / iPadOS"), ("WINDOWS", "Windows"), ("MACOS", "macOS"), ("LINUX", "Linux")];

    public static string Label(string platform) => Platforms.FirstOrDefault(item => item.Id == platform).Label ?? "your device";

    public static InstallStep[] Steps(string platform, string browser) => platform switch
    {
        "IOS" =>
        [
            new("Open ReFrog in Safari", "If you opened a link inside another app, copy the address and open it in Safari on your iPhone or iPad.", "↗"),
            new("Open the Share menu", "Tap Share (the square with an upward arrow). Its location depends on your Safari layout.", "share"),
            new("Add to Home Screen", "Scroll through the actions and choose Add to Home Screen. If offered, leave Open as Web App on, then tap Add.", "+"),
            new("Open ReFrog", "Tap the ReFrog icon on your home screen.", "↗")
        ],
        "ANDROID" =>
        [
            new("Open ReFrog in Chrome", "Use Chrome on your Android device. If you followed a link inside another app, open it in Chrome first.", "↗"),
            new("Open the browser menu", "Tap the three-dot menu. Look for Install app or Add to Home screen; the wording varies by browser version.", "⋮"),
            new("Confirm installation", "Follow the browser's confirmation, then open ReFrog from your home screen or app launcher.", "+")
        ],
        "MACOS" when browser == "SAFARI" =>
        [
            new("Open ReFrog in Safari", "On a Mac with Safari's web app support, open ReFrog in Safari.", "↗"),
            new("Add to Dock", "Choose File, then Add to Dock. Choose Add in the confirmation dialog.", "+"),
            new("Open ReFrog", "Launch ReFrog from the Dock or Applications. If Add to Dock is unavailable, try Chrome or Edge.", "↗")
        ],
        "WINDOWS" or "MACOS" or "LINUX" =>
        [
            new($"Open ReFrog on {Label(platform)}", "Use Chrome or Edge. Other browsers may offer different installation options.", "↗"),
            new("Find the install option", "Look for an install icon in the address bar. In Chrome's menu, look under Cast, save, and share for Install page as app. In Edge, look for an Apps or install option.", "⋮"),
            new("Install and launch", $"Confirm the browser's installation dialog, then find ReFrog in {Launcher(platform)}.", "+")
        ],
        _ =>
        [
            new("Choose your device above", "Select Android, iOS / iPadOS, Windows, macOS, or Linux to see its installation steps.", "↗"),
            new("Check your browser menu", "Look for Install app or Add to Home Screen. On iPhone or iPad, use Safari's Share menu.", "+")
        ]
    };

    private static string Launcher(string platform) => platform switch
    {
        "WINDOWS" => "the Start menu",
        "MACOS" => "your app launcher or Applications",
        _ => "your desktop's app launcher"
    };

    public static readonly InstallQuestion[] Questions =
    [
        new("pwa", "What is a PWA?", "A progressive web app is a website you can add to your home screen or app launcher. ReFrog opens in its own app window, while using the same ReFrog website."),
        new("stores", "Why isn't ReFrog in the App Store or Play Store?", "ReFrog is installed directly from the web. Use your browser's installation option instead of searching an app store. You can also keep using ReFrog in your browser without installing."),
        new("offline", "Does ReFrog work offline?", "Keep an internet connection when using ReFrog. Installing does not enable offline submissions or guarantee that pages will load offline."),
        new("storage", "How much device storage does it use?", "The browser stores app files and an icon. Storage use depends on your browser and device; check your browser or device's app storage settings for the current amount."),
        new("updates", "How do I update ReFrog?", "Connect to the internet and reopen or reload ReFrog to load the current website. There is no app-store update to download."),
        new("troubleshooting", "Why can't I see an install option?", "Try an up-to-date browser, open ReFrog directly rather than inside another app, and check its menu. Installation availability depends on your browser, device, and whether ReFrog is already installed. You can keep using the website if installation is unavailable."),
        new("manage", "How do I remove or manage the app?", "Use your device's usual app management options, or your browser's installed-app settings. You can return to the ReFrog website after removing the app.")
    ];
}
