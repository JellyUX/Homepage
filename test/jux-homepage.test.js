import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest';
import { readFileSync } from 'node:fs';
import juxHomepage from '../src/Jellyfin.Plugin.JuxHomepage/Web/jux-homepage.js';

const { _seeAllTarget, _fallback, _isHomePage, _hasMorePages, _setupLazyLoader, _chunkState, _repairStaleChunks, _armChunkGuard, _guardFetchData, _guardGetItemsHtml, _renderHome, _keptFetchData, _loadPage, _preloadHome, _takePreload } = juxHomepage;

// Each test starts with no home kept in memory (COMPAT-11).
beforeEach(() => {
    window.JUXHomepage.forget();
});

describe('_seeAllTarget (F-56)', () => {
    const replies = {
        UserViews: { Items: [{ Id: 'lib-shows', CollectionType: 'tvshows' }, { Id: 'lib-movies', CollectionType: 'movies' }] },
        'Genres/Science%20Fiction': { Id: 'g1' },
        'Studios/Pixar': { Id: 's1' },
        'Persons/Tom%20Hanks': { Id: 'p1' }
    };
    const client = {
        serverId: () => 'srv',
        getUrl: (path) => path,
        getJSON: vi.fn((path) => Promise.resolve(replies[path]))
    };
    const target = (Route, AdditionalData) => _seeAllTarget(client, 'u1', { WidgetType: 'jux.test', Route, AdditionalData });

    beforeEach(() => client.getJSON.mockClear());

    it('links Next Up, a tag and a collection directly, never to the missing #/nextup.html', () => {
        expect(target('nextup')).toEqual({ href: '#/list?type=nextup&serverId=srv' });
        expect(target('tag', 'christmas')).toEqual({ href: '#/list?tag=christmas&serverId=srv' });
        expect(target('item', 'c1')).toEqual({ href: '#/details?id=c1&serverId=srv' });
        expect(client.getJSON).not.toHaveBeenCalled();
    });

    it.each([
        ['movies', undefined, '#/movies?topParentId=lib-movies&collectionType=movies&tab=1'],
        ['tvshows', undefined, '#/tv?topParentId=lib-shows&collectionType=tvshows&tab=1'],
        ['genre', 'Science Fiction', '#/list?genreId=g1&serverId=srv'],
        ['studio', 'Pixar', '#/list?studioId=s1&serverId=srv'],
        ['person', 'Tom Hanks', '#/details?id=p1&serverId=srv']
    ])('resolves %s by id only when the link is clicked', async (route, value, href) => {
        const seeAll = target(route, value);
        expect(client.getJSON).not.toHaveBeenCalled();

        await expect(seeAll.resolve()).resolves.toBe(href);
    });

    it('opens the JellyUX Watchlist tab', async () => {
        const tab = document.createElement('button');
        tab.id = 'jux-tabbtn-watchlist';
        tab.click = vi.fn();
        document.body.appendChild(tab);

        await expect(target('watchlist').resolve()).resolves.toBeNull();
        expect(tab.click).toHaveBeenCalledOnce();
        tab.remove();
    });

    // R11: the Modern layout of Jellyfin 12 has no tab button; its Watchlist entry is #/home?tab=2.
    it('opens the Watchlist tab by its address in the Jellyfin 12 Modern layout', async () => {
        window.juxTabModern = { isModern: () => true };

        await expect(target('watchlist').resolve()).resolves.toBe('#/home?tab=2');
        delete window.juxTabModern;
    });

    it('gives no link without a value, for a year or for an unknown route', () => {
        expect(target('genre', null)).toBeNull();
        expect(target('year', '2020')).toBeNull();
        expect(target(null)).toBeNull();
    });
});

describe('_fallback', () => {
    // _fallback reads window.JUXHomepage.originalLoadSections (set once at module load, and later
    // overwritten by config.js's own hook), not a property on the `self` argument -- `self` is only
    // forwarded as the `this` context via .call(self, ...).
    const originalHook = window.JUXHomepage.originalLoadSections;

    afterEach(() => {
        window.JUXHomepage.originalLoadSections = originalHook;
    });

    it('delegates to originalLoadSections when it is a function', () => {
        const calls = [];
        window.JUXHomepage.originalLoadSections = function (elem, apiClient, user, userSettings) {
            calls.push([this, elem, apiClient, user, userSettings]);
            return 'delegated';
        };
        const self = { marker: 'self' };

        const result = _fallback(self, 'elem', 'apiClient', 'user', 'userSettings');

        expect(result).toBe('delegated');
        expect(calls).toEqual([[self, 'elem', 'apiClient', 'user', 'userSettings']]);
    });

    it('does nothing and does not throw when originalLoadSections is not a function', () => {
        window.JUXHomepage.originalLoadSections = null;

        expect(() => _fallback({}, 'elem', 'apiClient', 'user', 'userSettings')).not.toThrow();
        expect(_fallback({}, 'elem', 'apiClient', 'user', 'userSettings')).toBeUndefined();
    });
});

describe('_isHomePage', () => {
    beforeEach(() => {
        document.body.innerHTML = '';
    });

    it('recognizes the home route via the URL hash', () => {
        window.location.hash = '#/home.html';

        expect(_isHomePage()).toBe(true);
    });

    it('returns false for an unrelated route with no home-page DOM markers', () => {
        window.location.hash = '#/movies.html';

        expect(_isHomePage()).toBe(false);
    });

    it('recognizes the home page via DOM markers even without a home-like hash', () => {
        window.location.hash = '#/';
        document.body.innerHTML = '<div class="sections"></div><div class="homePage"></div>';

        expect(_isHomePage()).toBe(true);
    });
});

describe('_hasMorePages', () => {
    it('returns true only when the response announces a later page', () => {
        expect(_hasMorePages({ Sections: [{}], HasMore: true })).toBe(true);
        expect(_hasMorePages({ Sections: [{}], HasMore: false })).toBe(false);
        expect(_hasMorePages(null)).toBe(false);
    });
});

describe('_setupLazyLoader (F-10)', () => {
    let intersect;
    const originalObserver = globalThis.IntersectionObserver;

    beforeEach(() => {
        globalThis.IntersectionObserver = class {
            constructor(callback) { intersect = () => callback([{ isIntersecting: true }]); }
            observe() {}
            disconnect() { intersect = () => {}; }
        };
    });

    afterEach(() => {
        globalThis.IntersectionObserver = originalObserver;
    });

    const flush = () => new Promise(resolve => setTimeout(resolve, 0));

    it('sends no further page request once a page reports HasMore false', async () => {
        const elem = document.createElement('div');
        elem.innerHTML = '<div class="jux-widget-section"></div>';
        elem.dataset.juxHasMore = 'true';
        const apiClient = {
            getUrl: (path, query) => path + '?page=' + query.page,
            getJSON: vi.fn().mockResolvedValue({ Sections: [], HasMore: false })
        };

        _setupLazyLoader(elem, apiClient, 'user1', {});
        for (let i = 0; i < 3; i++) {
            intersect();
            await flush();
        }

        expect(apiClient.getJSON).toHaveBeenCalledTimes(1);
        expect(apiClient.getJSON.mock.calls[0][0]).toContain('page=1');
        expect(elem.querySelector('.jux-lazy-sentinel')).toBeNull();
    });

    it('disconnects the previous loader when Jellyfin reuses the container for a new render (Annexe.a)', () => {
        const disconnected = [];
        globalThis.IntersectionObserver = class {
            constructor() { this.id = disconnected.length; disconnected.push(false); }
            observe() {}
            disconnect() { disconnected[this.id] = true; }
        };
        const elem = document.createElement('div');
        elem.dataset.juxHasMore = 'true';
        const apiClient = { getUrl: (path) => path, getJSON: vi.fn() };

        _setupLazyLoader(elem, apiClient, 'user1', {});
        _setupLazyLoader(elem, apiClient, 'user1', {});

        expect(disconnected).toEqual([true, false]);
        expect(elem.querySelectorAll('.jux-lazy-sentinel')).toHaveLength(1);
    });

    it('asks for a deferred page again after it failed, instead of skipping it (FIAB-08)', async () => {
        const elem = document.createElement('div');
        elem.dataset.juxHasMore = 'true';
        vi.spyOn(console, 'error').mockImplementation(() => {});
        const apiClient = {
            getUrl: (path, query) => path + '?page=' + query.page,
            getJSON: vi.fn()
                .mockRejectedValueOnce(new Error('503'))
                .mockResolvedValue({ Sections: [], HasMore: false })
        };

        _setupLazyLoader(elem, apiClient, 'user1', {});
        intersect();
        await flush();
        intersect();
        await flush();

        expect(apiClient.getJSON.mock.calls.map((c) => c[0])).toEqual(['JuxHomepage/Sections?page=1', 'JuxHomepage/Sections?page=1']);
        vi.restoreAllMocks();
    });
});

