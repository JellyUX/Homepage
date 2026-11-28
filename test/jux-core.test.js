import { describe, it, expect, afterEach, vi } from 'vitest';
import { readdirSync, readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import juxCore from '../src/Jellyfin.Plugin.JuxHomepage/Web/jux-core.js';

const { escHtml, cssUrl, iconName, cached, getItem, getIncludedIn, observeCardImages, errorHtml, showError } = juxCore;

// E2-04: Jellyfin 10.11 keeps a hidden home view, with its own JellyUX panes, when a new address loads
// another one (#/home?tab=4); a tab must fill the pane of the view on screen.
describe('homePane', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('finds the pane of the home view on screen, not the one of a hidden view before it', () => {
        document.body.innerHTML =
            '<div class="page homePage hide"><div id="jux-tab-statistics" data-view="old"></div></div>' +
            '<div class="page homePage"><div id="jux-tab-statistics" data-view="shown"></div></div>';

        expect(window.JuxCore.homePane('jux-tab-statistics').dataset.view).toBe('shown');
    });

    it('falls back to the first element of the id outside a home view', () => {
        document.body.innerHTML = '<div id="jux-tab-history-movies" data-view="only"></div>';

        expect(window.JuxCore.homePane('jux-tab-history-movies').dataset.view).toBe('only');
        expect(window.JuxCore.homePane('missing')).toBeNull();
    });
});

describe('escHtml (F-35)', () => {
    it('escapes ampersands, angle brackets, double quotes and apostrophes', () => {
        expect(escHtml('<b>Tom & "Jerry"</b>')).toBe('&lt;b&gt;Tom &amp; &quot;Jerry&quot;&lt;/b&gt;');
        expect(escHtml("L'Odyssée")).toBe('L&#39;Odyssée');
    });

    it('keeps a single-quoted attribute closed on an apostrophe', () => {
        const div = document.createElement('div');
        div.innerHTML = "<span title='" + escHtml("x' onmouseover='alert(1)") + "'></span>";

        expect(div.firstChild.getAttribute('onmouseover')).toBeNull();
        expect(div.firstChild.getAttribute('title')).toBe("x' onmouseover='alert(1)");
    });

    it('returns an empty string for nullish input and keeps zero', () => {
        expect(escHtml('')).toBe('');
        expect(escHtml(null)).toBe('');
        expect(escHtml(undefined)).toBe('');
        expect(escHtml(0)).toBe('0');
    });
});

describe('cssUrl (F-35)', () => {
    it('encodes parentheses, quotes and spaces so the url() token stays closed', () => {
        expect(cssUrl("/Items/1/Images/Primary?tag=a(b)'c\" d")).toBe('url("/Items/1/Images/Primary?tag=a%28b%29%27c%22%20d")');
    });

    it('keeps existing percent escapes', () => {
        expect(cssUrl('/img/a%20b.jpg')).toBe('url("/img/a%20b.jpg")');
    });

    it('applies as a single background image in the DOM', () => {
        const el = document.createElement('div');
        el.style.backgroundImage = cssUrl('/x/a)b.jpg');

        expect(el.style.backgroundImage).toContain('a%29b.jpg');
    });
});

describe('iconName (F-35)', () => {
    it('accepts Material ligature names', () => {
        expect(iconName('bookmark_border')).toBe('bookmark_border');
    });

    it('falls back on anything that could add classes or attributes', () => {
        expect(iconName('info" onclick="x')).toBe('info');
        expect(iconName('a b')).toBe('info');
        expect(iconName(undefined, 'movie')).toBe('movie');
    });
});

