import { describe, it, expect, afterEach, vi } from 'vitest';
import juxCardHooks from '../src/Jellyfin.Plugin.JuxHomepage/Web/jux-card-hooks.js';

const {
    _iconName,
    _readCardItemInfo,
    _isWatchlistType,
    _currentDetailItemId,
    _infiniteScrollMediaType,
    _parseSortSettings,
    _buildItemsQuery,
    _hasMoreItems,
    _syncSession,
    _toggle,
    _keepOnScreen
} = juxCardHooks;

describe('_iconName', () => {
    it('returns the filled bookmark icon when liked', () => {
        expect(_iconName(true)).toBe('bookmark');
    });

    it('returns the outline bookmark icon when not liked', () => {
        expect(_iconName(false)).toBe('bookmark_border');
    });
});

describe('_readCardItemInfo', () => {
    it('reads the item id and type from a card element\'s data attributes', () => {
        document.body.innerHTML = '<div class="card" data-id="abc123" data-type="Movie"></div>';
        const card = document.querySelector('.card');

        expect(_readCardItemInfo(card)).toEqual({ id: 'abc123', type: 'Movie' });
    });

    it('returns null when the card has no data-id', () => {
        document.body.innerHTML = '<div class="card"></div>';
        const card = document.querySelector('.card');

        expect(_readCardItemInfo(card)).toBeNull();
    });
});

describe('_isWatchlistType', () => {
    it('accepts movies and series, the only types the Watchlist tab lists', () => {
        expect(_isWatchlistType('Movie')).toBe(true);
        expect(_isWatchlistType('Series')).toBe(true);
    });

    it('rejects episodes, seasons and a missing type', () => {
        expect(_isWatchlistType('Episode')).toBe(false);
        expect(_isWatchlistType('Season')).toBe(false);
        expect(_isWatchlistType(null)).toBe(false);
    });
});

describe('_currentDetailItemId', () => {
    it('extracts the item id from a details page hash', () => {
        window.location.hash = '#/details?id=abc123def456';
        expect(_currentDetailItemId()).toBe('abc123def456');
    });

    it('returns null when the hash has no id', () => {
        window.location.hash = '#/home';
        expect(_currentDetailItemId()).toBeNull();
    });
});

describe('_infiniteScrollMediaType', () => {
    it('recognizes the Movies library route, with or without .html', () => {
        expect(_infiniteScrollMediaType('#/movies?topParentId=abc')).toBe('movies');
        expect(_infiniteScrollMediaType('#/movies.html?topParentId=abc')).toBe('movies');
    });

    it('recognizes the Series library route as media type "series"', () => {
        expect(_infiniteScrollMediaType('#/tv?topParentId=abc')).toBe('series');
        expect(_infiniteScrollMediaType('#/tv.html?topParentId=abc')).toBe('series');
    });

    it('returns null for unrelated routes', () => {
        expect(_infiniteScrollMediaType('#/home')).toBeNull();
        expect(_infiniteScrollMediaType('#/music?topParentId=abc')).toBeNull();
    });
});

describe('_parseSortSettings', () => {
    it('parses populated sort and filter JSON', () => {
        const sort = JSON.stringify({ SortBy: 'PremiereDate', SortOrder: 'Descending' });
        const filter = JSON.stringify({ Filters: 'IsUnplayed', Years: '2020', Genres: 'Drama', Tags: 'based on a book' });

        expect(_parseSortSettings(sort, filter)).toEqual({
            sortBy: 'PremiereDate',
            sortOrder: 'Descending',
            filters: 'IsUnplayed',
            years: '2020',
            genres: 'Drama',
            tags: 'based on a book'
        });
    });

    it('falls back to defaults when both are missing', () => {
        expect(_parseSortSettings(null, null)).toEqual({
            sortBy: 'SortName,ProductionYear',
            sortOrder: 'Ascending',
            filters: '',
            years: '',
            genres: '',
            tags: ''
        });
    });

    it('falls back to defaults on invalid JSON rather than throwing', () => {
        expect(_parseSortSettings('not json', 'also not json')).toEqual({
            sortBy: 'SortName,ProductionYear',
            sortOrder: 'Ascending',
            filters: '',
            years: '',
            genres: '',
            tags: ''
        });
    });
});