describe('_buildSection (F-11)', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('places sections in the order they are built, without a CSS order the container ignores', async () => {
        // The server returns descriptors sorted by Order (WidgetLayoutResolver); the native
        // .homeSectionsContainer is not a flex container in 10.11.10, so style.order had no effect.
        const elem = document.createElement('div');
        const descriptor = (type, order) => ({ WidgetType: type, Order: order, DisplayName: type, ViewMode: 'Backdrop' });

        await juxHomepage._buildSection(elem, {}, 'u', null, descriptor('jux.native.next-up', 10));
        await juxHomepage._buildSection(elem, {}, 'u', null, descriptor('jux.native.my-media', 40));

        const sections = [...elem.querySelectorAll('.jux-widget-section')];
        expect(sections.map((s) => s.classList.contains('jux-widget-jux-native-next-up'))).toEqual([true, false]);
        expect(sections.map((s) => s.style.order)).toEqual(['', '']);
    });

    // COH-02.a: Jellyfin Enhanced reads a row that monitors playback as Continue Watching or Next Up and
    // offers "Remove from Next Up" on its cards; jellyfin-web monitors playback on those two rows only.
    // The other rows still refresh on a user data change, which a playback that ends sends.
    it('monitors playback on Continue Watching and Next Up only, user data on every row', async () => {
        const elem = document.createElement('div');
        const monitor = async (type) => {
            await juxHomepage._buildSection(elem, {}, 'u', null, { WidgetType: type, DisplayName: type, ViewMode: 'Backdrop' });
            return elem.lastElementChild.querySelector('.jux-items-container').getAttribute('data-monitor');
        };

        expect(await monitor('jux.native.continue-watching')).toBe('videoplayback,markplayed');
        expect(await monitor('jux.native.next-up')).toBe('videoplayback,markplayed');
        expect(await monitor('jux.admin.genre')).toBe('markplayed');
        expect(await monitor('jux.native.recently-added-episodes')).toBe('markplayed');
        expect(await monitor('jux.personalized.because-you-watched')).toBe('markplayed');
    });
    // KTW-01.a: the same container without the scroller, a banner from 3 slides, cards below.
    it('renders a featured section as a banner in its own container, and as cards under 3 slides', async () => {
        await import('../src/Jellyfin.Plugin.JuxHomepage/Web/jux-featured.js');
        window.JellyfinAPI = { layoutManager: { tv: false }, getPortraitShape: () => 'overflowPortrait', cardBuilder: { getCardsHtml: (o) => o.items.map(() => '<div class="card"></div>').join('') } };
        const attach = vi.spyOn(window.JuxFeatured, 'attach').mockReturnValue(null);
        const elem = document.createElement('div');
        const slide = (n) => ({ Id: 'i' + n, Name: 'N' + n, BackdropImageTags: ['b'] });

        await juxHomepage._buildSection(elem, {}, 'u', null, { WidgetType: 'jux.local.top-rated', DisplayName: 'Top', ViewMode: 'Portrait', Featured: true });
        const container = elem.querySelector('.jux-items-container');

        expect(container.closest('[is="emby-scroller"]')).toBeNull();
        expect(container.getAttribute('is')).toBe('emby-itemscontainer');
        expect(container.getAttribute('data-monitor')).toBe('markplayed');
        expect(container.getItemsHtml([slide(1), slide(2), slide(3)])).toContain('class="jux-featured"');
        // FIAB-01: the cards scroll in a scroller of their own, the container stays the only emby-itemscontainer.
        expect(container.getItemsHtml([slide(1), slide(2)])).toBe('<div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true">' +
            '<div class="itemsContainer scrollSlider focuscontainer-x jux-featured-cards"><div class="card"></div><div class="card"></div></div></div>');
        container.afterRefresh();
        expect(attach).toHaveBeenCalledWith(container, {});
        expect(container.classList.contains('jux-featured-scrolling')).toBe(false);
        container.innerHTML = container.getItemsHtml([slide(1), slide(2)]);
        container.afterRefresh();
        expect(container.classList.contains('jux-featured-scrolling')).toBe(true);
        attach.mockRestore();
    });

    // H-07: the native cards ask quality 96; a JellyUX row asks 80 (-56 % of the card bytes, no visible change).
    it('asks the card images of a JellyUX row at quality 80 (H-07)', async () => {
        const url = (q) => `/Items/i1/Images/Primary?fillHeight=335&amp;fillWidth=223&amp;quality=${q}&amp;tag=t`;
        window.JellyfinAPI = { layoutManager: { tv: false }, getPortraitShape: () => 'overflowPortrait', cardBuilder: { getCardsHtml: () => `<div class="card" data-src="${url(96)}"></div><img src="/Items/i2/Images/Thumb?quality=960">` } };
        const elem = document.createElement('div');

        await juxHomepage._buildSection(elem, {}, 'u', null, { WidgetType: 'jux.local.top-rated', DisplayName: 'Top', ViewMode: 'Portrait' });

        expect(elem.querySelector('.jux-items-container').getItemsHtml([{ Id: 'i1' }]))
            .toBe(`<div class="card" data-src="${url(80)}"></div><img src="/Items/i2/Images/Thumb?quality=960">`);
    });

    it('keeps a row of cards in its scroller when the section is not featured', async () => {
        const elem = document.createElement('div');

        await juxHomepage._buildSection(elem, {}, 'u', null, { WidgetType: 'jux.local.top-rated', DisplayName: 'Top', ViewMode: 'Portrait' });

        expect(elem.querySelector('[is="emby-scroller"] .jux-items-container')).not.toBeNull();
        expect(elem.querySelector('.jux-items-container').afterRefresh).toBeUndefined();
    });

    it('opens the native list of a genre by its id when its title is clicked (F-56)', async () => {
        window.JellyfinAPI = { layoutManager: { tv: false } };
        const client = {
            serverId: () => 'srv',
            getUrl: (path) => path,
            getJSON: vi.fn(() => Promise.resolve({ Id: 'g1' }))
        };
        const elem = document.createElement('div');

        await juxHomepage._buildSection(elem, client, 'u', null, { WidgetType: 'jux.admin.genre', DisplayName: 'Thriller', Route: 'genre', AdditionalData: 'Thriller', ViewMode: 'Portrait' });
        const link = elem.querySelector('.sectionTitleContainer a');
        expect(link.getAttribute('href')).toBe('#');
        expect(client.getJSON).not.toHaveBeenCalled();

        link.click();
        await vi.waitFor(() => expect(window.location.hash).toBe('#/list?genreId=g1&serverId=srv'));
        expect(client.getJSON).toHaveBeenCalledWith('Genres/Thriller');
        delete window.JellyfinAPI;
        window.location.hash = '';
    });
});

// A window stand-in for the stale chunk guard: session storage, resource timing, fetch, reload and the
// server's patch state are the only services it touches. The server patches by default.
function fakeWindow({ storage = new Map(), noStorage = false, resources = [], patched = false, tabs = false, server = { LoadSections: 'Patched', TabsAnchor: true } } = {}) {
    const sessionStorage = noStorage
        ? { getItem() { throw new Error('denied'); }, setItem() { throw new Error('denied'); }, removeItem() { throw new Error('denied'); } }
        : {
            getItem: (k) => (storage.has(k) ? storage.get(k) : null),
            setItem: (k, v) => storage.set(k, v),
            removeItem: (k) => storage.delete(k)
        };
    return {
        storage,
        sessionStorage,
        performance: { getEntriesByType: () => resources },
        fetch: vi.fn(() => Promise.resolve({ ok: true })),
        location: { reload: vi.fn() },
        setInterval: (fn, ms) => setInterval(fn, ms),
        clearInterval: (id) => clearInterval(id),
        JuxLoadSectionsPatched: patched || undefined,
        juxTabInjector: tabs ? {} : undefined,
        ApiClient: {
            getUrl: (route) => route,
            getJSON: vi.fn(() => (server instanceof Error ? Promise.reject(server) : Promise.resolve(server)))
        }
    };
}