describe('cached', () => {
    it('sends a request once per item and key, and again for another item', () => {
        let calls = 0;
        const request = () => { calls += 1; return Promise.resolve(calls); };

        cached('a', 'item', request);
        cached('a', 'item', request);
        cached('b', 'item', request);

        expect(calls).toBe(2);
    });

    it('lets collections and the breadcrumb share one getItem and one Included In per item', () => {
        window.ApiClient = {
            getUrl: path => path,
            getItem: vi.fn().mockResolvedValue({ Type: 'Movie' }),
            getJSON: vi.fn().mockResolvedValue([])
        };

        getItem('user1', 'shared1');
        getIncludedIn('shared1');
        getItem('user1', 'shared1');
        getIncludedIn('shared1');

        expect(window.ApiClient.getItem).toHaveBeenCalledTimes(1);
        expect(window.ApiClient.getJSON).toHaveBeenCalledTimes(1);
        expect(window.ApiClient.getJSON).toHaveBeenCalledWith('JuxHomepage/Collections/IncludedIn/shared1');
        delete window.ApiClient;
    });

    // R11 (phase 06): a failed request is not kept, so the next look at the same item asks again.
    it('asks again for an item after a failure', async () => {
        let calls = 0;
        const request = () => { calls += 1; return calls === 1 ? Promise.reject(new Error('down')) : Promise.resolve(calls); };

        await expect(cached('f1', 'item', request)).rejects.toThrow('down');
        await expect(cached('f1', 'item', request)).resolves.toBe(2);
        expect(calls).toBe(2);
    });

    // R11 (phase 06, BKL-39 sisters): Included In gives up on a silent server and is asked again after.
    it('gives up on a silent Included In after the request delay', async () => {
        vi.useFakeTimers();
        window.ApiClient = { getUrl: (path) => path, getJSON: vi.fn().mockReturnValueOnce(new Promise(() => {})).mockResolvedValue([]) };

        const silent = expect(getIncludedIn('silent1')).rejects.toThrow('No answer');
        await vi.advanceTimersByTimeAsync(15000);
        await silent;
        await expect(getIncludedIn('silent1')).resolves.toEqual([]);
        delete window.ApiClient;
        vi.useRealTimers();
    });
});

describe('getStatistics (Annexe.a)', () => {
    afterEach(() => {
        vi.useRealTimers();
        delete window.ApiClient;
    });

    function client(getJSON) {
        window.ApiClient = { getUrl: (route, query) => route + '?userId=' + query.userId, getJSON };
        return getJSON;
    }

    it('serves the History tiles and the Statistics tab with one request for a minute', async () => {
        vi.useFakeTimers();
        const getJSON = client(vi.fn().mockResolvedValue({ MoviesWatched: 3 }));

        const history = await juxCore.getStatistics('stats1');
        const statistics = await juxCore.getStatistics('stats1');
        expect(getJSON).toHaveBeenCalledTimes(1);
        expect(getJSON).toHaveBeenCalledWith('JuxHomepage/Statistics?userId=stats1');
        expect(statistics).toBe(history);

        vi.advanceTimersByTime(60000);
        await juxCore.getStatistics('stats1');
        expect(getJSON).toHaveBeenCalledTimes(2);
    });

    it('asks again after a failure, and for another user', async () => {
        const getJSON = client(vi.fn().mockRejectedValueOnce(new Error('down')).mockResolvedValue({}));

        await expect(juxCore.getStatistics('stats2')).rejects.toThrow('down');
        await juxCore.getStatistics('stats2');
        await juxCore.getStatistics('stats3');

        expect(getJSON.mock.calls.map((c) => c[0])).toEqual([
            'JuxHomepage/Statistics?userId=stats2', 'JuxHomepage/Statistics?userId=stats2', 'JuxHomepage/Statistics?userId=stats3']);
    });

    // BKL-39: a server that never answers fails the request after the delay, and the next call asks again.
    it('gives up on a silent server after the request delay', async () => {
        vi.useFakeTimers();
        const getJSON = client(vi.fn().mockReturnValueOnce(new Promise(() => {})).mockResolvedValue({}));

        const silent = expect(juxCore.getStatistics('stats4')).rejects.toThrow('No answer');
        await vi.advanceTimersByTimeAsync(15000);
        await silent;
        await juxCore.getStatistics('stats4');
        expect(getJSON).toHaveBeenCalledTimes(2);
    });
});

describe('observeCardImages (F-10, F-35)', () => {
    const originalObserver = globalThis.IntersectionObserver;
    let observers = [];

    afterEach(() => {
        globalThis.IntersectionObserver = originalObserver;
        observers = [];
    });

    function installObserver() {
        globalThis.IntersectionObserver = class {
            constructor(callback) { this.callback = callback; this.targets = []; this.disconnected = false; observers.push(this); }
            observe(el) { this.targets.push(el); }
            unobserve(el) { this.targets = this.targets.filter(t => t !== el); }
            disconnect() { this.disconnected = true; this.targets = []; }
        };
    }

    function cards(count) {
        const container = document.createElement('div');
        container.innerHTML = Array.from({ length: count }, (_, i) =>
            '<div class="cardImageContainer lazy" data-src="/Items/' + i + '/Images/Primary"></div>').join('');
        return container;
    }

    it('applies only the images of cards that come into view', () => {
        installObserver();
        const container = cards(100);

        observeCardImages(container);
        const visible = observers[0].targets.slice(0, 10);
        observers[0].callback(visible.map(target => ({ target, isIntersecting: true })));

        expect(container.querySelectorAll('.cardImageContainer:not(.lazy)').length).toBe(10);
        expect(visible[0].style.backgroundImage).toContain('/Items/0/Images/Primary');
        expect(observers[0].targets.length).toBe(90);
    });

    it('drops the observer of the previous render of the same container', () => {
        installObserver();
        const container = cards(3);

        observeCardImages(container);
        container.innerHTML = cards(2).innerHTML;
        observeCardImages(container);

        expect(observers[0].disconnected).toBe(true);
        expect(observers[1].targets.length).toBe(2);
    });

    it('applies every image at once without IntersectionObserver', () => {
        globalThis.IntersectionObserver = undefined;
        const container = cards(3);

        observeCardImages(container);

        expect(container.querySelectorAll('.cardImageContainer.lazy').length).toBe(0);
    });
});

