import { describe, it, expect, beforeAll, beforeEach, afterEach, vi } from 'vitest';

// jux-tab-injector.js exports nothing: it installs window.juxTabInjector, arms its navigation
// listeners once, and switches the panes through its private _activatePane, reached here through
// the button click handler and the tab bar MutationObserver, the same way the browser reaches it.
const SCRIPT = '../src/Jellyfin.Plugin.JuxHomepage/Web/jux-tab-injector.js';

const EXPECTED_TABS = [
    { id: 'jux-tabbtn-watchlist', index: '2', en: 'Watchlist', fr: 'Watchlist' },
    { id: 'jux-tabbtn-history', index: '3', en: 'History', fr: 'Historique' },
    { id: 'jux-tabbtn-statistics', index: '4', en: 'Statistics', fr: 'Statistiques' }
];

// The home page as Jellyfin renders it: the native Home/Favorites buttons in the header, then the
// home view (#indexPage) holding the 5 panes in DOM order (2 native, 3 spliced server-side by
// TransformationPatches.HomeHtmlChunk). thirdPartyTab inserts another plugin's button and pane
// before the JellyUX ones; cachedViewBefore keeps another view with its own .tabContent panes
// earlier in the document, as Jellyfin does for up to 3 views.
function renderHomePage({ withSlider = true, thirdPartyTab = false, cachedViewBefore = false } = {}) {
    const slider = withSlider
        ? '<div class="emby-tabs-slider">'
            + '<button class="emby-tab-button emby-tab-button-active" data-index="0"></button>'
            + '<button class="emby-tab-button" data-index="1"></button>'
            + (thirdPartyTab ? '<button class="emby-tab-button" id="other-tabbtn" data-index="2"></button>' : '')
            + '</div>'
        : '';
    const native = [0, 1]
        .map((i) => `<div class="tabContent pageTabContent${i === 0 ? ' is-active' : ''}" data-index="${i}"></div>`)
        .join('');
    const other = thirdPartyTab ? '<div class="tabContent pageTabContent" id="other-tab"></div>' : '';
    const jux = ['watchlist', 'history', 'statistics']
        .map((name, i) => `<div class="tabContent pageTabContent" id="jux-tab-${name}" data-index="${i + 2}"></div>`)
        .join('');
    const cached = cachedViewBefore
        ? '<div class="page hide" id="moviesPage"><div class="tabContent" id="cached-0"></div>'
            + '<div class="tabContent" id="cached-1"></div><div class="tabContent" id="cached-2"></div></div>'
        : '';
    document.body.innerHTML = `<div class="headerTabs">${slider}</div>${cached}`
        + `<div class="page homePage" id="indexPage">${native}${other}${jux}</div>`;
}

const injector = () => window.juxTabInjector;
const juxButtons = () => [...document.querySelectorAll('.emby-tabs-slider [id^="jux-tabbtn-"]')];
const activePaneIndexes = () =>
    [...document.querySelectorAll('.tabContent.is-active')].map((p) => p.getAttribute('data-index'));
const activePaneIds = () => [...document.querySelectorAll('.tabContent.is-active')].map((p) => p.id);

beforeAll(async () => {
    // A non-home route at load time, so the init() run on import returns without polling.
    window.location.hash = '#/details?id=abc';
    await import(SCRIPT);
});

beforeEach(() => {
    vi.useFakeTimers();
    document.documentElement.lang = 'en';
    window.location.hash = '#/home';
    vi.clearAllTimers();
});

afterEach(() => {
    vi.clearAllTimers();
    vi.useRealTimers();
    vi.restoreAllMocks();
    document.body.innerHTML = '';
});