// The resource entry of the Legacy home template; the Modern home of Jellyfin 12 never loads it (D-13).
const LEGACY_HOME = [{ name: 'http://h/web/home-html.abc.chunk.js', transferSize: 1800 }];

function renderHomeView({ sections = 0, juxPanes = true } = {}) {
    const items = '<div class="verticalSection"></div>'.repeat(sections);
    document.body.innerHTML = '<div class="page homePage" id="indexPage">'
        + `<div class="tabContent"><div class="sections">${items}</div></div>`
        + '<div class="tabContent" id="favoritesTab"><div class="sections"></div></div>'
        + (juxPanes ? '<div class="tabContent" id="jux-tab-watchlist"></div>' : '')
        + '</div>';
}

describe('_chunkState', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('is undecided away from the home page', () => {
        document.body.innerHTML = '<div class="page" id="moviesPage"></div>';

        expect(_chunkState(fakeWindow(), document)).toBeNull();
    });

    it('is undecided while the home sections are not rendered yet', () => {
        renderHomeView();

        expect(_chunkState(fakeWindow(), document)).toBeNull();
    });

    it('is ok once the patched loadSections has run', () => {
        renderHomeView({ sections: 3 });

        expect(_chunkState(fakeWindow({ patched: true }), document)).toBe('ok');
    });

    it('is stale when the home sections were rendered without the patched loadSections', () => {
        renderHomeView({ sections: 3 });

        expect(_chunkState(fakeWindow(), document)).toBe('stale');
    });

    it('is stale when the Tabs module is on and the home view has no JellyUX pane', () => {
        renderHomeView({ juxPanes: false });

        expect(_chunkState(fakeWindow({ patched: true, tabs: true, resources: LEGACY_HOME }), document)).toBe('stale');
    });

    it('expects no JellyUX pane when the page never loaded the home-html chunk (Jellyfin 12 Modern, D-13)', () => {
        renderHomeView({ sections: 3, juxPanes: false });
        const resources = [{ name: 'http://h/web/hometab.abc.chunk.js', transferSize: 900 }];

        expect(_chunkState(fakeWindow({ patched: true, tabs: true, resources }), document)).toBe('ok');
    });

    // D-13.c: jux-tab-modern.js creates the panes on the client (data-jux-client); a page that loaded the
    // home-html template owes the panes the server splices, so a client pane proves no patch.
    it('is stale when a home-html page holds only panes made by the client', () => {
        renderHomeView({ juxPanes: false });
        document.getElementById('favoritesTab').insertAdjacentHTML('afterend',
            '<div class="tabContent" id="jux-tab-watchlist" data-jux-client></div>');

        expect(_chunkState(fakeWindow({ patched: true, tabs: true, resources: LEGACY_HOME }), document)).toBe('stale');
    });

    it('accepts the panes made by the client on the Modern home (no home-html chunk, D-13.c)', () => {
        renderHomeView({ sections: 3, juxPanes: false });
        document.getElementById('favoritesTab').insertAdjacentHTML('afterend',
            '<div class="tabContent" id="jux-tab-watchlist" data-jux-client></div>');

        expect(_chunkState(fakeWindow({ patched: true, tabs: true }), document)).toBe('ok');
    });

    it('ignores the missing JellyUX panes when the Tabs module is off', () => {
        renderHomeView({ sections: 3, juxPanes: false });

        expect(_chunkState(fakeWindow({ patched: true }), document)).toBe('ok');
    });
});

describe('_repairStaleChunks', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('refetches the chunks served from cache, then reloads once', async () => {
        const win = fakeWindow({
            resources: [
                { name: 'http://h/web/home-html.abc.chunk.js', transferSize: 0 },
                { name: 'http://h/web/42.def.chunk.js?x=1', transferSize: 0 },
                { name: 'http://h/web/7.aaa.chunk.js', transferSize: 1800 },
                { name: 'http://h/JuxHomepage/jux-ui.js?v=1', transferSize: 0 }
            ]
        });

        const outcome = await _repairStaleChunks(win, document);

        expect(outcome).toBe('reload');
        expect(win.fetch.mock.calls).toEqual([
            ['http://h/web/home-html.abc.chunk.js', { cache: 'reload' }],
            ['http://h/web/42.def.chunk.js?x=1', { cache: 'reload' }]
        ]);
        expect(win.location.reload).toHaveBeenCalledTimes(1);
        expect(document.getElementById('jux-chunk-notice').querySelector('button')).toBeNull();
    });

    it('shows the message instead of reloading when the session storage refuses the reload flag (Annexe.a)', async () => {
        const win = fakeWindow({ resources: [{ name: 'http://h/web/home-html.abc.chunk.js', transferSize: 0 }] });
        win.sessionStorage.setItem = () => { throw new Error('QuotaExceededError'); };

        const outcome = await _repairStaleChunks(win, document);

        expect(outcome).toBe('notice');
        expect(win.location.reload).not.toHaveBeenCalled();
    });

    it('does not reload a second time in the same session and shows a persistent message', async () => {
        const win = fakeWindow({ resources: [{ name: 'http://h/web/home-html.abc.chunk.js', transferSize: 0 }] });
        await _repairStaleChunks(win, document);

        const outcome = await _repairStaleChunks(win, document);

        expect(outcome).toBe('notice');
        expect(win.location.reload).toHaveBeenCalledTimes(1);
        expect(win.fetch).toHaveBeenCalledTimes(1);
        const notice = document.getElementById('jux-chunk-notice');
        expect(notice.textContent).toContain('CDN');
        notice.querySelector('button').click();
        expect(document.getElementById('jux-chunk-notice')).toBeNull();
    });

    it('hides the message on any other view and shows it again on the home page (A-12)', async () => {
        const win = fakeWindow({ resources: [{ name: 'http://h/web/home-html.abc.chunk.js', transferSize: 0 }] });
        await _repairStaleChunks(win, document);
        await _repairStaleChunks(win, document);
        document.body.insertAdjacentHTML('beforeend', '<div class="page" id="indexPage"></div><div class="page" id="pluginConfigPage"></div>');
        const show = (id) => document.getElementById(id).dispatchEvent(new Event('viewshow', { bubbles: true }));
        const notice = () => document.getElementById('jux-chunk-notice');

        show('pluginConfigPage');
        expect(notice().hidden).toBe(true);
        show('indexPage');
        expect(notice().hidden).toBe(false);
    });

    it('hides the message by attribute, which its own display rule must not override (A-12)', () => {
        const css = readFileSync('src/Jellyfin.Plugin.JuxHomepage/Web/jux-homepage.css', 'utf8');
        expect(css).toMatch(/\.jux-chunk-notice\[hidden\]\s*\{\s*display:\s*none;/);
    });

    it('never reloads without session storage to guard the loop', async () => {
        const win = fakeWindow({ noStorage: true });

        const outcome = await _repairStaleChunks(win, document);

        expect(outcome).toBe('notice');
        expect(win.location.reload).not.toHaveBeenCalled();
    });
});