describe('error state (F-40)', () => {
    it('names what failed, says what to do and offers a native raised retry button', () => {
        document.documentElement.lang = 'en';
        const div = document.createElement('div');
        div.innerHTML = errorHtml({ name: '<Watchlist>' });

        expect(div.querySelector('[role="alert"]')).not.toBeNull();
        expect(div.querySelector('.jux-error-title').textContent).toBe('Couldn’t load <Watchlist>');
        expect(div.querySelector('.jux-error-subtitle').textContent).toContain('try again');
        expect(div.querySelector('button.raised.emby-button.jux-error-retry').textContent).toBe('Retry');
    });

    it('renders one line without subtitle inside a home section, in French', () => {
        document.documentElement.lang = 'fr-FR';
        const div = document.createElement('div');
        div.innerHTML = errorHtml({ compact: true });

        expect(div.querySelector('.jux-error-state-compact .jux-error-title').textContent).toBe('Impossible de charger cette section.');
        expect(div.querySelector('.jux-error-subtitle')).toBeNull();
        expect(div.querySelector('.jux-error-retry').textContent).toBe('Réessayer');
        document.documentElement.lang = 'en';
    });

    it('calls onRetry once and disables the button', () => {
        const container = document.createElement('div');
        const onRetry = vi.fn();
        showError(container, { name: 'History', onRetry });

        const button = container.querySelector('.jux-error-retry');
        button.click();
        button.click();

        expect(onRetry).toHaveBeenCalledTimes(1);
        expect(button.disabled).toBe(true);
    });
});

describe('turned off for this user (F-36)', () => {
    afterEach(() => {
        delete window.ApiClient;
        window.sessionStorage.clear();
    });

    it('remembers the answer per user for the session, and unknown means on', () => {
        window.ApiClient = { getCurrentUserId: () => 'alice' };
        expect(juxCore.isOffForUser()).toBe(false);

        juxCore.setUserEnabled('alice', false);
        expect(juxCore.isOffForUser()).toBe(true);
        window.ApiClient = { getCurrentUserId: () => 'bob' };
        expect(juxCore.isOffForUser()).toBe(false);

        window.ApiClient = { getCurrentUserId: () => 'alice' };
        juxCore.setUserEnabled('alice', true);
        expect(juxCore.isOffForUser()).toBe(false);
    });
});