describe('createTabs', () => {
    it('appends the 3 JellyUX buttons after the native tabs, with data-index 2..4', () => {
        renderHomePage();

        injector().createTabs();

        const buttons = [...document.querySelectorAll('.emby-tabs-slider button')];
        expect(buttons.map((b) => b.getAttribute('data-index'))).toEqual(['0', '1', '2', '3', '4']);
        expect(juxButtons().map((b) => b.id)).toEqual(EXPECTED_TABS.map((t) => t.id));
        juxButtons().forEach((button) => {
            expect(button.className).toBe('emby-tab-button emby-button');
            expect(button.type).toBe('button');
            expect(button.getAttribute('is')).toBe('emby-button');
            expect(button.querySelector('.emby-button-foreground')).not.toBeNull();
        });
    });

    // CPT-05.a: the TV layout keeps the native home, and so its native tabs only; an address naming a
    // JellyUX tab (a bookmark) shows the native home instead of a pane without its button.
    it('adds no button in the TV layout, and shows the native home for the address of a JellyUX tab', () => {
        renderHomePage();
        window.location.hash = '#/home?tab=3';
        const home = document.querySelector('.emby-tab-button[data-index="0"]');
        const click = vi.spyOn(home, 'click');
        document.documentElement.classList.add('layout-tv');

        try {
            injector().createTabs();
        } finally {
            document.documentElement.classList.remove('layout-tv');
        }

        expect(juxButtons()).toEqual([]);
        expect(window.location.hash).toBe('#/home');
        expect(click).toHaveBeenCalledTimes(1);
    });

    it.each([
        ['en', 'en'],
        ['fr-FR', 'fr'],
        ['', 'en']
    ])('labels the buttons for lang "%s" in %s', (lang, expected) => {
        document.documentElement.lang = lang;
        renderHomePage();

        injector().createTabs();

        expect(juxButtons().map((b) => b.querySelector('.jux-tab-label').textContent)).toEqual(EXPECTED_TABS.map((t) => t[expected]));
    });

    it('gives Statistics a short label for narrow screens, and only Statistics (F-47)', () => {
        renderHomePage();

        injector().createTabs();

        const withShort = juxButtons().filter((b) => b.querySelector('.jux-tab-label-short'));
        expect(withShort.map((b) => b.id)).toEqual(['jux-tabbtn-statistics']);
        expect(withShort[0].querySelector('.jux-tab-label-short').textContent).toBe('Stats');
        expect(withShort[0].querySelector('.jux-tab-label').classList.contains('jux-tab-label-long')).toBe(true);
    });

    it('does not inject twice into the same tab bar', () => {
        renderHomePage();

        injector().createTabs();
        injector().createTabs();

        expect(juxButtons()).toHaveLength(3);
    });

    it('numbers each button after the real position of its pane when another tab comes first', () => {
        renderHomePage({ thirdPartyTab: true });

        injector().createTabs();

        expect(juxButtons().map((b) => b.getAttribute('data-index'))).toEqual(['3', '4', '5']);
    });

    it('creates no button for a pane missing from the home view', () => {
        renderHomePage();
        document.getElementById('jux-tab-history').remove();

        injector().createTabs();

        expect(juxButtons().map((b) => b.id)).toEqual(['jux-tabbtn-watchlist', 'jux-tabbtn-statistics']);
    });

    it('does nothing when the tab bar is absent', () => {
        renderHomePage({ withSlider: false });

        expect(() => injector().createTabs()).not.toThrow();
        expect(document.querySelectorAll('[id^="jux-tabbtn-"]')).toHaveLength(0);
    });
});

// FEAT-03.b: the Legacy home opens no JellyUX tab from its address (#/home?tab=4 after the tab 5 redirect,
// or any bookmark): the tab script opens it the way a user does, by its button, once the buttons are in.
describe('tab named by the address', () => {
    // The native tab bar marks the button it was clicked on as the active one.
    const nativeSelect = (event) => {
        const button = event.target.closest('.emby-tab-button');
        if (button) {
            button.classList.add('emby-tab-button-active');
        }
    };

    beforeEach(() => {
        document.addEventListener('click', nativeSelect);
    });

    afterEach(() => {
        document.removeEventListener('click', nativeSelect);
    });

    it('opens the JellyUX tab the address names, once, through its button', () => {
        window.location.hash = '#/home?tab=4';
        renderHomePage();
        const clicks = [];
        const record = (event) => clicks.push(event.target.closest('button') && event.target.closest('button').id);
        document.addEventListener('click', record);

        injector().createTabs();
        injector().createTabs();
        vi.advanceTimersByTime(50);
        document.removeEventListener('click', record);

        expect(clicks).toEqual(['jux-tabbtn-statistics']);
        expect(activePaneIds()).toEqual(['jux-tab-statistics']);
    });

    it('opens the tab an address change names on the home page already shown, unless it is open', () => {
        window.location.hash = '#/home';
        renderHomePage();
        injector().createTabs();
        const clicks = [];
        const record = (event) => clicks.push(event.target.closest('button').id);
        document.addEventListener('click', record);

        window.location.hash = '#/home?tab=4';
        window.dispatchEvent(new HashChangeEvent('hashchange'));
        window.dispatchEvent(new HashChangeEvent('hashchange'));
        vi.advanceTimersByTime(50);
        document.removeEventListener('click', record);

        expect(clicks).toEqual(['jux-tabbtn-statistics']);
        expect(activePaneIds()).toEqual(['jux-tab-statistics']);
    });

    it.each(['#/home', '#/home?tab=1', '#/home?tab=9'])('opens no JellyUX tab for %s', (hash) => {
        window.location.hash = hash;
        renderHomePage();

        injector().createTabs();
        vi.advanceTimersByTime(50);

        expect(activePaneIndexes()).toEqual(['0']);
    });
});

