import { test, expect } from '@playwright/test';
import { env, login, loadedSections, watchJuxErrors, adminToken, pluginConfiguration } from '../helpers.mjs';

const LIST_TYPE = 'jux.connected.importedlist';
const AUTH = 'MediaBrowser Client="jux-e2e", Device="ci", DeviceId="jux-e2e-admin", Version="1.0.0"';
// Five titles of the bench library out of order, and one it does not hold.
const CSV = 'Title,Year\r\nPine Ridge,2021\r\nAlder Creek,2001\r\nMissing Film,1999\r\nCedar Point,2009\r\nIvy Court,2003\r\nJuniper Hill,2006\r\n';
const IN_LIST_ORDER = ['Pine Ridge', 'Alder Creek', 'Cedar Point', 'Ivy Court', 'Juniper Hill'];

async function api(token, method, route, body) {
    const res = await fetch(`${env.serverUrl}/${route}`, {
        method,
        headers: { Authorization: `${AUTH}, Token="${token}"` },
        body
    });
    return res;
}

async function json(token, route) {
    const res = await api(token, 'GET', route);
    expect(res.ok).toBe(true);
    return res.json();
}

async function lists(token) {
    return json(token, 'JuxHomepage/Lists');
}

async function collections(token) {
    return (await json(token, 'Items?IncludeItemTypes=BoxSet&Recursive=true')).Items;
}

async function collectionTitles(token, collectionId) {
    return (await json(token, `Items?ParentId=${collectionId}`)).Items.map((item) => item.Name);
}

async function movieCount(token) {
    return (await json(token, 'Items?IncludeItemTypes=Movie&Recursive=true&Limit=0')).TotalRecordCount;
}

async function openSections(page) {
    await page.goto(`${env.serverUrl}/web/#/configurationpage?name=JellyUX%20Homepage`);
    await page.locator('#juxTab_sections').click();
    return page.locator('#juxHomepageConfigPage:visible');
}

async function save(view) {
    await view.locator('.jux-admin-actions .button-submit').click();
}

// The card of the list row, unfolded.
async function listCard(view) {
    const card = view.locator('.jux-admin-widget-card').filter({ has: view.page().locator('.jux-admin-list-file') }).last();
    const toggle = card.locator('.jux-admin-btn-toggle');
    if ((await toggle.getAttribute('aria-expanded')) !== 'true') {
        await toggle.click();
    }
    return card;
}