describe('_armChunkGuard', () => {
    beforeEach(() => {
        vi.useFakeTimers();
    });

    afterEach(() => {
        vi.useRealTimers();
        document.body.innerHTML = '';
    });

    it('clears the reload flag once the patched chunks render the home page', () => {
        const win = fakeWindow({ patched: true });
        win.storage.set('jux-chunk-reload', '1');
        renderHomeView({ sections: 2 });

        _armChunkGuard(win, document);
        vi.advanceTimersByTime(1000);

        expect(win.storage.has('jux-chunk-reload')).toBe(false);
        expect(win.location.reload).not.toHaveBeenCalled();
    });

    it('repairs only once when the home page stays native', async () => {
        const win = fakeWindow();
        renderHomeView({ sections: 2 });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).toHaveBeenCalledTimes(1);
    });

    it('asks the server before reloading, and reloads only when it patches the home chunk (FIAB-04)', async () => {
        const win = fakeWindow({ server: { LoadSections: 'HookNotFound', TabsAnchor: true } });
        renderHomeView({ sections: 2 });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.ApiClient.getJSON).toHaveBeenCalledWith('JuxHomepage/PatchStatus');
        expect(win.location.reload).not.toHaveBeenCalled();
        expect(win.fetch).not.toHaveBeenCalled();
        expect(win.storage.has('jux-chunk-reload')).toBe(false);
        const notice = document.getElementById('jux-chunk-notice');
        expect(notice.textContent).toContain('Jellyfin Web has changed');
        expect(notice.textContent).not.toContain('CDN');
    });

    it('does not reload for missing JellyUX tabs when the server has no tab anchor (FIAB-04)', async () => {
        const win = fakeWindow({ patched: true, tabs: true, resources: LEGACY_HOME, server: { LoadSections: 'Patched', TabsAnchor: false } });
        renderHomeView({ sections: 2, juxPanes: false });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).not.toHaveBeenCalled();
        expect(document.getElementById('jux-chunk-notice').textContent).toContain('Jellyfin Web has changed');
    });

    it('shows no drift message when the server could not check the chunk (Unknown, R11)', async () => {
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const win = fakeWindow({ server: { LoadSections: 'Unknown', TabsAnchor: null } });
        renderHomeView({ sections: 2 });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).not.toHaveBeenCalled();
        expect(document.getElementById('jux-chunk-notice')).toBeNull();
        errorSpy.mockRestore();
    });

    it('neither reloads nor blames a cache when the server does not say it patched (FIAB-04)', async () => {
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const win = fakeWindow({ server: new Error('offline') });
        renderHomeView({ sections: 2 });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).not.toHaveBeenCalled();
        expect(document.getElementById('jux-chunk-notice')).toBeNull();
        expect(errorSpy).toHaveBeenCalled();
        errorSpy.mockRestore();
    });

    it('Modern home (no home-html chunk) neither reloads nor blames a cache (D-13)', async () => {
        const resources = [{ name: 'http://h/web/home.abc.chunk.js', transferSize: 0 }, { name: 'http://h/web/hometab.abc.chunk.js', transferSize: 0 }];
        const win = fakeWindow({ patched: true, tabs: true, resources });
        renderHomeView({ sections: 2, juxPanes: false });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).not.toHaveBeenCalled();
        expect(win.ApiClient.getJSON).not.toHaveBeenCalled();
        expect(document.getElementById('jux-chunk-notice')).toBeNull();
    });

    it('Legacy home without panes still reloads once (D-13)', async () => {
        const win = fakeWindow({ patched: true, tabs: true, resources: LEGACY_HOME });
        renderHomeView({ sections: 2, juxPanes: false });

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).toHaveBeenCalledTimes(1);
    });

    it('Legacy home whose home-html entry missed a full resource buffer still reloads once (D-13, R11)', async () => {
        const win = fakeWindow({ patched: true, tabs: true, resources: [] });
        let observed = null;
        win.PerformanceObserver = function (callback) {
            this.observe = () => { observed = callback; };
        };
        renderHomeView({ sections: 2, juxPanes: false });

        _armChunkGuard(win, document);
        observed({ getEntries: () => LEGACY_HOME });
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).toHaveBeenCalledTimes(1);
    });

    it('waits for the home page, then stops after its first decision', async () => {
        const win = fakeWindow();
        document.body.innerHTML = '<div class="page" id="moviesPage"></div>';

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(3000);
        expect(win.location.reload).not.toHaveBeenCalled();

        renderHomeView({ sections: 2 });
        document.dispatchEvent(new CustomEvent('viewshow'));
        await vi.advanceTimersByTimeAsync(5000);

        expect(win.location.reload).toHaveBeenCalledTimes(1);
    });

    it('does not poll while another page is shown (Annexe.a)', async () => {
        const win = fakeWindow();
        document.body.innerHTML = '<div class="page" id="moviesPage"></div>';

        _armChunkGuard(win, document);
        await vi.advanceTimersByTimeAsync(3000);

        expect(vi.getTimerCount()).toBe(0);
    });
});

describe('_makeFetchData', () => {
    const { _makeFetchData } = juxHomepage;
    const apiClient = {
        getUrl: (path, params) => ({ path, params }),
        getJSON: (request) => Promise.resolve(request)
    };
    const common = {
        userId: 'u1',
        startIndex: 0,
        limit: 20,
        fields: 'PrimaryImageAspectRatio,DateCreated',
        imageTypeLimit: 1,
        enableImageTypes: 'Primary,Thumb,Backdrop',
        enableTotalRecordCount: false
    };

    // Native routes carry the filters other plugins hook on them (Jellyfin Enhanced hidden content
    // and Spoiler Guard), which /JuxHomepage/Section never sees (TODO_V4.md 4.3, F-15).
    // The descriptors carry LimitFactor and MaxPerSeries as the server sends them (PERF-03.c).
    it.each([
        ['jux.native.continue-watching', {}, 'UserItems/Resume', { ...common, mediaTypes: 'Video' }],
        ['jux.native.next-up', {}, 'Shows/NextUp', common],
        ['jux.native.recently-added-movies', { LimitFactor: 1 }, 'Items/Latest', { ...common, includeItemTypes: 'Movie' }],
        ['jux.native.recently-added-shows', { LimitFactor: 3 }, 'Items/Latest', { ...common, limit: 60, includeItemTypes: 'Episode' }],
        ['jux.native.recently-added-episodes', { LimitFactor: 10, MaxPerSeries: 2 }, 'Items/Latest', { ...common, limit: 200, includeItemTypes: 'Episode', groupItems: false }]
    ])('reads %s from the native route with its descriptor %o', async (widgetType, native, path, params) => {
        const request = await _makeFetchData(apiClient, 'u1', { WidgetType: widgetType, ...native })();

        expect(request).toEqual({ path, params });
    });

    it('turns the bare array of Items/Latest into the rows of the section, at most MaxItems (F-36)', async () => {
        const latestClient = { getUrl: (path) => path, getJSON: () => Promise.resolve([{ Id: 'a' }, { Id: 'b' }, { Id: 'c' }]) };

        const result = await _makeFetchData(latestClient, 'u1', { WidgetType: 'jux.native.recently-added-shows', MaxItems: 2, LimitFactor: 3 })();

        expect(result).toEqual({ Items: [{ Id: 'a' }, { Id: 'b' }] });
    });

    it('keeps at most MaxPerSeries episodes of a series in Recently Added Episodes, and fills the row with others (F-65)', async () => {
        const bulk = Array.from({ length: 10 }, (_, i) => ({ Id: 'a' + i, SeriesId: 'A' }));
        const others = Array.from({ length: 5 }, (_, i) => ({ Id: 'b' + i, SeriesId: 'B' + i }));
        const latestClient = { getUrl: (path) => path, getJSON: () => Promise.resolve([...bulk, ...others]) };

        const result = await _makeFetchData(latestClient, 'u1', { WidgetType: 'jux.native.recently-added-episodes', MaxItems: 6, LimitFactor: 10, MaxPerSeries: 2 })();

        expect(result.Items.map((e) => e.Id)).toEqual(['a0', 'a1', 'b0', 'b1', 'b2', 'b3']);
    });

    it('reads the other widgets from the JellyUX section endpoint', async () => {
        const request = await _makeFetchData(apiClient, 'u1', { WidgetType: 'jux.admin.genre', AdditionalData: 'Drama' })();

        expect(request).toEqual({
            path: 'JuxHomepage/Section/jux.admin.genre',
            params: { userId: 'u1', additionalData: 'Drama', startIndex: 0, limit: 20 }
        });
    });

    it('sends the key of the section row, so a second Personalized row reads its own settings (F-27)', async () => {
        const descriptor = { WidgetType: 'jux.personalized.favorite-genre', AdditionalData: 'Drama', SectionKey: 'jux.personalized.favorite-genre#2' };

        const request = await _makeFetchData(apiClient, 'u1', descriptor)();

        expect(request.params.sectionKey).toBe('jux.personalized.favorite-genre#2');
    });
});