describe('pane activation', () => {
    it.each(EXPECTED_TABS)('clicking $id activates only the pane at DOM position $index', ({ id, index }) => {
        renderHomePage();
        injector().createTabs();

        document.getElementById(id).click();
        expect(activePaneIndexes()).toEqual(['0']);

        vi.advanceTimersByTime(50);

        expect(activePaneIndexes()).toEqual([index]);
    });

    it('activates the pane as soon as the native controller marks a JellyUX button active', async () => {
        renderHomePage();
        injector().createTabs();

        document.getElementById('jux-tabbtn-history').classList.add('emby-tab-button-active');
        await Promise.resolve();

        expect(activePaneIndexes()).toEqual(['3']);
    });

    it('opens its own pane when another plugin tab sits before the JellyUX tabs', () => {
        renderHomePage({ thirdPartyTab: true });
        injector().createTabs();

        document.getElementById('jux-tabbtn-watchlist').click();
        vi.advanceTimersByTime(50);

        expect(activePaneIds()).toEqual(['jux-tab-watchlist']);
    });

    it('leaves the panes of a cached view untouched', async () => {
        renderHomePage({ cachedViewBefore: true });
        injector().createTabs();

        document.getElementById('jux-tabbtn-statistics').classList.add('emby-tab-button-active');
        await Promise.resolve();

        expect(activePaneIds()).toEqual(['jux-tab-statistics']);
    });

    it('opens the pane of the home view on screen, not the one of a hidden home view before it (E2-04)', () => {
        renderHomePage();
        // One parse, the hidden view first: jsdom's getElementById returns the element inserted first, a
        // browser the first in the document.
        document.body.innerHTML = '<div class="page homePage hide" id="oldIndexPage">' +
            ['homeTab', 'favoritesTab', 'jux-tab-watchlist', 'jux-tab-history', 'jux-tab-statistics']
                .map((id, i) => `<div class="tabContent pageTabContent${i === 0 ? ' is-active' : ''}" id="${id}" data-index="${i}"></div>`).join('') +
            '</div>' + document.body.innerHTML;
        injector().createTabs();

        document.getElementById('jux-tabbtn-statistics').click();
        vi.advanceTimersByTime(50);

        expect([...document.querySelectorAll('#indexPage .tabContent.is-active')].map((p) => p.id)).toEqual(['jux-tab-statistics']);
        expect([...document.querySelectorAll('#oldIndexPage .tabContent.is-active')].map((p) => p.id)).toEqual(['homeTab']);
    });

    it('ignores class changes on the native buttons', async () => {
        renderHomePage();
        injector().createTabs();

        document.querySelector('.emby-tab-button[data-index="1"]').classList.add('emby-tab-button-active');
        await Promise.resolve();

        expect(activePaneIndexes()).toEqual(['0']);
    });
});