test('an imported list becomes an ordered collection and a home section, is corrected in its window, then deleted with its collection only', async ({ page }) => {
    test.setTimeout(240000);
    const token = await adminToken();
    const saved = await pluginConfiguration(token);
    const movies = await movieCount(token);
    const errors = watchJuxErrors(page);
    const width = page.viewportSize().width;
    try {
        await login(page, env.admin);
        const view = await openSections(page);

        // A new list row asks for its file; the server answers with the figures of the matching.
        await view.locator('#juxAddWidgetType').selectOption(LIST_TYPE);
        await view.locator('#juxBtnAddWidget').click();
        let card = view.locator('.jux-admin-widget-card').last();
        await card.locator('.jux-admin-list-upload').setInputFiles({ name: 'winners.csv', mimeType: 'text/csv', buffer: Buffer.from(CSV) });
        await expect(card.locator('.jux-admin-list-counts')).toContainText('5');
        await expect(card.locator('.jux-admin-list-status')).toContainText('6');
        const actions = await card.locator('.jux-admin-list-actions').boundingBox();
        expect(actions.x + actions.width).toBeLessThanOrEqual(width);
        await card.screenshot({ path: `e2e/.work/list-card-${width}.png` });
        await save(view);

        // Saved: the list has a collection whose titles keep the order of the file.
        await expect.poll(async () => (await lists(token)).map((list) => list.HasCollection), { timeout: 60000 }).toEqual([true]);
        const [list] = await lists(token);
        expect(list.Matching).toMatchObject({ State: 'Done', Total: 6, Found: 5, NotFound: 1 });
        const [collection] = await collections(token);
        await expect.poll(() => collectionTitles(token, collection.Id), { timeout: 30000 }).toEqual(IN_LIST_ORDER);

        // The home screen shows the section, and the page never becomes wider than the screen.
        await page.goto(`${env.serverUrl}/web/#/home`);
        await page.reload();
        expect(await loadedSections(page)).toContain('jux-connected-importedlist');
        const section = page.locator('.jux-widget-jux-connected-importedlist');
        await section.scrollIntoViewIfNeeded();
        const sectionBox = await section.boundingBox();
        expect(sectionBox.x).toBeGreaterThanOrEqual(0);
        expect(sectionBox.x + sectionBox.width).toBeLessThanOrEqual(width);
        expect(await page.evaluate(() => window.scrollX)).toBe(0);
        await section.screenshot({ path: `e2e/.work/list-section-${width}.png` });

        // The window of corrections: the missing entry is pinned to a title searched in the library.
        const again = await openSections(page);
        card = await listCard(again);
        await card.locator('.jux-admin-list-btn-correct').click();
        const dialog = again.locator('dialog.jux-admin-list-dialog');
        await expect(dialog.locator('.jux-admin-list-entry-title')).toHaveText('Missing Film (1999)');
        // A CSV file names no list: the window is named after the section.
        await expect(dialog.locator('.jux-admin-list-dialog-title')).toHaveText(/^Imported List/);
        const box = await dialog.boundingBox();
        expect(box.x).toBeGreaterThanOrEqual(0);
        expect(box.x + box.width).toBeLessThanOrEqual(width);
        await page.screenshot({ path: `e2e/.work/list-dialog-${width}.png` });
        await dialog.locator('.jux-admin-list-search-input').fill('Birch');
        await dialog.locator('.jux-admin-list-search-results .jux-admin-list-pick').first().click();
        await expect(dialog.locator('.jux-admin-list-entry-empty')).toBeVisible();
        await dialog.locator('.jux-admin-list-dialog-close').click();
        await expect.poll(() => collectionTitles(token, collection.Id), { timeout: 60000 })
            .toEqual(['Pine Ridge', 'Alder Creek', 'Birch Hollow', 'Cedar Point', 'Ivy Court', 'Juniper Hill']);

        // The export holds the list; it is kept for the import below.
        const exported = await api(token, 'GET', 'JuxHomepage/Admin/Export');
        expect(exported.ok).toBe(true);
        const archive = Buffer.from(await exported.arrayBuffer());
        expect(archive.subarray(0, 2).toString()).toBe('PK');

        // Deleting the row asks about the collection; the list goes once the page is saved, the movies stay.
        await card.locator('.jux-admin-btn-remove').click();
        await again.locator('.jux-admin-list-confirm-yes').click();
        expect((await lists(token)).length).toBe(1);
        await save(again);
        await expect.poll(async () => (await lists(token)).length, { timeout: 30000 }).toBe(0);
        await expect.poll(async () => (await collections(token)).length, { timeout: 30000 }).toBe(0);
        expect(await movieCount(token)).toBe(movies);

        // Importing the export brings the list, its correction and its section back.
        const imported = await api(token, 'POST', 'JuxHomepage/Admin/Import', archive);
        expect(imported.status).toBe(204);
        const [restored] = await lists(token);
        expect(restored.Id).toBe(list.Id);
        expect((await pluginConfiguration(token)).Widgets.some((w) => w.WidgetType === LIST_TYPE)).toBe(true);
        await expect.poll(async () => (await collections(token)).length, { timeout: 60000 }).toBe(1);
        const [recreated] = await collections(token);
        await expect.poll(() => collectionTitles(token, recreated.Id), { timeout: 30000 })
            .toEqual(['Pine Ridge', 'Alder Creek', 'Birch Hollow', 'Cedar Point', 'Ivy Court', 'Juniper Hill']);
        expect(errors).toEqual([]);
    } finally {
        await pluginConfiguration(token, saved);
        for (const list of await lists(token)) {
            await api(token, 'DELETE', `JuxHomepage/Lists/${list.Id}?deleteCollection=true`);
        }
    }
});
