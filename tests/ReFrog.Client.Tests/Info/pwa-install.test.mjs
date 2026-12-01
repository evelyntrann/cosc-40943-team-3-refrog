import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { runInNewContext } from 'node:vm';

const assets = new URL('../../../src/Frontend/ReFrog.Client/wwwroot/', import.meta.url);
const script = readFileSync(new URL('js/pwa-install.js', assets), 'utf8');

function browser(navigator = {}, standalone = false, supportsMediaQuery = true) {
    const events = new Map();
    const media = { matches: standalone, addEventListener: (name, handler) => events.set(`media:${name}`, handler) };
    const window = {
        navigator,
        addEventListener: (name, handler) => events.set(name, handler),
        ...(supportsMediaQuery ? { matchMedia: () => media } : {})
    };
    runInNewContext(script, { window });
    return { api: window.refrogInstall, events, media };
}

function installEvent(outcome = 'accepted') {
    let calls = 0;
    let prevented = false;
    return {
        prompt: () => { calls++; },
        userChoice: Promise.resolve({ outcome }),
        preventDefault: () => { prevented = true; },
        get calls() { return calls; },
        get prevented() { return prevented; }
    };
}

test('manifest and startup retain browser install events before Blazor boots', () => {
    const html = readFileSync(new URL('index.html', assets), 'utf8');
    assert.match(html, /rel="manifest" href="manifest.webmanifest"/);
    assert.match(html, /rel="apple-touch-icon" href="icon-192.png"/);
    assert.ok(html.indexOf('js/pwa-install.js') < html.indexOf('src="_framework/blazor'));
    const manifest = JSON.parse(readFileSync(new URL('manifest.webmanifest', assets), 'utf8'));
    assert.equal(manifest.name, 'ReFrog');
    assert.equal(manifest.display, 'standalone');
    assert.equal(manifest.start_url, './');
    assert.equal(manifest.scope, './');
    assert.equal(manifest.id, './');
    assert.deepEqual(manifest.icons.map(icon => icon.sizes), ['192x192', '512x512']);
    for (const icon of manifest.icons) {
        const png = readFileSync(new URL(icon.src, assets));
        assert.equal(png.subarray(1, 4).toString(), 'PNG');
        assert.equal(`${png.readUInt32BE(16)}x${png.readUInt32BE(20)}`, icon.sizes);
    }
});