describe('failed home section (F-40)', () => {
    it('resolves a failed fetch to one marker row, so the native container keeps the section visible', async () => {
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const fetchData = _guardFetchData(() => Promise.reject(new Error('offline')), { WidgetType: 'jux.genre' });

        const result = await fetchData();

        expect(result.Items).toHaveLength(1);
        expect(_guardGetItemsHtml(() => 'cards')(result.Items)).toContain('jux-error-state-compact');
        errorSpy.mockRestore();
    });

    it('never answers a section whose container Jellyfin destroyed while it was loading (A-02)', async () => {
        const settle = (promise) => Promise.race([promise.then(() => 'answered', () => 'failed'), new Promise((r) => setTimeout(() => r('pending'), 20))]);
        const answers = [];
        const container = { getItemsHtml: () => 'cards' };
        container.fetchData = _guardFetchData(() => new Promise((resolve, reject) => answers.push({ resolve, reject })), { WidgetType: 'jux.genre' });
        const loaded = container.fetchData();
        const failed = container.fetchData();

        // destroySections (jellyfin-web 10.11.10) nulls the hooks of every container it removes.
        container.fetchData = null;
        container.getItemsHtml = null;
        answers[0].resolve({ Items: [{ Id: 'a' }] });
        answers[1].reject(new Error('aborted'));

        expect(await settle(loaded)).toBe('pending');
        expect(await settle(failed)).toBe('pending');
    });

    // R11 (phase 06, BKL-39 sisters): a server that never answers a row shows the error row with its
    // retry once the request delay is over, for a native row and for a JellyUX row.
    it('shows the error row when the server stays silent', async () => {
        vi.useFakeTimers();
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const silent = { getUrl: (path) => path, getJSON: vi.fn(() => new Promise(() => {})) };
        for (const descriptor of [{ WidgetType: 'jux.native.next-up' }, { WidgetType: 'jux.admin.genre', AdditionalData: 'Drama' }]) {
            const pending = _guardFetchData(juxHomepage._makeFetchData(silent, 'u1', descriptor), descriptor)();
            await vi.advanceTimersByTimeAsync(15000);
            const result = await pending;
            expect(_guardGetItemsHtml(() => 'cards')(result.Items)).toContain('jux-error-state-compact');
        }
        errorSpy.mockRestore();
        vi.useRealTimers();
    });

    it('passes successful rows through to the card renderer', async () => {
        const fetchData = _guardFetchData(() => Promise.resolve({ Items: [{ Id: 'a' }] }), { WidgetType: 'jux.genre' });
        const getItemsHtml = _guardGetItemsHtml((items) => 'cards:' + items.length);

        expect(getItemsHtml((await fetchData()).Items)).toBe('cards:1');
    });
});

describe('first render (F-41)', () => {
    const originalHook = window.JUXHomepage.originalLoadSections;

    afterEach(() => {
        vi.useRealTimers();
        vi.restoreAllMocks();
        window.JUXHomepage.originalLoadSections = originalHook;
    });

    function apiClient(response) {
        let resolve;
        const pending = new Promise((r) => { resolve = r; });
        return {
            client: {
                getCurrentUserId: () => 'u1',
                getUrl: (route) => route,
                getJSON: vi.fn(() => pending)
            },
            answer: (value) => { resolve(value); return pending.then(() => new Promise((r) => setTimeout(r, 0))); },
            response
        };
    }

    it('shows grey placeholders before the first request answers, then replaces them', async () => {
        const elem = document.createElement('div');
        const api = apiClient();

        _renderHome({}, elem, api.client, {}, {});

        expect(elem.querySelectorAll('.jux-skeleton .jux-skeleton-section')).toHaveLength(3);
        expect(elem.querySelectorAll('.jux-skeleton .card.overflowBackdropCard')).toHaveLength(24);
        await api.answer({ Sections: [], HasMore: false, Enabled: true });
        expect(elem.querySelector('.jux-skeleton')).toBeNull();
        expect(api.client.getJSON).toHaveBeenCalledTimes(1);
        expect(api.client.getJSON.mock.calls[0][0]).toBe('JuxHomepage/Sections');
    });

    it('renders the native home without a Sections request when JellyUX is off for the user (F-36)', () => {
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;
        window.ApiClient = api.client;
        window.sessionStorage.setItem('jux-user-off:u1', '1');
        window.location.hash = '#/home';

        window.JUXHomepage.loadSections(document.createElement('div'), api.client, { Id: 'u1' }, {});

        expect(native).toHaveBeenCalledTimes(1);
        expect(api.client.getJSON).not.toHaveBeenCalled();
        window.sessionStorage.clear();
        delete window.ApiClient;
    });

    it('renders the native home without a Sections request in the TV layout, set on <html> (FIAB-05)', () => {
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;
        window.location.hash = '#/home';
        document.documentElement.classList.add('layout-tv');

        window.JUXHomepage.loadSections(document.createElement('div'), api.client, { Id: 'u1' }, {});

        document.documentElement.classList.remove('layout-tv');
        expect(native).toHaveBeenCalledTimes(1);
        expect(api.client.getJSON).not.toHaveBeenCalled();
    });

    it('hands the home screen back to Jellyfin when the first Sections page has not answered in 15 s (FIAB-08)', async () => {
        vi.useFakeTimers();
        const elem = document.createElement('div');
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;
        vi.spyOn(console, 'error').mockImplementation(() => {});

        _renderHome({}, elem, api.client, {}, {});
        await vi.advanceTimersByTimeAsync(14999);
        expect(native).not.toHaveBeenCalled();
        await vi.advanceTimersByTimeAsync(1);

        expect(native).toHaveBeenCalledTimes(1);
        expect(elem.querySelector('.jux-skeleton')).toBeNull();
        expect(elem.classList.contains('jux-homepage-active')).toBe(false);
        vi.useRealTimers();
        await api.answer({ Sections: [{ WidgetType: 'jux.native.my-media', DisplayName: 'Late' }], HasMore: false, Enabled: true });
        expect(elem.querySelector('.jux-widget-section')).toBeNull();
    });

    it('loses only the section whose descriptor throws, not the page (FIAB-08)', async () => {
        const elem = document.createElement('div');
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;
        vi.spyOn(console, 'error').mockImplementation(() => {});

        _renderHome({}, elem, api.client, {}, {});
        await api.answer({ Sections: [{ DisplayName: 'Broken' }, { WidgetType: 'jux.native.my-media', DisplayName: 'Fine' }], HasMore: false, Enabled: true });

        expect(native).not.toHaveBeenCalled();
        expect([...elem.querySelectorAll('.jux-widget-section .sectionTitle')].map((t) => t.textContent)).toEqual(['Fine']);
    });

    it('hands the home screen back to Jellyfin when the first page has no section, instead of a blank page (Annexe.b)', async () => {
        const elem = document.createElement('div');
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;

        _renderHome({}, elem, api.client, {}, {});
        await api.answer({ Sections: [], HasMore: false, Enabled: true });

        expect(native).toHaveBeenCalledTimes(1);
        expect(elem.classList.contains('jux-homepage-active')).toBe(false);
    });

    it('hands the home screen back to Jellyfin when Sections says the plugin is disabled', async () => {
        const elem = document.createElement('div');
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;

        _renderHome({}, elem, api.client, {}, {});
        await api.answer({ Sections: [], HasMore: false, Enabled: false });

        expect(native).toHaveBeenCalledTimes(1);
        expect(elem.querySelector('.jux-skeleton')).toBeNull();
        expect(elem.classList.contains('jux-homepage-active')).toBe(false);
    });

    it('treats a container emptied and reused by the native home tab like a new one', async () => {
        const elem = document.createElement('div');
        elem.classList.add('homeSectionsContainer', 'jux-homepage-active');
        const api = apiClient();
        const native = vi.fn();
        window.JUXHomepage.originalLoadSections = native;

        _renderHome({}, elem, api.client, {}, {});

        expect(elem.querySelector('.jux-skeleton')).not.toBeNull();
        await api.answer({ Sections: [], HasMore: false, Enabled: false });
        expect(native).toHaveBeenCalledTimes(1);
    });
});