describe('waitForUI', () => {
    it.each(['', '#/home', '#/home.html', '#/home?tab=1', '#/home.html?tab=1'])(
        'injects on the home route "%s"',
        (hash) => {
            window.location.hash = hash;
            renderHomePage();

            injector().waitForUI();

            expect(juxButtons()).toHaveLength(3);
        }
    );

    it.each(['#/details?id=abc', '#/homevideos', '#/movies.html'])('skips the non-home route "%s"', (hash) => {
        window.location.hash = hash;
        renderHomePage();

        injector().waitForUI();
        vi.advanceTimersByTime(1000);

        expect(juxButtons()).toHaveLength(0);
    });

    it('polls every 200 ms until the tab bar is rendered', () => {
        renderHomePage({ withSlider: false });

        injector().waitForUI();
        vi.advanceTimersByTime(400);
        renderHomePage();
        expect(juxButtons()).toHaveLength(0);

        vi.advanceTimersByTime(200);

        expect(juxButtons()).toHaveLength(3);
    });

    it('keeps one poller however often it is started, and stops after 10 s without a tab bar (Annexe.a)', () => {
        window.location.hash = '#/home';
        renderHomePage({ withSlider: false });

        injector().waitForUI();
        injector().waitForUI();
        injector().waitForUI();
        expect(vi.getTimerCount()).toBe(1);

        vi.advanceTimersByTime(10200);
        expect(vi.getTimerCount()).toBe(0);
    });
});

// FEAT-03.b: Progress became a sub-tab of History, so Statistics moved from tab 5 to tab 4. An old link
// to tab 5 opens Statistics; tab 3 and 4 already name a live tab (History, Statistics).
describe('retired tab address', () => {
    it.each([
        ['#/home?tab=5', '#/home?tab=4'],
        ['#/home.html?tab=5', '#/home.html?tab=4'],
        ['#/home?serverId=s&tab=5&x=1', '#/home?serverId=s&tab=4&x=1']
    ])('sends %s to %s', (hash, expected) => {
        expect(injector().retiredTabTarget(hash)).toBe(expected);
    });

    it.each(['#/home', '#/home?tab=3', '#/home?tab=4', '#/home?tab=50', '#/movies?tab=5'])('leaves %s alone', (hash) => {
        expect(injector().retiredTabTarget(hash)).toBeNull();
    });

    // COH-01.a: Jellyfin Enhanced adds its pages as native tabs from index 5, and names the page of its
    // links with jeTab: such a link is not an old JellyUX one.
    it.each(['#/home?tab=5&jeTab=hidden-content', '#/home?jeTab=calendar&tab=5', '#/home.html?serverId=s&tab=5&jeTab=x'])('leaves the Jellyfin Enhanced link %s alone', (hash) => {
        expect(injector().retiredTabTarget(hash)).toBeNull();
    });

    it('replaces the address of an old Statistics link followed in the app, with no view shown (Modern home)', async () => {
        window.location.hash = '#/home';
        window.location.hash = '#/home?tab=5';
        window.dispatchEvent(new HashChangeEvent('hashchange'));

        expect(window.location.hash).toBe('#/home?tab=4');
    });

    it('replaces the address of an old Statistics link when the home page opens', () => {
        window.location.hash = '#/home?tab=5';
        renderHomePage();

        injector().init();

        expect(window.location.hash).toBe('#/home?tab=4');
    });
});

describe('navigation re-arming', () => {
    it('re-injects into the tab bar rebuilt for a new view, as soon as the view is shown (F-42)', () => {
        renderHomePage();
        injector().createTabs();

        renderHomePage();
        document.getElementById('indexPage').dispatchEvent(new CustomEvent('viewshow', { bubbles: true }));

        expect(juxButtons()).toHaveLength(3);
    });

    it('leaves the History API untouched', () => {
        expect(history.pushState).toBe(History.prototype.pushState);
        expect(history.replaceState).toBe(History.prototype.replaceState);
    });

    it('arms its listener only once when the script is loaded twice', async () => {
        const first = injector();
        vi.resetModules();
        await import(SCRIPT);
        const init = vi.spyOn(injector(), 'init');

        document.dispatchEvent(new CustomEvent('viewshow'));

        expect(injector()).toBe(first);
        expect(init).toHaveBeenCalledTimes(1);
    });
});

