import { readFileSync } from 'node:fs';
import { expect } from '@playwright/test';

export const env = JSON.parse(readFileSync(new URL('./.work/env.json', import.meta.url), 'utf8'));

/**
 * Makes the pages of a test use the Legacy desktop layout of Jellyfin (user settings, Display, Display
 * mode: "Desktop (Legacy)"), which keeps the home tab bar and the library pages with #moviesTab. The
 * default is the Modern layout. Call it before login.
 */
export async function useLegacyLayout(page) {
    await page.addInitScript(() => { window.localStorage.setItem('layout', 'desktop-legacy'); });
}

// The seven native widgets a fresh install seeds (NativeWidgetDefaults), in layout order.
export const NATIVE_SECTIONS = [
    'jux-native-continue-watching',
    'jux-native-next-up',
    'jux-native-recently-added-movies',
    'jux-native-recently-added-shows',
    'jux-native-recently-added-episodes',
    'jux-native-my-media',
    'jux-native-watchlist'
];

export const TABS = [
    { index: 2, id: 'jux-tab-watchlist' },
    { index: 3, id: 'jux-tab-history', subs: ['movies', 'series'] },
    { index: 4, id: 'jux-tab-statistics' }
];

/**
 * Opens a JellyUX home tab the way a user does in the Modern layout: its entry in the header, in the menu
 * drawer on a narrow screen (D-13).
 */
export async function openTab(page, tab) {
    await page.locator('header.MuiAppBar-root').waitFor();
    const wide = (await page.locator('header.MuiAppBar-root .MuiStack-root').count()) > 0;
    if (!wide) {
        await page.locator('header.MuiAppBar-root button[aria-label]').first().click();
    }
    const scope = wide ? 'header.MuiAppBar-root .MuiStack-root' : '.MuiDrawer-paper';
    await page.locator(`${scope} .jux-modern-tab[data-jux-tab="${tab.index}"]`).click();
}

const AUTH = 'MediaBrowser Client="jux-e2e", Device="ci", DeviceId="jux-e2e-api", Version="1.0.0"';