describe('sections loaded near the viewport (PERF-09)', () => {
    const originalObserver = globalThis.IntersectionObserver;
    let observers;

    beforeEach(() => {
        observers = [];
        globalThis.IntersectionObserver = class {
            constructor(callback, options) {
                this.callback = callback;
                this.options = options;
                this.targets = [];
                observers.push(this);
            }
            observe(target) { this.targets.push(target); }
            unobserve(target) { this.targets = this.targets.filter((t) => t !== target); }
            disconnect() { this.targets = []; }
            // A row on screen by default; top: a row near the viewport but below it (C12).
            fire(entries) { this.callback(entries.map(([target, isIntersecting, top = 0]) => ({ target, isIntersecting, boundingClientRect: { top } })), this); }
        };
        HTMLDivElement.prototype.resume = vi.fn(() => Promise.resolve());
    });

    afterEach(() => {
        globalThis.IntersectionObserver = originalObserver;
        delete HTMLDivElement.prototype.resume;
        document.body.innerHTML = '';
    });

    async function renderThreeSections() {
        const elem = document.createElement('div');
        document.body.appendChild(elem);
        const client = {
            getCurrentUserId: () => 'u1',
            getUrl: (route) => route,
            getJSON: vi.fn().mockResolvedValue({
                Sections: ['a', 'b', 'c'].map((name) => ({ WidgetType: 'jux.genre', DisplayName: name })),
                HasMore: false,
                Enabled: true
            })
        };
        await _renderHome({}, elem, client, {}, {});
        return [...elem.querySelectorAll('.jux-items-container')];
    }

    it('fetches no row before it comes within one screen below the viewport', async () => {
        const rows = await renderThreeSections();

        expect(HTMLDivElement.prototype.resume).not.toHaveBeenCalled();
        expect(observers).toHaveLength(2);
        expect(observers[0].options.rootMargin).toBe('0px 0px 100% 0px');
        expect(observers[0].targets).toEqual(rows);
    });

    it('fetches each row once, when it comes near, and stops watching it', async () => {
        const rows = await renderThreeSections();
        const resume = HTMLDivElement.prototype.resume;

        observers[0].fire([[rows[0], true], [rows[1], false], [rows[2], false]]);
        expect(resume.mock.contexts).toEqual([rows[0]]);
        expect(resume).toHaveBeenCalledWith({ refresh: true });

        observers[0].fire([[rows[1], true]]);
        expect(resume.mock.contexts).toEqual([rows[0], rows[1]]);
        expect(observers[0].targets).toEqual([rows[2]]);
    });

    // C12: the rows of the first screen are read at once, those of the next screen when the page is
    // idle, or as soon as they come on screen.
    it('reads a row below the screen when the page is idle, or once it comes on screen', async () => {
        const idle = [];
        window.requestIdleCallback = vi.fn((callback, options) => { idle.push({ callback, options }); return idle.length; });
        try {
            const rows = await renderThreeSections();
            const resume = HTMLDivElement.prototype.resume;
            const below = window.innerHeight + 10;

            observers[0].fire([[rows[0], true], [rows[1], true, below], [rows[2], true, below]]);
            expect(resume.mock.contexts).toEqual([rows[0]]);
            expect(idle).toHaveLength(2);
            expect(idle[0].options.timeout).toBeGreaterThan(0);

            observers[1].fire([[rows[2], true]]);
            expect(resume.mock.contexts).toEqual([rows[0], rows[2]]);

            idle.forEach((entry) => entry.callback());
            expect(resume.mock.contexts).toEqual([rows[0], rows[2], rows[1]]);
        } finally {
            delete window.requestIdleCallback;
        }
    });

    it('gives the grey cards of a waiting row the shape of its cards', async () => {
        const elem = document.createElement('div');
        document.body.appendChild(elem);
        const client = {
            getCurrentUserId: () => 'u1',
            getUrl: (route) => route,
            getJSON: vi.fn().mockResolvedValue({
                Sections: [['a', 'Portrait'], ['b', 'Square'], ['c', 'Backdrop']].map(([name, ViewMode]) => ({ WidgetType: 'jux.genre', DisplayName: name, ViewMode })),
                HasMore: false,
                Enabled: true
            })
        };
        await _renderHome({}, elem, client, {}, {});

        const shapes = [...elem.querySelectorAll('.jux-items-container')].map((row) => row.querySelector('.jux-skeleton-card').className);
        expect(shapes).toEqual([
            'card overflowPortraitCard jux-skeleton-card',
            'card overflowSquareCard jux-skeleton-card',
            'card overflowBackdropCard jux-skeleton-card'
        ]);
    });

    it('holds a waiting row open with grey cards, which the native render replaces', async () => {
        const rows = await renderThreeSections();

        rows.forEach((row) => expect(row.querySelectorAll('.card.jux-skeleton-card').length).toBeGreaterThan(0));
    });

    it('stops watching the rows of the previous render when Jellyfin reuses the container', async () => {
        const elem = document.createElement('div');
        document.body.appendChild(elem);
        const client = {
            getCurrentUserId: () => 'u1',
            getUrl: (route) => route,
            getJSON: vi.fn().mockResolvedValue({ Sections: [{ WidgetType: 'jux.genre', DisplayName: 'a' }], HasMore: false, Enabled: true })
        };

        await _renderHome({}, elem, client, {}, {});
        const first = observers[0];
        await _renderHome({}, elem, client, {}, {});

        expect(observers).toHaveLength(4);
        expect(first.targets).toEqual([]);
        expect(observers[2].targets).toEqual([...elem.querySelectorAll('.jux-items-container')]);
    });

    it('fetches every row at once in a browser without IntersectionObserver', async () => {
        delete globalThis.IntersectionObserver;

        const rows = await renderThreeSections();

        expect(HTMLDivElement.prototype.resume.mock.contexts).toEqual(rows);
    });
});