// V6 phase 12: a page loaded on the address of a JellyUX tab never renders the home tab, which alone
// provides the native card builder (window.JellyfinAPI). The script shows the home tab first, then
// opens the addressed tab once the card builder exists. Loaded afresh here: the deferral runs when
// the script loads.
describe('JellyUX tab named by the address the page loads on', () => {
    const clicks = [];
    // The native tab bar marks the button it was clicked on as the only active one.
    const record = (event) => {
        const button = event.target.closest('button');
        clicks.push(button && (button.id || `native-${button.getAttribute('data-index')}`));
        document.querySelectorAll('.emby-tab-button').forEach((b) => b.classList.toggle('emby-tab-button-active', b === button));
    };

    async function loadOn(hash, cardBuilder = false) {
        renderHomePage();
        window.location.hash = hash;
        delete window.juxTabInjector;
        delete window.JellyfinAPI;
        if (cardBuilder) {
            window.JellyfinAPI = { cardBuilder: {} };
        }
        clicks.length = 0;
        document.addEventListener('click', record);
        vi.resetModules();
        await import(SCRIPT);
    }

    afterEach(() => {
        document.removeEventListener('click', record);
        delete window.JellyfinAPI;
    });

    it('shows the home tab first, then opens the addressed tab once the card builder exists', async () => {
        await loadOn('#/home?tab=2');
        expect(window.location.hash).toBe('#/home');

        vi.advanceTimersByTime(100);
        expect(clicks).toEqual(['native-0']);

        window.JellyfinAPI = { cardBuilder: {} };
        vi.advanceTimersByTime(100);

        expect(window.location.hash).toBe('#/home?tab=2');
        expect(clicks).toEqual(['native-0', 'jux-tabbtn-watchlist']);
    });

    // R11 (phase 12): a signed-out user is sent to the login page meanwhile; the card builder never comes.
    it('gives up without touching the address once the page left the home address', async () => {
        await loadOn('#/home?tab=3');
        window.history.replaceState(null, '', '#/login?serverid=s');
        vi.advanceTimersByTime(100 * 101);

        expect(window.location.hash).toBe('#/login?serverid=s');
        expect(clicks).toEqual([]);
    });

    it('opens Statistics for an old tab 5 address', async () => {
        await loadOn('#/home?tab=5');
        vi.advanceTimersByTime(100);
        window.JellyfinAPI = { cardBuilder: {} };
        vi.advanceTimersByTime(100);

        expect(window.location.hash).toBe('#/home?tab=4');
        expect(clicks).toEqual(['native-0', 'jux-tabbtn-statistics']);
    });

    // CPT-05.a: the TV layout has no JellyUX button to open the tab with: the native home stays, without
    // the address of the tab coming back.
    it('shows the native home in the TV layout, and keeps the address without the tab', async () => {
        await loadOn('#/home?tab=3');
        document.documentElement.classList.add('layout-tv');
        try {
            vi.advanceTimersByTime(100);
            window.JellyfinAPI = { cardBuilder: {} };
            vi.advanceTimersByTime(100 * 101);
        } finally {
            document.documentElement.classList.remove('layout-tv');
        }

        expect(window.location.hash).toBe('#/home');
        expect(clicks).toEqual(['native-0']);
    });

    // COH-01.a: a Jellyfin Enhanced page needs no JellyUX card builder, and Jellyfin Enhanced drops jeTab
    // from an address that lost its tab.
    it('leaves the address of a Jellyfin Enhanced tab as it is', async () => {
        await loadOn('#/home?tab=5&jeTab=hidden-content');
        vi.advanceTimersByTime(100 * 101);

        expect(window.location.hash).toBe('#/home?tab=5&jeTab=hidden-content');
        expect(clicks).toEqual([]);
    });

    it('leaves the address of a native tab alone', async () => {
        await loadOn('#/home?tab=1');
        vi.advanceTimersByTime(200);
        expect(window.location.hash).toBe('#/home?tab=1');
        expect(clicks).toEqual([]);
    });

    it('opens the tab at once when the card builder already exists', async () => {
        await loadOn('#/home?tab=3', true);
        expect(window.location.hash).toBe('#/home?tab=3');
        vi.advanceTimersByTime(200);
        expect(clicks).toEqual(['jux-tabbtn-history']);
    });
});