describe('labels (F-64)', () => {
    afterEach(() => {
        delete window.JuxI18n.de;
        document.documentElement.lang = '';
    });

    it('falls back to English for a language without a dictionary, then reads it once one is served', () => {
        document.documentElement.lang = 'de-DE';
        expect(juxCore.resolveLang()).toBe('en');
        expect(juxCore.t('client.list.more')).toBe('Load more');

        window.JuxI18n.de = { 'client.list.more': 'Mehr laden' };

        expect(juxCore.resolveLang()).toBe('de');
        expect(juxCore.t('client.list.more')).toBe('Mehr laden');
        // A key the German file lacks still reads in English.
        expect(juxCore.labels('list').search).toBe('Search');
    });

    it('fills placeholders and reads the language of another document', () => {
        expect(juxCore.t('client.list.count', { shown: 50, total: 120 }, 'fr')).toBe('50 sur 120');
        expect(juxCore.t('client.unknown.key')).toBe('client.unknown.key');
    });

    it('builds the labels of a scope once, and again when another dictionary is served (Annexe.a)', () => {
        const first = juxCore.labels('list', 'de');
        expect(juxCore.labels('list', 'de')).toBe(first);

        window.JuxI18n.de = { 'client.list.more': 'Mehr laden' };

        const served = juxCore.labels('list', 'de');
        expect(served).not.toBe(first);
        expect(served.more).toBe('Mehr laden');
        expect(juxCore.labels('list', 'de')).toBe(served);

        window.JuxI18n.de = { 'client.list.more': 'Weitere laden' };
        expect(juxCore.labels('list', 'de').more).toBe('Weitere laden');
    });

    it('leaves no label dictionary in the client scripts', () => {
        const web = resolve(__dirname, '../src/Jellyfin.Plugin.JuxHomepage/Web');
        const offenders = readdirSync(web)
            .filter((file) => /^jux-.*\.js$/.test(file))
            .filter((file) => /\b(en|fr): \{|=== 'fr'|labelFr/.test(readFileSync(resolve(web, file), 'utf8')));
        expect(offenders).toEqual([]);
    });
});

describe('onDomMutation (QUAL-04)', () => {
    const flush = () => new Promise(resolve => setTimeout(resolve, 0));
    let created = 0;
    const Native = window.MutationObserver;

    afterEach(() => {
        window.MutationObserver = Native;
        created = 0;
        document.body.innerHTML = '';
        location.hash = '';
        delete window.ApiClient;
        window.sessionStorage.clear();
    });

    function countObservers() {
        window.MutationObserver = class extends Native {
            constructor(callback) {
                super(callback);
                created++;
            }
        };
    }

    it('serves every subscriber from one observer, a throwing one included, and disconnects when none is left', async () => {
        countObservers();
        const errors = vi.spyOn(console, 'error').mockImplementation(() => {});
        const first = vi.fn(() => { throw new Error('boom'); });
        const second = vi.fn();
        const offFirst = juxCore.onDomMutation(first);
        const offSecond = juxCore.onDomMutation(second);

        document.body.appendChild(document.createElement('div'));
        await flush();
        expect(created).toBe(1);
        expect(first).toHaveBeenCalledTimes(1);
        expect(second).toHaveBeenCalledTimes(1);
        expect(second.mock.calls[0][0][0].addedNodes).toHaveLength(1);

        offFirst();
        offSecond();
        document.body.appendChild(document.createElement('div'));
        await flush();
        expect(second).toHaveBeenCalledTimes(1);
        errors.mockRestore();
    });

    it('lets several detail-page modules share that observer', async () => {
        countObservers();
        window.ApiClient = { getCurrentUserId: () => 's1' };
        window.sessionStorage.setItem('jux-user-off:s1', '0');
        location.hash = '#/details?id=ab12';
        const modules = [vi.fn(), vi.fn(), vi.fn()];
        const syncs = modules.map((onChange) => juxCore.watchDetailPages(onChange));
        await flush();

        document.body.appendChild(document.createElement('div'));
        await flush();
        expect(created).toBe(1);
        modules.forEach((onChange) => expect(onChange).toHaveBeenCalledTimes(2));

        location.hash = '#/home';
        syncs.forEach((sync) => sync());
        document.body.appendChild(document.createElement('div'));
        await flush();
        modules.forEach((onChange) => expect(onChange).toHaveBeenCalledTimes(2));
    });
});

describe('runInFlight (QUAL-04)', () => {
    it('starts once per id while in flight, again for a newer id, and clears only its own mark', async () => {
        const el = document.createElement('div');
        let resolveFirst;
        const start = vi.fn(() => new Promise((resolve) => { resolveFirst = resolve; }));

        const first = juxCore.runInFlight(el, 'juxPending', 'a', start);
        expect(juxCore.runInFlight(el, 'juxPending', 'a', start)).toBeNull();
        expect(start).toHaveBeenCalledTimes(1);

        let resolveNewer;
        const newer = juxCore.runInFlight(el, 'juxPending', 'b', () => new Promise((resolve) => { resolveNewer = resolve; }));
        resolveFirst();
        await first;
        expect(el.dataset.juxPending).toBe('b');
        resolveNewer();
        await newer;
        expect(el.dataset.juxPending).toBeUndefined();
    });

    it('clears the mark when start throws', () => {
        const el = document.createElement('div');
        expect(() => juxCore.runInFlight(el, 'juxPending', 'a', () => { throw new Error('boom'); })).toThrow('boom');
        expect(el.dataset.juxPending).toBeUndefined();
    });
});

describe('fetchWithTimeout (FIAB-08)', () => {
    afterEach(() => {
        vi.useRealTimers();
    });

    it('answers with the server, and rejects once the limit passes without an answer', async () => {
        vi.useFakeTimers();
        const fast = { getJSON: vi.fn().mockResolvedValue({ ok: 1 }) };
        await expect(juxCore.fetchWithTimeout(fast, 'a')).resolves.toEqual({ ok: 1 });
        expect(vi.getTimerCount()).toBe(0);

        let answer;
        const silent = { getJSON: vi.fn(() => new Promise((resolve) => { answer = resolve; })) };
        const pending = juxCore.fetchWithTimeout(silent, 'b');
        const outcome = pending.then(() => 'answered', (err) => err.message);
        await vi.advanceTimersByTimeAsync(15000);
        answer({ late: true });

        expect(await outcome).toBe('No answer within 15000 ms: b');
    });

    it('passes a failed request through, a synchronous throw included', async () => {
        const failing = { getJSON: vi.fn().mockRejectedValue(new Error('500')) };
        const throwing = { getJSON: () => { throw new Error('offline'); } };
        await expect(juxCore.fetchWithTimeout(failing, 'c')).rejects.toThrow('500');
        await expect(juxCore.fetchWithTimeout(throwing, 'd')).rejects.toThrow('offline');
    });
});

describe('turned off for this user, on a detail page opened directly (H-09)', () => {
    const flush = () => new Promise((resolve) => setTimeout(resolve, 0));
    const mutate = async () => { document.body.appendChild(document.createElement('div')); await flush(); };

    // JuxCore remembers per user, for the page's life, a state it could not read: a test that needs
    // a fresh user passes its own id.
    function signIn(getJSON, userId = 'h1') {
        window.sessionStorage.clear();
        window.ApiClient = { getCurrentUserId: () => userId, getUrl: (path) => path, getJSON };
        location.hash = '#/details?id=ab901';
    }

    afterEach(() => {
        location.hash = '';
        delete window.ApiClient;
        window.sessionStorage.clear();
        document.body.innerHTML = '';
    });

    it('reads UserSettings once when no other answer is coming, and arms nothing for a user who turned JellyUX off', async () => {
        const getJSON = vi.fn().mockResolvedValue({ Enabled: false, Sections: [] });
        signIn(getJSON);
        const modules = [vi.fn(), vi.fn(), vi.fn()];
        modules.forEach((onChange) => juxCore.watchDetailPages(onChange));
        await flush();
        await mutate();

        modules.forEach((onChange) => expect(onChange).not.toHaveBeenCalled());
        expect(getJSON.mock.calls.map((c) => c[0])).toEqual(['JuxHomepage/UserSettings']);
    });

    it('waits for the answer another module already asked for, without a request of its own', async () => {
        const getJSON = vi.fn();
        signIn(getJSON);
        let answer;
        juxCore.reportUserStateRequest('h1', new Promise((resolve) => { answer = resolve; })
            .then(() => juxCore.setUserEnabled('h1', true)));
        const onChange = vi.fn();
        juxCore.watchDetailPages(onChange);
        await flush();
        expect(onChange).not.toHaveBeenCalled();

        answer();
        await flush();
        expect(onChange).toHaveBeenCalledTimes(1);
        expect(getJSON).not.toHaveBeenCalled();
    });

    it('asks a registered provider before reading UserSettings, and reads it only when no provider sent a request', async () => {
        const getJSON = vi.fn().mockResolvedValue({ Enabled: true, Sections: [] });
        signIn(getJSON);
        // JuxCore keeps its providers for the page's life: this one stops answering after the test.
        let active = true;
        const provider = vi.fn((userId) => active && juxCore.reportUserStateRequest(userId, Promise.resolve().then(() => juxCore.setUserEnabled(userId, true))));
        juxCore.provideUserState(provider);
        const onChange = vi.fn();
        juxCore.watchDetailPages(onChange);
        await flush();

        expect(provider).toHaveBeenCalledWith('h1');
        expect(getJSON).not.toHaveBeenCalled();
        expect(onChange).toHaveBeenCalledTimes(1);
        active = false;
    });

    it('reads UserSettings once per tab when it fails, however many mutations follow (R11)', async () => {
        const getJSON = vi.fn().mockRejectedValue(new Error('502'));
        signIn(getJSON);
        vi.spyOn(console, 'error').mockImplementation(() => {});
        const onChange = vi.fn();
        juxCore.watchDetailPages(onChange);
        await flush();
        for (let i = 0; i < 5; i++) {
            await mutate();
        }

        expect(getJSON).toHaveBeenCalledTimes(1);
        expect(onChange).toHaveBeenCalledTimes(6);
        vi.restoreAllMocks();
    });

    it('runs a module once when the answer arrives, not once per mutation that waited for it (R11)', async () => {
        signIn(vi.fn(), 'h3');
        let answer;
        juxCore.reportUserStateRequest('h3', new Promise((resolve) => { answer = resolve; })
            .then(() => juxCore.setUserEnabled('h3', true)));
        const onChange = vi.fn();
        juxCore.watchDetailPages(onChange);
        await flush();
        for (let i = 0; i < 20; i++) {
            await mutate();
        }

        answer();
        await flush();
        expect(onChange).toHaveBeenCalledTimes(1);
    });

    it('leaves the detail page when an off answer arrives after the modules armed', async () => {
        signIn(vi.fn());
        juxCore.setUserEnabled('h1', true);
        const onChange = vi.fn();
        const onLeave = vi.fn();
        juxCore.watchDetailPages(onChange, onLeave);
        await flush();
        expect(onChange).toHaveBeenCalledTimes(1);

        juxCore.setUserEnabled('h1', false);
        await flush();
        await mutate();
        expect(onLeave).toHaveBeenCalled();
        expect(onChange).toHaveBeenCalledTimes(1);
    });
});

describe('error state without labels (Annexe.b)', () => {
    it('renders a retry button instead of throwing when the error labels are missing', () => {
        const dictionaries = window.JuxI18n;
        window.JuxI18n = {};
        try {
            const html = errorHtml({ name: 'Watchlist' });
            expect(html).toContain('jux-error-retry');
        } finally {
            window.JuxI18n = dictionaries;
        }
    });
});

// PERF-10.b (DR-012): what index.html names in data-jux-later is added after the window load event.
describe('loadLater (PERF-10.b)', () => {
    afterEach(() => {
        document.querySelectorAll('[data-test-later]').forEach((e) => e.remove());
    });

    it('adds a stylesheet as a link and a script in order, ignoring blanks', () => {
        window.JuxCore.loadLater('../JuxHomepage/jux-ui.css?v=k  ../JuxHomepage/jux-rest.js?v=k&f=9.10');

        const link = document.head.querySelector('link[href="../JuxHomepage/jux-ui.css?v=k"]');
        const script = document.body.querySelector('script[src="../JuxHomepage/jux-rest.js?v=k&f=9.10"]');
        expect(link.rel).toBe('stylesheet');
        expect(script.async).toBe(false);
        link.setAttribute('data-test-later', '');
        script.setAttribute('data-test-later', '');
    });
});

// T2 (DR-037): the first page of each JellyUX tab is read when the browser idles after the home page,
// kept for the user and language it was read for, and used once by the first opening of the tab.
describe('tab data read ahead (T2)', () => {
    const URL = 'JuxHomepage/Watchlist/Items?userId=ahead1';

    function client(userId, getJSON) {
        window.ApiClient = { getCurrentUserId: () => userId, getUrl: (route, query) => route + '?userId=' + query.userId, getJSON };
        return getJSON;
    }

    afterEach(() => {
        juxCore.forgetAhead();
        vi.useRealTimers();
        delete window.ApiClient;
        document.documentElement.lang = '';
        document.documentElement.className = '';
        document.body.innerHTML = '';
        window.location.hash = '';
    });

    it('hands the answer read ahead to one reader, then nothing', async () => {
        const getJSON = client('ahead1', vi.fn().mockResolvedValue({ Items: [1] }));

        juxCore.readAhead(URL);
        juxCore.readAhead(URL);

        expect(getJSON).toHaveBeenCalledTimes(1);
        await expect(juxCore.takeAhead(URL)).resolves.toEqual({ Items: [1] });
        expect(juxCore.takeAhead(URL)).toBeNull();
        expect(juxCore.takeAhead('JuxHomepage/Other?userId=ahead1')).toBeNull();
    });

    it('keeps nothing for another user, another language, or after five minutes', () => {
        vi.useFakeTimers();
        document.documentElement.lang = 'en';
        client('ahead1', vi.fn().mockResolvedValue({}));

        juxCore.readAhead(URL);
        client('ahead2', vi.fn());
        expect(juxCore.takeAhead(URL)).toBeNull();

        client('ahead1', vi.fn().mockResolvedValue({}));
        juxCore.readAhead(URL);
        document.documentElement.lang = 'fr';
        expect(juxCore.takeAhead(URL)).toBeNull();

        juxCore.readAhead(URL);
        vi.advanceTimersByTime(300000);
        expect(juxCore.takeAhead(URL)).toBeNull();
    });

    it('reads nothing without a user and keeps no failure', async () => {
        const none = client(null, vi.fn());
        juxCore.readAhead(URL);
        expect(none).not.toHaveBeenCalled();

        client('ahead1', vi.fn().mockRejectedValue(new Error('down')));
        juxCore.readAhead(URL);
        await Promise.resolve();
        await Promise.resolve();
        expect(juxCore.takeAhead(URL)).toBeNull();
    });

    // R11: scrolling a touch screen starts on a card; only what the page is told changes the reserve.
    it('keeps what was read ahead when a card is pressed', () => {
        client('ahead1', vi.fn().mockResolvedValue({}));
        document.body.innerHTML = '<div class="card"><button id="inside"></button></div>';

        juxCore.readAhead(URL);
        document.getElementById('inside').dispatchEvent(new Event('pointerdown', { bubbles: true }));

        expect(juxCore.takeAhead(URL)).not.toBeNull();
    });

    it('drops what was read ahead when the page leaves the home route', () => {
        client('ahead1', vi.fn().mockResolvedValue({}));

        juxCore.readAhead(URL);
        window.location.hash = '#/home?tab=2';
        window.dispatchEvent(new Event('hashchange'));
        expect(juxCore.takeAhead(URL)).not.toBeNull();

        juxCore.readAhead(URL);
        window.location.hash = '#/details?id=1';
        window.dispatchEvent(new Event('hashchange'));
        expect(juxCore.takeAhead(URL)).toBeNull();
    });

    it('serves the Statistics route from the answer read ahead', async () => {
        const getJSON = client('ahead5', vi.fn().mockResolvedValue({ MoviesWatched: 9 }));

        juxCore.readAhead('JuxHomepage/Statistics?userId=ahead5');
        await expect(juxCore.getStatistics('ahead5')).resolves.toEqual({ MoviesWatched: 9 });

        expect(getJSON).toHaveBeenCalledTimes(1);
    });

    it('reads the Statistics route ahead unless the answer of the last minute is held', async () => {
        const getJSON = client('ahead8', vi.fn().mockResolvedValue({}));

        juxCore.readStatisticsAhead();
        expect(getJSON.mock.calls.map((c) => c[0])).toEqual(['JuxHomepage/Statistics?userId=ahead8']);

        await juxCore.getStatistics('ahead8');
        juxCore.readStatisticsAhead();
        expect(getJSON).toHaveBeenCalledTimes(1);
    });

    // R11: the server brings its tab caches up to date two seconds after a play or a mark (TabCachesUpdateListener).
    it('waits three seconds after the home page is shown, counted from the last time it was', () => {
        vi.useFakeTimers();
        client('ahead9', vi.fn().mockResolvedValue({}));
        window.location.hash = '#/home';
        const reader = vi.fn();
        juxCore.readTabsAhead(reader);

        juxCore.homeShown();
        vi.advanceTimersByTime(2000);
        juxCore.homeShown();
        vi.advanceTimersByTime(2900);
        expect(reader).not.toHaveBeenCalled();

        vi.advanceTimersByTime(400);
        expect(reader).toHaveBeenCalledTimes(1);
    });

    it('waits for the browser to idle where it can say so', () => {
        vi.useFakeTimers();
        client('ahead9', vi.fn().mockResolvedValue({}));
        window.location.hash = '#/home';
        const idle = [];
        window.requestIdleCallback = vi.fn((callback, options) => { idle.push([callback, options]); });
        const reader = vi.fn();
        juxCore.readTabsAhead(reader);

        juxCore.homeShown();
        vi.advanceTimersByTime(5000);
        expect(reader).not.toHaveBeenCalled();
        expect(idle).toHaveLength(1);
        expect(idle[0][1]).toEqual({ timeout: 2000 });

        idle[0][0]();
        expect(reader).toHaveBeenCalledTimes(1);
        delete window.requestIdleCallback;
    });

    // /code-review of phase 15: an idle callback queued before the page said it changed must not read.
    it('drops an idle read the home page outdated before it ran', () => {
        vi.useFakeTimers();
        client('ahead12', vi.fn().mockResolvedValue({}));
        window.location.hash = '#/home';
        const idle = [];
        window.requestIdleCallback = vi.fn((callback) => { idle.push(callback); });
        const reader = vi.fn();
        juxCore.readTabsAhead(reader);

        juxCore.homeShown();
        vi.advanceTimersByTime(3000);
        expect(idle).toHaveLength(1);
        juxCore.homeShown();
        idle[0]();
        expect(reader).not.toHaveBeenCalled();

        vi.advanceTimersByTime(3000);
        expect(idle).toHaveLength(2);
        idle[1]();
        expect(reader).toHaveBeenCalledTimes(1);
        delete window.requestIdleCallback;
    });

    // A route change made with history.pushState raises no hashchange: the page content changing tells it.
    it('drops what was read ahead when the page content changes off the home route', async () => {
        client('ahead1', vi.fn().mockResolvedValue({}));
        window.location.hash = '#/home';
        juxCore.readAhead(URL);

        document.body.appendChild(document.createElement('div'));
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(juxCore.takeAhead(URL)).not.toBeNull();

        juxCore.readAhead(URL);
        window.history.pushState({}, '', '#/details?id=1');
        document.body.appendChild(document.createElement('div'));
        await new Promise((resolve) => setTimeout(resolve, 0));
        expect(juxCore.takeAhead(URL)).toBeNull();
    });

    it('reads no tab ahead for a user who turned JellyUX off', () => {
        vi.useFakeTimers();
        client('ahead10', vi.fn());
        window.location.hash = '#/home';
        juxCore.setUserEnabled('ahead10', false);
        const reader = vi.fn();
        juxCore.readTabsAhead(reader);

        juxCore.homeShown();
        vi.advanceTimersByTime(5000);

        expect(reader).not.toHaveBeenCalled();
        juxCore.setUserEnabled('ahead10', true);
    });

    it('holds a Statistics answer read ahead for a minute from its reading, not from its use', async () => {
        vi.useFakeTimers();
        const getJSON = client('ahead11', vi.fn().mockResolvedValue({}));

        juxCore.readStatisticsAhead();
        await vi.advanceTimersByTimeAsync(50000);
        await juxCore.getStatistics('ahead11');
        expect(getJSON).toHaveBeenCalledTimes(1);

        await vi.advanceTimersByTimeAsync(20000);
        await juxCore.getStatistics('ahead11');
        expect(getJSON).toHaveBeenCalledTimes(2);
    });

    // The Statistics answer was already allowed to be a minute old (Annexe.a): one read ahead is no older.
    it('does not serve a Statistics answer read ahead more than a minute ago', async () => {
        vi.useFakeTimers();
        const getJSON = client('ahead13', vi.fn().mockResolvedValue({}));

        juxCore.readStatisticsAhead();
        await vi.advanceTimersByTimeAsync(61000);
        await juxCore.getStatistics('ahead13');

        expect(getJSON).toHaveBeenCalledTimes(2);
    });

    it('runs the tab readers once the home page is shown and the browser idles, each time it is shown', () => {
        vi.useFakeTimers();
        client('ahead6', vi.fn().mockResolvedValue({}));
        window.location.hash = '#/home';
        const reader = vi.fn();

        juxCore.readTabsAhead(reader);
        vi.advanceTimersByTime(5000);
        expect(reader).not.toHaveBeenCalled();

        juxCore.homeShown();
        expect(reader).not.toHaveBeenCalled();
        vi.advanceTimersByTime(5000);
        expect(reader).toHaveBeenCalledTimes(1);

        vi.advanceTimersByTime(5000);
        expect(reader).toHaveBeenCalledTimes(1);
        juxCore.homeShown();
        juxCore.homeShown();
        vi.advanceTimersByTime(5000);
        expect(reader).toHaveBeenCalledTimes(2);
    });

    it('empties the reserve when the home page is shown again', () => {
        client('ahead1', vi.fn().mockResolvedValue({}));

        juxCore.readAhead(URL);
        juxCore.homeShown();

        expect(juxCore.takeAhead(URL)).toBeNull();
    });

    it('reads no tab ahead off the home route, on the TV layout, or without a user', () => {
        vi.useFakeTimers();
        const reader = vi.fn();
        juxCore.readTabsAhead(reader);

        client('ahead7', vi.fn());
        window.location.hash = '#/details?id=1';
        juxCore.homeShown();
        vi.advanceTimersByTime(5000);

        window.location.hash = '#/home';
        document.documentElement.className = 'layout-tv';
        juxCore.homeShown();
        vi.advanceTimersByTime(5000);

        document.documentElement.className = '';
        client(null, vi.fn());
        juxCore.homeShown();
        vi.advanceTimersByTime(5000);

        expect(reader).not.toHaveBeenCalled();
    });
});