// COMPAT-11 (DR-026): the Modern home of Jellyfin 12 mounts a new view on every way back; the Sections
// pages and the rows read in the last 5 min are painted again with no request, except the live rows.
describe('home kept in memory for the way back (COMPAT-11)', () => {
    const settle = () => new Promise((resolve) => setTimeout(resolve, 0));
    const descriptors = [
        { WidgetType: 'jux.native.continue-watching', DisplayName: 'Continue' },
        { WidgetType: 'jux.native.watchlist', DisplayName: 'Watchlist', SectionKey: 'jux.native.watchlist#1' },
        { WidgetType: 'jux.genre', DisplayName: 'Comedy', AdditionalData: 'Comedy' },
        { WidgetType: 'jux.native.next-up', DisplayName: 'Next Up' }
    ];

    function client(sections = descriptors) {
        return {
            getCurrentUserId: () => 'u1',
            getUrl: (route) => route,
            getJSON: vi.fn((route) => Promise.resolve(route === 'JuxHomepage/Sections'
                ? { Sections: sections, HasMore: false, Enabled: true }
                : { Items: [{ Id: route }] }))
        };
    }

    const routes = (api) => api.getJSON.mock.calls.map((call) => call[0]);

    async function mount(api) {
        const elem = document.createElement('div');
        await _loadPage(elem, api, 'u1', {}, 0);
        const containers = [...elem.querySelectorAll('.jux-items-container')];
        const rows = await Promise.all(containers.map((c) => c.fetchData()));
        return { elem, containers, rows };
    }

    beforeEach(() => {
        document.documentElement.lang = 'en';
    });

    afterEach(() => {
        vi.useRealTimers();
    });

    // T2 (DR-037): the tab data is read ahead once a row of the home page has its answer.
    it('tells the core the home page is shown when its first row is answered, and when a row is read again', async () => {
        const shown = vi.spyOn(window.JuxCore, 'homeShown').mockImplementation(() => {});
        const elem = document.createElement('div');
        await _loadPage(elem, client(), 'u1', {}, 0);
        expect(shown).not.toHaveBeenCalled();

        const containers = [...elem.querySelectorAll('.jux-items-container')];
        await containers[0].fetchData();
        await containers[1].fetchData();
        await containers[2].fetchData();
        expect(shown).toHaveBeenCalledTimes(1);

        // Jellyfin reads a row again when the user data changed (data-monitor): what the tabs read ahead is old.
        await containers[1].fetchData();
        expect(shown).toHaveBeenCalledTimes(2);
        shown.mockRestore();
    });

    it('does not take a row that failed for a home page shown', async () => {
        const shown = vi.spyOn(window.JuxCore, 'homeShown').mockImplementation(() => {});
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const api = client();
        api.getJSON = vi.fn((route) => (route === 'JuxHomepage/Sections'
            ? Promise.resolve({ Sections: descriptors, HasMore: false, Enabled: true })
            : Promise.reject(new Error('down'))));
        const elem = document.createElement('div');
        await _loadPage(elem, api, 'u1', {}, 0);

        const container = elem.querySelector('.jux-items-container');
        await container.fetchData.call(container);

        expect(shown).not.toHaveBeenCalled();
        shown.mockRestore();
        errorSpy.mockRestore();
    });

    // A-02 through the row as it is built: the container Jellyfin destroyed gets no answer.
    it('never answers a built row whose container Jellyfin destroyed while it was loading (A-02)', async () => {
        const shown = vi.spyOn(window.JuxCore, 'homeShown').mockImplementation(() => {});
        const api = client();
        let answer;
        api.getJSON = vi.fn((route) => (route === 'JuxHomepage/Sections'
            ? Promise.resolve({ Sections: descriptors, HasMore: false, Enabled: true })
            : new Promise((resolve) => { answer = resolve; })));
        const elem = document.createElement('div');
        await _loadPage(elem, api, 'u1', {}, 0);
        const container = elem.querySelector('.jux-items-container');

        const loading = container.fetchData();
        container.fetchData = null;
        container.getItemsHtml = null;
        answer({ Items: [{ Id: 'a' }] });

        const state = await Promise.race([loading.then(() => 'answered'), new Promise((r) => setTimeout(() => r('pending'), 20))]);
        expect(state).toBe('pending');
        expect(shown).not.toHaveBeenCalled();
        shown.mockRestore();
    });

    // /code-review of phase 15: the server brings back a live row its layout left out as soon as the row has
    // items (DR-032); a layout kept here without that row would hide it for five minutes.
    it('asks for the layout again on the way back when it left a live row out', async () => {
        const partial = descriptors.filter((d) => d.WidgetType !== 'jux.native.continue-watching');
        await mount(client(partial));

        const back = client();
        const { elem } = await mount(back);

        expect(routes(back)[0]).toBe('JuxHomepage/Sections');
        expect(elem.querySelectorAll('.jux-widget-section')).toHaveLength(descriptors.length);
        expect(routes(back)).not.toContain('JuxHomepage/Section/jux.genre');
    });

    it('paints the layout and the kept rows again with no request, and reads the live rows', async () => {
        const first = client();
        await mount(first);
        expect(routes(first)).toEqual([
            'JuxHomepage/Sections', 'UserItems/Resume', 'JuxHomepage/Section/jux.native.watchlist', 'JuxHomepage/Section/jux.genre', 'Shows/NextUp'
        ]);

        const back = client();
        const { elem, rows } = await mount(back);

        expect(routes(back)).toEqual(['UserItems/Resume', 'JuxHomepage/Section/jux.native.watchlist', 'Shows/NextUp']);
        expect(elem.querySelectorAll('.jux-widget-section')).toHaveLength(4);
        expect(rows[2]).toEqual({ Items: [{ Id: 'JuxHomepage/Section/jux.genre' }] });
    });

    it('paints a kept row once per mount: a later refresh of the row reads the server', async () => {
        await mount(client());
        const back = client();
        const { containers } = await mount(back);

        await containers[2].fetchData();

        expect(routes(back).filter((r) => r === 'JuxHomepage/Section/jux.genre')).toHaveLength(1);
    });

    it.each([
        ['after 5 min', () => { vi.useFakeTimers({ now: Date.now() + 5 * 60 * 1000 + 1 }); }],
        ['for another language', () => { document.documentElement.lang = 'fr'; }],
        ['after a saved setting', () => { window.JUXHomepage.forget(); }]
    ])('reads everything again %s', async (name, change) => {
        await mount(client());
        change();
        const back = client();

        await mount(back);

        expect(routes(back)).toContain('JuxHomepage/Sections');
        expect(routes(back)).toContain('JuxHomepage/Section/jux.genre');
    });

    // R11: a row is read when it comes near the viewport, which can be long after the mount.
    it('never paints a kept row older than 5 min when it is read, nor one dropped by a saved setting', async () => {
        const t0 = Date.now();
        await mount(client());
        const later = client();
        const elem = document.createElement('div');
        await _loadPage(elem, later, 'u1', {}, 0);
        const containers = [...elem.querySelectorAll('.jux-items-container')];

        vi.useFakeTimers({ now: t0 + 5 * 60 * 1000 + 1 });
        await containers[2].fetchData();
        vi.useRealTimers();
        expect(routes(later)).toContain('JuxHomepage/Section/jux.genre');

        await mount(client());
        const again = client();
        const elem2 = document.createElement('div');
        await _loadPage(elem2, again, 'u1', {}, 0);
        window.JUXHomepage.forget();
        await elem2.querySelectorAll('.jux-items-container')[2].fetchData();
        expect(routes(again)).toContain('JuxHomepage/Section/jux.genre');
    });

    it('reads everything again for another user', async () => {
        await mount(client());
        const other = client();
        other.getCurrentUserId = () => 'u2';
        const elem = document.createElement('div');

        await _loadPage(elem, other, 'u2', {}, 0);

        expect(routes(other)).toEqual(['JuxHomepage/Sections']);
    });

    it('keeps no page of a disabled plugin and no failed row', async () => {
        const off = { getCurrentUserId: () => 'u1', getUrl: (route) => route, getJSON: vi.fn(() => Promise.resolve({ Sections: [], Enabled: false })) };
        await _loadPage(document.createElement('div'), off, 'u1', {}, 0, () => {});
        const failing = vi.fn(() => Promise.reject(new Error('down')));
        const memory = { rows: {} };
        const fetchRow = _keptFetchData(failing, descriptors[2], memory);
        await fetchRow().catch(() => {});
        await settle();

        const back = client();
        await mount(back);

        expect(routes(back)[0]).toBe('JuxHomepage/Sections');
        expect(memory.rows).toEqual({});
    });
});

// PERF-10.a: jux-featured.js is injected only when the configuration features a section; an index.html
// cached before a section was featured lacks it, and the home page loads it before building the sections.
describe('banner script loaded on demand (PERF-10.a)', () => {
    const featured = [{ WidgetType: 'jux.local.top-rated', DisplayName: 'Top', ViewMode: 'Portrait', Featured: true }];
    const client = () => ({
        getCurrentUserId: () => 'u1',
        getUrl: (route) => route,
        getJSON: vi.fn((route) => Promise.resolve(route === 'JuxHomepage/Sections'
            ? { Sections: featured, HasMore: false, Enabled: true }
            : { Items: [] }))
    });
    let saved;
    let own;

    beforeEach(async () => {
        await import('../src/Jellyfin.Plugin.JuxHomepage/Web/jux-featured.js');
        saved = window.JuxFeatured;
        delete window.JuxFeatured;
        own = document.createElement('script');
        own.setAttribute('src', '../JuxHomepage/jux-homepage.js?v=k1');
        document.head.appendChild(own);
    });

    afterEach(() => {
        window.JuxFeatured = saved;
        own.remove();
        document.querySelectorAll('script[src*="jux-featured.js"]').forEach((s) => s.remove());
    });

    it('loads jux-featured.js once, then builds the featured section as a banner', async () => {
        const elem = document.createElement('div');
        const page = _loadPage(elem, client(), 'u1', {}, 0);
        await new Promise((resolve) => setTimeout(resolve, 0));

        const scripts = document.querySelectorAll('script[src="../JuxHomepage/jux-featured.js?v=k1"]');
        expect(scripts).toHaveLength(1);
        expect(elem.querySelector('.jux-widget-section')).toBeNull();

        window.JuxFeatured = saved;
        scripts[0].dispatchEvent(new Event('load'));
        await page;

        expect(elem.querySelector('.jux-featured-host')).not.toBeNull();
    });

    it('builds the section as cards when the script cannot load', async () => {
        const elem = document.createElement('div');
        const page = _loadPage(elem, client(), 'u2', {}, 0);
        await new Promise((resolve) => setTimeout(resolve, 0));

        const script = document.querySelector('script[src*="jux-featured.js"]');
        if (script) {
            script.dispatchEvent(new Event('error'));
        }
        await page;

        expect(elem.querySelector('.jux-widget-section')).not.toBeNull();
        expect(elem.querySelector('.jux-featured-host')).toBeNull();
    });
});

