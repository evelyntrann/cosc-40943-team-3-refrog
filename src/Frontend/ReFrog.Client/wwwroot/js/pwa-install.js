// UC-INF-view-install-guide. Load before Blazor so early browser events are retained.
(() => {
    const subscribers = new Map();
    const standaloneQuery = window.matchMedia?.('(display-mode: standalone)');
    let nextSubscription = 0;
    let deferredPrompt = null;
    let installed = false;
    let prompting = false;

    function detectPlatform() {
        const agent = window.navigator.userAgent || '';
        const platform = window.navigator.userAgentData?.platform || window.navigator.platform || '';
        if (/iPad|iPhone|iPod/i.test(agent) ||
            (/Mac/i.test(platform) && window.navigator.maxTouchPoints > 1)) return 'IOS';
        if (/Android/i.test(agent) || /Android/i.test(platform)) return 'ANDROID';
        if (/Windows/i.test(agent) || /Win/i.test(platform)) return 'WINDOWS';
        if (/Macintosh|Mac OS X/i.test(agent) || /Mac/i.test(platform)) return 'MACOS';
        if (/Linux/i.test(agent) || /Linux/i.test(platform)) return 'LINUX';
        return 'UNKNOWN';
    }

    function detectBrowser() {
        const agent = window.navigator.userAgent || '';
        if (/Edg(?:e|A|iOS)?\//i.test(agent)) return 'EDGE';
        if (/OPR\/|OPiOS\//i.test(agent)) return 'OPERA';
        if (/Firefox\/|FxiOS\//i.test(agent)) return 'FIREFOX';
        if (/Chrome\/|CriOS\//i.test(agent)) return 'CHROME';
        if (/Safari\//i.test(agent)) return 'SAFARI';
        return 'UNKNOWN';
    }

    function getSnapshot() {
        const isStandalone = standaloneQuery?.matches === true || window.navigator.standalone === true;
        const isInstalled = installed || isStandalone;
        return {
            platform: detectPlatform(),
            browser: detectBrowser(),
            isInstalled,
            isPromptAvailable: !isInstalled && !prompting && deferredPrompt !== null
        };
    }

    function notify() {
        const snapshot = getSnapshot();
        for (const [id, subscriber] of subscribers) {
            try {
                // A disposed Blazor page must not break later browser events.
                Promise.resolve(subscriber.invokeMethodAsync('InstallStateChanged', snapshot))
                    .catch(() => subscribers.delete(id));
            } catch {
                subscribers.delete(id);
            }
        }
    }

    window.addEventListener('beforeinstallprompt', event => {
        if (getSnapshot().isInstalled) return;
        event.preventDefault();
        deferredPrompt = event;
        notify();
    });

    window.addEventListener('appinstalled', () => {
        installed = true;
        deferredPrompt = null;
        notify();
    });

    if (standaloneQuery?.addEventListener) {
        standaloneQuery.addEventListener('change', notify);
    } else {
        standaloneQuery?.addListener?.(notify);
    }

    window.refrogInstall = {
        getSnapshot,
        subscribe(subscriber) {
            const id = ++nextSubscription;
            subscribers.set(id, subscriber);
            return id;
        },
        unsubscribe(id) {
            subscribers.delete(id);
        },
        async triggerNativePrompt() {
            if (!getSnapshot().isPromptAvailable) return 'UNAVAILABLE';
            const prompt = deferredPrompt;
            deferredPrompt = null;
            prompting = true;
            try {
                // Invoke synchronously in the user's click, before awaiting anything.
                const showing = prompt.prompt();
                notify();
                await showing;
                const choice = await prompt.userChoice;
                if (choice.outcome === 'accepted') {
                    installed = true;
                    // A prompt is single-use, including any event received while it was open.
                    deferredPrompt = null;
                    return 'ACCEPTED';
                }
                return 'DISMISSED';
            } catch {
                return 'FAILED';
            } finally {
                prompting = false;
                notify();
            }
        }
    };
})();