describe('_buildItemsQuery', () => {
    it('builds the base query without optional filter fields when absent', () => {
        const query = _buildItemsQuery({
            parentId: 'p1',
            includeItemTypes: 'Movie',
            sortBy: 'SortName',
            sortOrder: 'Ascending',
            startIndex: 100
        });

        expect(query).toEqual({
            ParentId: 'p1',
            IncludeItemTypes: 'Movie',
            Recursive: true,
            SortBy: 'SortName',
            SortOrder: 'Ascending',
            StartIndex: 100,
            Limit: 100,
            Fields: 'PrimaryImageAspectRatio'
        });
    });

    it('includes optional filter fields only when provided', () => {
        const query = _buildItemsQuery({
            parentId: 'p1',
            includeItemTypes: 'Series',
            sortBy: 'SortName',
            sortOrder: 'Ascending',
            startIndex: 0,
            filters: 'IsUnplayed',
            years: '2020',
            genres: 'Drama',
            tags: 'x',
            nameStartsWith: 'A',
            limit: 50
        });

        expect(query.Filters).toBe('IsUnplayed');
        expect(query.Years).toBe('2020');
        expect(query.Genres).toBe('Drama');
        expect(query.Tags).toBe('x');
        expect(query.NameStartsWith).toBe('A');
        expect(query.Limit).toBe(50);
    });
});

describe('_hasMoreItems', () => {
    it('returns true while startIndex is below the total record count', () => {
        expect(_hasMoreItems(100, 250)).toBe(true);
    });

    it('returns false once startIndex reaches the total record count', () => {
        expect(_hasMoreItems(250, 250)).toBe(false);
        expect(_hasMoreItems(300, 250)).toBe(false);
    });
});

// FIAB-05.a: Jellyfin places the card menu from its height before the Watchlist entry is added; the
// menu is moved up the way Jellyfin does it, 20 px above the bottom of the screen and never above 10 px.
describe('_keepOnScreen', () => {
    const sheet = (top, height) => {
        const el = document.createElement('div');
        el.style.position = 'fixed';
        if (top !== null) {
            el.style.top = top + 'px';
        }
        Object.defineProperty(el, 'offsetHeight', { value: height });
        return el;
    };

    it('moves a menu that the added entry pushed past the bottom of the screen up', () => {
        const el = sheet(700, 160);
        _keepOnScreen(el, 844);
        expect(el.style.top).toBe('664px');
    });

    it('leaves a menu that fits where Jellyfin put it', () => {
        const el = sheet(100, 160);
        _keepOnScreen(el, 844);
        expect(el.style.top).toBe('100px');
    });

    it('keeps a menu taller than the screen 10 px from the top', () => {
        const el = sheet(50, 900);
        _keepOnScreen(el, 844);
        expect(el.style.top).toBe('10px');
    });

    it('leaves a menu Jellyfin did not place (TV, full screen) alone', () => {
        const el = sheet(null, 900);
        _keepOnScreen(el, 844);
        expect(el.style.top).toBe('');
        expect(() => _keepOnScreen(null, 844)).not.toThrow();
    });
});

describe('_syncSession (F-51)', () => {
    const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

    afterEach(() => {
        delete window.ApiClient;
    });

    function client(answers) {
        let userId = null;
        return {
            setUser: (id) => { userId = id; },
            getCurrentUserId: () => userId,
            getUrl: (route, query) => route + '?userId=' + query.userId,
            getJSON: vi.fn((url) => answers[url.split('userId=')[1]])
        };
    }

    it('waits for a signed-in user, then loads the ids of that user once', async () => {
        const api = client({ alice: Promise.resolve({ Ids: ['m1'], Enabled: true }) });
        window.ApiClient = api;
        const state = { likedIds: new Set(), userId: null };

        _syncSession(state);
        expect(api.getJSON).not.toHaveBeenCalled();

        api.setUser('alice');
        _syncSession(state);
        _syncSession(state);
        await flush();

        expect(api.getJSON).toHaveBeenCalledTimes(1);
        expect([...state.likedIds]).toEqual(['m1']);
    });

    it('empties the set at once for another user and drops a late answer for the previous one', async () => {
        let answerAlice;
        const api = client({ alice: new Promise((r) => { answerAlice = r; }), bob: Promise.resolve({ Ids: ['s9'], Enabled: true }) });
        window.ApiClient = api;
        const state = { likedIds: new Set(['old']), userId: null };

        api.setUser('alice');
        _syncSession(state);
        expect(state.likedIds.size).toBe(0);
        api.setUser('bob');
        _syncSession(state);
        answerAlice({ Ids: ['m1'], Enabled: true });
        await flush();

        expect(state.userId).toBe('bob');
        expect([...state.likedIds]).toEqual(['s9']);
    });

    it('removes the buttons and stays off when the answer says JellyUX is off for the user (F-36)', async () => {
        const api = client({ alice: Promise.resolve({ Ids: ['m1'], Enabled: false }) });
        window.ApiClient = api;
        document.body.innerHTML = '<button class="jux-watchlist-toggle"></button><button class="jux-watchlist-detail-toggle"></button>';
        const state = { likedIds: new Set(), userId: null };

        api.setUser('alice');
        _syncSession(state);
        await flush();

        expect(document.querySelectorAll('.jux-watchlist-toggle, .jux-watchlist-detail-toggle')).toHaveLength(0);
        expect(state.likedIds.size).toBe(0);
        expect(window.JuxCore.isOffForUser()).toBe(true);
        window.sessionStorage.clear();
        document.body.innerHTML = '';
    });

    it('retries on the next view after a failed load', async () => {
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
        const api = client({ alice: Promise.reject(new Error('slow')) });
        window.ApiClient = api;
        const state = { likedIds: new Set(), userId: null };

        api.setUser('alice');
        _syncSession(state);
        await flush();
        _syncSession(state);
        await flush();

        expect(api.getJSON).toHaveBeenCalledTimes(2);
        errorSpy.mockRestore();
    });
});