/** Signs in through the Jellyfin login form and waits for the home page. */
export async function login(page, user) {
    await page.goto(`${env.serverUrl}/web/`);
    // The web client can keep a hidden copy of the login view: act on the visible one only. The form
    // opens directly when no user is listed publicly; otherwise it sits behind a button.
    // The view can switch while it settles (seen on CI after a restart), so poll instead of trusting the
    // first element found, and give the button click a short timeout of its own.
    const name = page.locator('#txtManualName:visible');
    const manual = page.locator('.btnManual:visible');
    const deadline = Date.now() + 30000;
    while (!(await name.isVisible())) {
        if (Date.now() > deadline) {
            throw new Error('The manual login form never became visible.');
        }
        if (await manual.isVisible()) {
            await manual.click({ timeout: 2000 }).catch(() => {});
        }
        await page.waitForTimeout(500);
    }
    await name.fill(user.name);
    await page.locator('#txtManualPassword:visible').fill(user.password);
    await page.locator('.manualLoginForm:visible .button-submit').click();
    // A hash route change fires no load event, so waitForURL would never resolve.
    await expect(page).toHaveURL(/#\/home/);
}

/** Scrolls until the lazy loader stops adding sections, then returns their widget types in order. */
export async function loadedSections(page) {
    await page.locator('.homeSectionsContainer.jux-homepage-active .jux-widget-section').first().waitFor();
    let previous = -1;
    let count = await page.locator('.jux-widget-section').count();
    while (count !== previous) {
        previous = count;
        await page.mouse.wheel(0, 20000);
        await page.waitForTimeout(1500);
        count = await page.locator('.jux-widget-section').count();
    }
    // A row is fetched only once it comes near the viewport (PERF-09.a): bring each one into view.
    await page.evaluate(async () => {
        for (const row of document.querySelectorAll('.jux-items-container')) {
            row.scrollIntoView({ block: 'center' });
            await new Promise((resolve) => setTimeout(resolve, 100));
        }
    });
    await expect(page.locator('.jux-items-container .jux-skeleton-card')).toHaveCount(0);
    return page.locator('.jux-widget-section').evaluateAll((sections) =>
        sections.map((s) => [...s.classList].find((c) => c.startsWith('jux-widget-jux-')).replace('jux-widget-', '')));
}

const PLUGIN_ID = '3adf1f1f-1541-4e47-b9e3-34d2d2968af6';
const ADMIN_AUTH = 'MediaBrowser Client="jux-e2e", Device="ci", DeviceId="jux-e2e-admin", Version="1.0.0"';

/** Signs the admin in through the API and returns the access token. */
export async function adminToken() {
    const res = await fetch(`${env.serverUrl}/Users/AuthenticateByName`, {
        method: 'POST',
        headers: { Authorization: ADMIN_AUTH, 'Content-Type': 'application/json' },
        body: JSON.stringify({ Username: env.admin.name, Pw: env.admin.password })
    });
    expect(res.ok).toBe(true);
    return (await res.json()).AccessToken;
}

/** Reads the plugin configuration, or saves body when given. */
export async function pluginConfiguration(token, body) {
    const res = await fetch(`${env.serverUrl}/Plugins/${PLUGIN_ID}/Configuration`, {
        method: body ? 'POST' : 'GET',
        headers: { Authorization: `${ADMIN_AUTH}, Token="${token}"`, 'Content-Type': 'application/json' },
        body: body ? JSON.stringify(body) : undefined
    });
    expect(res.ok).toBe(true);
    return body ? null : res.json();
}

/** Calls the server API as the given user. */
export async function apiGet(user, route) {
    const auth = await fetch(`${env.serverUrl}/Users/AuthenticateByName`, {
        method: 'POST',
        headers: { Authorization: AUTH, 'Content-Type': 'application/json' },
        body: JSON.stringify({ Username: user.name, Pw: user.password })
    });
    expect(auth.ok).toBe(true);
    const { AccessToken } = await auth.json();
    const res = await fetch(`${env.serverUrl}${route}`, { headers: { Authorization: `${AUTH}, Token="${AccessToken}"` } });
    expect(res.ok).toBe(true);
    return res.json();
}

// The native queries behind the home page sections (A-08): the library views, Continue Watching, Next Up
// and one Items/Latest per recently added section, the older `Users/{id}/...` forms included.
const NATIVE_HOME_QUERY = /\/(UserViews|Users\/[0-9a-f-]+\/Views|UserItems\/Resume|Users\/[0-9a-f-]+\/Items\/Resume|Shows\/NextUp|Items\/Latest)$/i;

/**
 * Records, in order, the JellyUX API requests of a page (the client assets left out), the native
 * library queries the client scripts issue (`Users/{id}/Items`, infinite scroll) and the native home
 * section queries. Each entry carries its `kind` (`jux`, `library` or `home`). A duplicate is the same
 * method and URL twice. `mark()` returns a position that `count` and `duplicates` can start from.
 */
export function trackJuxRequests(page) {
    const requests = [];
    page.on('request', (req) => {
        const url = new URL(req.url());
        let kind = null;
        if (url.pathname.includes('/JuxHomepage/') && !/\.(js|css)$/.test(url.pathname)) {
            kind = 'jux';
        } else if (/\/Users\/[0-9a-f-]+\/Items$/i.test(url.pathname)) {
            kind = 'library';
        } else if (NATIVE_HOME_QUERY.test(url.pathname)) {
            kind = 'home';
        }
        if (kind) {
            requests.push({ method: req.method(), url: req.url(), path: url.pathname, kind });
        }
    });
    return {
        mark: () => requests.length,
        since: (from = 0) => requests.slice(from),
        count: (pattern, from = 0) => requests.slice(from).filter((r) => pattern.test(r.path)).length,
        duplicates(from = 0) {
            const seen = new Set();
            return requests.slice(from).map((r) => `${r.method} ${r.url}`).filter((key) => seen.has(key) || !seen.add(key));
        }
    };
}

/**
 * The widget types whose first page the first Sections answer of a page carries (include=rows, DR-034), in
 * layout order with `null` for a section it does not carry: the client asks for none of the carried ones.
 * Call before the page loads; read the result once the home page is up.
 */
export function carriedRows(page) {
    const carried = { types: null };
    page.on('response', async (res) => {
        if (carried.types !== null || !/\/JuxHomepage\/Sections$/.test(new URL(res.url()).pathname)) {
            return;
        }
        carried.types = [];
        const answer = await res.json().catch(() => null);
        const rows = (answer && answer.Rows) || {};
        carried.types = ((answer && answer.Sections) || [])
            .map((d) => (rows[d.SectionKey || `${d.WidgetType}|${d.AdditionalData || ''}`] ? d.WidgetType : null));
    });
    return carried;
}

/**
 * A finger swiping a row sideways, as touch events (touchStart, moves every frame, touchEnd): the
 * synthesized scroll gesture of the DevTools protocol moves no row at all on Jellyfin 12, native rows
 * included, while touch events scroll them like a real finger (COMPAT-12).
 */
export async function touchSwipe(cdp, page, { x, y, distance }) {
    const steps = 12;
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] });
    for (let i = 1; i <= steps; i++) {
        await cdp.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: x + Math.round(distance * i / steps), y }] });
        await page.waitForTimeout(16);
    }
    await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
}

/** Collects JellyUX console errors and failed JellyUX asset requests for a page. */
export function watchJuxErrors(page) {
    const errors = [];
    page.on('console', (msg) => {
        if (msg.type() === 'error' && msg.text().includes('[JellyUX]')) {
            errors.push(msg.text());
        }
    });
    page.on('response', (res) => {
        if (res.url().includes('/JuxHomepage/') && res.status() >= 400) {
            errors.push(`${res.status()} ${res.url()}`);
        }
    });
    return errors;
}

/**
 * Whether the element is painted where it is laid out, and reachable: the topmost element at a point of
 * its box is the element or one of its children. A box comparison alone passes for an element a paint
 * containment clips or another element covers (D-12.d: the breadcrumb under the header, 748262a).
 * @param {import('@playwright/test').Locator} locator
 * @returns {Promise<boolean>}
 */
export async function isPainted(locator) {
    await locator.scrollIntoViewIfNeeded();
    return locator.evaluate((element) => {
        const box = element.getBoundingClientRect();
        const hit = document.elementFromPoint(box.left + Math.min(20, box.width / 2), (box.top + box.bottom) / 2);
        return element.contains(hit);
    });
}