for (const [name, navigator, platform, detectedBrowser] of [
    ['Android Chrome', { userAgent: 'Mozilla/5.0 (Linux; Android 15) Chrome/142.0 Mobile Safari/537.36' }, 'ANDROID', 'CHROME'],
    ['iPhone Safari', { userAgent: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) Version/18.0 Mobile Safari/604.1' }, 'IOS', 'SAFARI'],
    ['iPad desktop agent', { userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X) Version/18.0 Safari/605.1', platform: 'MacIntel', maxTouchPoints: 5 }, 'IOS', 'SAFARI'],
    ['Windows Edge', { userAgent: 'Mozilla/5.0 (Windows NT 10.0) Chrome/142.0 Safari/537.36 Edg/142.0' }, 'WINDOWS', 'EDGE'],
    ['macOS Chrome', { userAgent: 'Mozilla/5.0 (Macintosh; Intel Mac OS X) Chrome/142.0 Safari/537.36' }, 'MACOS', 'CHROME'],
    ['Linux Firefox', { userAgent: 'Mozilla/5.0 (X11; Linux x86_64) Firefox/142.0' }, 'LINUX', 'FIREFOX'],
    ['iOS Chrome', { userAgent: 'Mozilla/5.0 (iPhone) CriOS/142.0 Mobile Safari/604.1' }, 'IOS', 'CHROME'],
    ['iOS Firefox', { userAgent: 'Mozilla/5.0 (iPhone) FxiOS/142.0 Mobile Safari/604.1' }, 'IOS', 'FIREFOX'],
    ['Android Opera', { userAgent: 'Mozilla/5.0 (Linux; Android 15) Chrome/142.0 Safari/537.36 OPR/90.0' }, 'ANDROID', 'OPERA'],
    ['platform hint', { userAgent: 'masked', userAgentData: { platform: 'Windows' } }, 'WINDOWS', 'UNKNOWN'],
    ['unknown', { userAgent: 'masked' }, 'UNKNOWN', 'UNKNOWN'],
    ['no signals', {}, 'UNKNOWN', 'UNKNOWN']
]) {
    test(`detects ${name} without assuming prompt support`, () => {
        const { api } = browser(navigator);
        assert.equal(api.getSnapshot().platform, platform);
        assert.equal(api.getSnapshot().browser, detectedBrowser);
        assert.equal(api.getSnapshot().isPromptAvailable, false);
        assert.equal(api.getSnapshot().isInstalled, false);
    });
}

test('retains an early prompt and invokes it synchronously only on request', async () => {
    const { api, events } = browser();
    const event = installEvent();
    events.get('beforeinstallprompt')(event);
    assert.equal(event.prevented, true);
    assert.equal(event.calls, 0);
    assert.equal(api.getSnapshot().isPromptAvailable, true);
    const result = api.triggerNativePrompt();
    assert.equal(event.calls, 1);
    assert.equal(api.getSnapshot().isPromptAvailable, false);
    assert.equal(await result, 'ACCEPTED');
    assert.equal(api.getSnapshot().isInstalled, true);
    assert.equal(await api.triggerNativePrompt(), 'UNAVAILABLE');
    assert.equal(event.calls, 1);
});

test('dismissal consumes the prompt without claiming installation; a fresh event allows retry', async () => {
    const { api, events } = browser();
    const first = installEvent('dismissed');
    events.get('beforeinstallprompt')(first);
    assert.equal(await api.triggerNativePrompt(), 'DISMISSED');
    assert.equal(api.getSnapshot().isInstalled, false);
    assert.equal(api.getSnapshot().isPromptAvailable, false);
    assert.equal(await api.triggerNativePrompt(), 'UNAVAILABLE');
    events.get('beforeinstallprompt')(installEvent());
    assert.equal(await api.triggerNativePrompt(), 'ACCEPTED');
});

test('no captured event safely returns unavailable', async () => {
    assert.equal(await browser().api.triggerNativePrompt(), 'UNAVAILABLE');
});

for (const phase of ['prompt sync', 'prompt async', 'choice']) {
    test(`a ${phase} failure consumes the event and does not claim success`, async () => {
        const { api, events } = browser();
        const event = installEvent();
        if (phase === 'prompt sync') event.prompt = () => { throw new Error('private browser detail'); };
        if (phase === 'prompt async') event.prompt = async () => { throw new Error('private browser detail'); };
        if (phase === 'choice') event.userChoice = Promise.resolve().then(() => { throw new Error('private browser detail'); });
        events.get('beforeinstallprompt')(event);
        assert.equal(await api.triggerNativePrompt(), 'FAILED');
        assert.equal(api.getSnapshot().isInstalled, false);
        assert.equal(api.getSnapshot().isPromptAvailable, false);
        assert.equal(await api.triggerNativePrompt(), 'UNAVAILABLE');
    });
}

test('a second click cannot open another prompt while a dialog is active', async () => {
    const { api, events } = browser();
    let resolveChoice;
    const first = installEvent();
    first.userChoice = new Promise(resolve => { resolveChoice = resolve; });
    events.get('beforeinstallprompt')(first);
    const pending = api.triggerNativePrompt();
    const second = installEvent();
    events.get('beforeinstallprompt')(second);
    assert.equal(api.getSnapshot().isPromptAvailable, false);
    assert.equal(await api.triggerNativePrompt(), 'UNAVAILABLE');
    assert.equal(second.calls, 0);
    resolveChoice({ outcome: 'accepted' });
    assert.equal(await pending, 'ACCEPTED');
    assert.equal(api.getSnapshot().isPromptAvailable, false);
});

test('display mode and iOS standalone take precedence over prompt availability', () => {
    for (const instance of [browser({}, true), browser({ standalone: true })]) {
        const event = installEvent();
        instance.events.get('beforeinstallprompt')(event);
        assert.equal(instance.api.getSnapshot().isInstalled, true);
        assert.equal(instance.api.getSnapshot().isPromptAvailable, false);
        assert.equal(event.calls, 0);
    }
});

test('appinstalled clears the deferred event and notifies an open guide', async () => {
    const { api, events } = browser();
    const snapshots = [];
    const id = api.subscribe({ invokeMethodAsync: async (method, state) => {
        assert.equal(method, 'InstallStateChanged');
        snapshots.push(state);
    } });
    events.get('beforeinstallprompt')(installEvent());
    events.get('appinstalled')();
    assert.equal(snapshots[0].isPromptAvailable, true);
    assert.equal(snapshots[1].isInstalled, true);
    assert.equal(snapshots[1].isPromptAvailable, false);
    assert.equal(await api.triggerNativePrompt(), 'UNAVAILABLE');
    api.unsubscribe(id);
    events.get('appinstalled')();
    assert.equal(snapshots.length, 2);
});

test('display mode changes notify the guide', () => {
    const { api, media, events } = browser();
    const snapshots = [];
    api.subscribe({ invokeMethodAsync: async (_, state) => snapshots.push(state) });
    media.matches = true;
    events.get('media:change')();
    assert.equal(snapshots.at(-1).isInstalled, true);
});

test('disposed subscribers cannot break installation or other subscribers', async () => {
    const { api, events } = browser();
    let goodCalls = 0;
    let rejectedCalls = 0;
    api.subscribe({ invokeMethodAsync: () => { throw new Error('disposed'); } });
    api.subscribe({ invokeMethodAsync: async () => { rejectedCalls++; throw new Error('disposed'); } });
    api.subscribe({ invokeMethodAsync: async () => { goodCalls++; } });
    events.get('beforeinstallprompt')(installEvent());
    await new Promise(setImmediate);
    events.get('appinstalled')();
    assert.equal(goodCalls, 2);
    assert.equal(rejectedCalls, 1);
});

test('missing matchMedia falls back to manual installation', () => {
    const { api } = browser({}, false, false);
    assert.equal(api.getSnapshot().isInstalled, false);
    assert.equal(api.getSnapshot().isPromptAvailable, false);
});