describe('_toggle', () => {
    const flush = () => new Promise((resolve) => setTimeout(resolve, 0));

    afterEach(() => {
        delete window.ApiClient;
    });

    function client() {
        return {
            getCurrentUserId: () => 'alice',
            updateUserItemRating: vi.fn(() => Promise.resolve()),
            clearUserItemRating: vi.fn(() => Promise.resolve())
        };
    }

    it('adds an item by liking it', async () => {
        const api = client();
        window.ApiClient = api;
        const likedIds = new Set();

        _toggle('m1', likedIds);
        await flush();

        expect(api.updateUserItemRating).toHaveBeenCalledWith('alice', 'm1', true);
        expect([...likedIds]).toEqual(['m1']);
    });

    it('removes an item by clearing its rating, not by disliking it', async () => {
        const api = client();
        window.ApiClient = api;
        const likedIds = new Set(['m1']);

        _toggle('m1', likedIds);
        await flush();

        expect(api.clearUserItemRating).toHaveBeenCalledWith('alice', 'm1');
        expect(api.updateUserItemRating).not.toHaveBeenCalled();
        expect(likedIds.size).toBe(0);
    });
});

describe('library infinite scroll, end of the list (FIAB-01)', () => {
    const flush = () => new Promise((resolve) => setTimeout(resolve, 0));
    const NativeIO = window.IntersectionObserver;

    const viewSwap = () => new Promise((resolve) => setTimeout(resolve, 450));
    // The user scrolling the sentinel back into view (the last one observed).
    let reachSentinel = () => {};

    const LEGACY_LIBRARY = '<div class="libraryPage"><div id="moviesTab" class="pageTabContent is-active">' +
        '<div class="itemsContainer">' + '<div class="card"></div>'.repeat(4) + '</div><div class="paging"></div></div></div>';

    async function setUpLibrary(getJSON, markup = LEGACY_LIBRARY) {
        window.localStorage.clear();
        document.body.innerHTML = markup;
        // The sentinel is always in view: a list that re-arms queries again at once.
        window.IntersectionObserver = class {
            constructor(callback) { this.callback = callback; }
            observe(el) { reachSentinel = () => this.callback([{ isIntersecting: true, target: el }]); setTimeout(reachSentinel, 0); }
            unobserve() {}
            disconnect() {}
        };
        window.JellyfinAPI = { cardBuilder: { getCardsHtml: ({ items }) => '<div class="card"></div>'.repeat(items.length) }, getPortraitShape: () => 'portrait' };
        window.ApiClient = { getCurrentUserId: () => 'u1', getUrl: (path, query) => path + '?' + new URLSearchParams(query), getJSON };
        location.hash = '#/movies?topParentId=abc1';
        // The view change re-arms 400 ms after the hash change.
        await viewSwap();
    }

    async function mutate(times) {
        for (let i = 0; i < times; i++) {
            document.body.appendChild(document.createElement('div'));
            await flush();
            await flush();
        }
    }

    afterEach(async () => {
        location.hash = '#/home';
        await viewSwap();
        window.IntersectionObserver = NativeIO;
        delete window.JellyfinAPI;
        delete window.ApiClient;
        document.body.innerHTML = '';
        window.localStorage.clear();
    });

    it('queries a list shorter than one page once, then never again on later mutations', async () => {
        const getJSON = vi.fn().mockResolvedValue({ Items: [], TotalRecordCount: 4 });
        await setUpLibrary(getJSON);
        await mutate(1);
        const listed = getJSON.mock.calls.length;
        expect(listed).toBeGreaterThan(0);

        await mutate(10);

        expect(getJSON.mock.calls.length - listed).toBe(0);
        expect(document.querySelectorAll('.jux-infinite-sentinel')).toHaveLength(0);
    });

    // BKL-39: a page the server never answers frees the list after the request delay, so the next time
    // the user reaches the end it asks again instead of waiting forever.
    it('asks again for a page the server left unanswered, once the request delay is over', async () => {
        const getJSON = vi.fn(() => new Promise(() => {}));
        vi.useFakeTimers({ shouldAdvanceTime: true });
        await setUpLibrary(getJSON);
        await mutate(1);
        const asked = getJSON.mock.calls.length;
        expect(asked).toBeGreaterThan(0);
        reachSentinel();
        await mutate(1);
        expect(getJSON.mock.calls.length).toBe(asked);
        const errorSpy = vi.spyOn(console, 'error').mockImplementation(() => {});

        await vi.advanceTimersByTimeAsync(15000);
        vi.useRealTimers();
        reachSentinel();
        await mutate(1);

        expect(getJSON.mock.calls.length).toBeGreaterThan(asked);
        expect(errorSpy).toHaveBeenCalledWith('[JellyUX] Library infinite scroll fetch failed:', expect.any(Error));
        errorSpy.mockRestore();
    });

    it('reads a long list page by page, then stops at its last page', async () => {
        const page = (n) => ({ Items: Array.from({ length: n }, (_, i) => ({ Id: 'm' + i })), TotalRecordCount: 254 });
        const getJSON = vi.fn()
            .mockResolvedValueOnce(page(100))
            .mockResolvedValueOnce(page(100))
            .mockResolvedValueOnce(page(50))
            .mockResolvedValue({ Items: [], TotalRecordCount: 254 });
        await setUpLibrary(getJSON);
        for (let i = 0; i < 5; i++) {
            reachSentinel();
            await mutate(2);
        }
        const calls = getJSON.mock.calls.map((c) => new URLSearchParams(c[0].split('?')[1]).get('StartIndex'));

        reachSentinel();
        await mutate(10);

        expect(calls.slice(-3)).toEqual(['4', '104', '204']);
        expect(getJSON.mock.calls.length).toBe(calls.length);
        expect(document.querySelectorAll('.jux-infinite-sentinel')).toHaveLength(0);
    });

    // COMPAT-10: the item list of a library in the Modern layout is a React view with its own page buttons, the
    // cards straight in the page, no #moviesTab pane: JellyUX leaves it to its native paging.
    it('leaves the paged React list of the Modern layout alone: no sentinel, no query', async () => {
        const getJSON = vi.fn().mockResolvedValue({ Items: [], TotalRecordCount: 4 });
        await setUpLibrary(getJSON, '<div id="moviesPage" class="page libraryPage"><div class="padded-bottom-page">' +
            '<div class="itemsContainer vertical-wrap">' + '<div class="card"></div>'.repeat(4) + '</div></div></div>');

        await mutate(5);

        expect(getJSON).not.toHaveBeenCalled();
        expect(document.querySelectorAll('.jux-infinite-sentinel')).toHaveLength(0);
    });

    it('re-arms once on a native sort change, and once on a view change', async () => {
        const getJSON = vi.fn().mockResolvedValue({ Items: [], TotalRecordCount: 4 });
        await setUpLibrary(getJSON);
        await mutate(3);
        const listed = getJSON.mock.calls.length;

        window.localStorage.setItem('u1-abc1-movies', JSON.stringify({ SortBy: 'DateCreated', SortOrder: 'Descending' }));
        await mutate(3);
        expect(getJSON.mock.calls.length - listed).toBe(1);
        expect(getJSON.mock.calls[listed][0]).toContain('SortBy=DateCreated');

        location.hash = '#/movies?topParentId=abc1&tab=0';
        await viewSwap();
        await mutate(3);
        expect(getJSON.mock.calls.length - listed).toBe(2);
    });
});