// C1 / C3 (DR-034): the first Sections page is asked for as soon as the user is known, with the rows the
// server already holds, so both are in memory when Jellyfin calls loadSections.
describe('home read ahead of loadSections (PERF-09, DR-034)', () => {
    const settle = () => new Promise((resolve) => setTimeout(resolve, 0));
    const descriptors = [
        { WidgetType: 'jux.native.continue-watching', DisplayName: 'Continue' },
        { WidgetType: 'jux.native.watchlist', DisplayName: 'Watchlist', SectionKey: 'jux.native.watchlist#1' },
        { WidgetType: 'jux.genre', DisplayName: 'Comedy', AdditionalData: 'Comedy' },
        { WidgetType: 'jux.native.next-up', DisplayName: 'Next Up' }
    ];
    const held = { 'jux.native.watchlist#1': { Items: [{ Id: 'held-watchlist' }] }, 'jux.genre|Comedy': { Items: [{ Id: 'held-genre' }] } };

    function client({ rows = undefined, userId = 'u1', sections = () => Promise.resolve({ Sections: descriptors, HasMore: false, Enabled: true, Rows: rows }) } = {}) {
        const api = {
            params: [],
            getCurrentUserId: () => userId,
            getUrl: (route, params) => { api.params.push({ route, ...params }); return route; },
            getJSON: vi.fn((route) => (route === 'JuxHomepage/Sections' ? sections() : Promise.resolve({ Items: [{ Id: route }] })))
        };
        return api;
    }

    const routes = (api) => api.getJSON.mock.calls.map((call) => call[0]);

    async function mount(api, userId = 'u1') {
        const elem = document.createElement('div');
        await _loadPage(elem, api, userId, {}, 0);
        const containers = [...elem.querySelectorAll('.jux-items-container')];
        const rows = await Promise.all(containers.map((c) => c.fetchData()));
        return { containers, rows };
    }

    beforeEach(() => {
        document.documentElement.lang = 'en';
        document.documentElement.classList.remove('layout-tv');
        window.location.hash = '#/home';
        window.localStorage.clear();
        window.JuxCore.setUserEnabled('u1', true);
        _takePreload('nobody', 'en');
    });

    afterEach(() => {
        vi.useRealTimers();
        delete window.ApiClient;
        window.location.hash = '';
    });

    it('asks for the first page with its rows once the user is known, and loadSections reads that answer', async () => {
        const api = window.ApiClient = client();

        _preloadHome(window);
        await settle();
        expect(api.params[0]).toEqual({ route: 'JuxHomepage/Sections', userId: 'u1', page: 0, lang: 'en', include: 'rows' });

        await mount(api);

        expect(routes(api).filter((r) => r === 'JuxHomepage/Sections')).toHaveLength(1);
    });

    it('waits for the user, and gives up when the page is not the home page any more', async () => {
        vi.useFakeTimers();
        const api = window.ApiClient = client({ userId: null });

        _preloadHome(window);
        vi.advanceTimersByTime(200);
        expect(api.getJSON).not.toHaveBeenCalled();

        api.getCurrentUserId = () => 'u1';
        vi.advanceTimersByTime(20);
        expect(routes(api)).toEqual(['JuxHomepage/Sections']);

        const other = window.ApiClient = client({ userId: null });
        _preloadHome(window);
        window.location.hash = '#/details?id=x';
        other.getCurrentUserId = () => 'u1';
        vi.advanceTimersByTime(60000);
        expect(other.getJSON).not.toHaveBeenCalled();
    });

    it.each([
        ['off the home page', () => { window.location.hash = '#/details?id=x'; }],
        ['in the TV layout', () => { document.documentElement.classList.add('layout-tv'); }],
        ['for a user who turned JellyUX off', () => { window.JuxCore.setUserEnabled('u1', false); }]
    ])('asks for nothing %s', async (name, arrange) => {
        const api = window.ApiClient = client();
        arrange();

        _preloadHome(window);
        await settle();

        expect(api.getJSON).not.toHaveBeenCalled();
    });

    it('opens on the address without a route, which Jellyfin sends to the home page', async () => {
        window.location.hash = '';
        const api = window.ApiClient = client();

        _preloadHome(window);

        expect(routes(api)).toEqual(['JuxHomepage/Sections']);
    });

    it('asks in the language the last home page of this user was read in', async () => {
        document.documentElement.lang = 'fr';
        await mount(client());
        window.JUXHomepage.forget();
        document.documentElement.lang = 'en-us';
        const api = window.ApiClient = client();

        _preloadHome(window);

        expect(api.params[0].lang).toBe('fr');
    });

    it.each([
        ['another user', (api) => mount(api, 'u2')],
        ['another language', (api) => { document.documentElement.lang = 'de'; return mount(api); }],
        ['an answer asked for more than 10 s ago', (api) => { vi.useFakeTimers({ now: Date.now() + 10001, toFake: ['Date'] }); return mount(api); }]
    ])('reads the page itself for %s', async (name, read) => {
        const api = window.ApiClient = client();
        _preloadHome(window);
        await settle();

        await read(api);

        expect(routes(api).filter((r) => r === 'JuxHomepage/Sections')).toHaveLength(2);
    });

    it('reads the page itself when the answer asked for ahead failed', async () => {
        let fail = true;
        const api = window.ApiClient = client({ sections: () => (fail ? Promise.reject(new Error('down')) : Promise.resolve({ Sections: descriptors, HasMore: false, Enabled: true })) });
        _preloadHome(window);
        await settle();
        fail = false;

        const { containers } = await mount(api);

        expect(containers).toHaveLength(4);
        expect(routes(api).filter((r) => r === 'JuxHomepage/Sections')).toHaveLength(2);
    });

    it('paints the rows the answer carries with no request, once, and keeps no live row for the way back', async () => {
        const api = client({ rows: held });

        const { containers, rows } = await mount(api);

        expect(routes(api)).toEqual(['JuxHomepage/Sections', 'UserItems/Resume', 'Shows/NextUp']);
        expect(rows.slice(1, 3)).toEqual([held['jux.native.watchlist#1'], held['jux.genre|Comedy']]);

        await containers[1].fetchData();
        expect(routes(api).filter((r) => r === 'JuxHomepage/Section/jux.native.watchlist')).toHaveLength(1);

        const back = client({ rows: held });
        const again = await mount(back);
        expect(routes(back)).toEqual(['UserItems/Resume', 'JuxHomepage/Section/jux.native.watchlist', 'Shows/NextUp']);
        expect(again.rows[2]).toEqual(held['jux.genre|Comedy']);
    });

    it('reads a carried row from the server when it is first read more than 10 s after the answer', async () => {
        const api = client({ rows: held });
        const elem = document.createElement('div');
        await _loadPage(elem, api, 'u1', {}, 0);
        vi.useFakeTimers({ now: Date.now() + 10001, toFake: ['Date'] });

        await elem.querySelectorAll('.jux-items-container')[1].fetchData();

        expect(routes(api)).toContain('JuxHomepage/Section/jux.native.watchlist');
    });

    it('sends the native rows of the first screen as soon as the answer arrives, and the rows read those', async () => {
        const api = window.ApiClient = client({ rows: held });

        _preloadHome(window);
        await settle();
        expect(routes(api)).toEqual(['JuxHomepage/Sections', 'UserItems/Resume', 'Shows/NextUp']);

        const { rows } = await mount(api);

        expect(routes(api)).toEqual(['JuxHomepage/Sections', 'UserItems/Resume', 'Shows/NextUp']);
        expect(rows[0]).toEqual({ Items: [{ Id: 'UserItems/Resume' }] });
    });

    it('marks the request, its answer and the loadSections call for the bench', async () => {
        const mark = vi.spyOn(performance, 'mark');
        const api = window.ApiClient = client();

        _preloadHome(window);
        await settle();
        await window.JUXHomepage.loadSections(document.createElement('div'), api, {}, {});

        expect(mark.mock.calls.map((call) => call[0])).toEqual(['jux:sections-sent', 'jux:sections-arrived', 'jux:loadsections']);
        mark.mockRestore();
    });
});
