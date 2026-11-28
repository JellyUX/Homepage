import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import createController, { getExtraParam } from '../src/Jellyfin.Plugin.JuxHomepage/Web/config.js';
import { ENTRIES_PER_PAGE, listErrorKey, summarizeReport } from '../src/Jellyfin.Plugin.JuxHomepage/Web/config-lists.js';

const CONFIG_HTML = readFileSync(resolve(__dirname, '../src/Jellyfin.Plugin.JuxHomepage/Web/config.html'), 'utf8');
const LIST_TYPE = 'jux.connected.importedlist';

describe('imported list helpers (D-09)', () => {
    it('reduces a report to the figures the card shows', () => {
        const report = { State: 'Done', Total: 5, Found: 2, NotFound: [{}, {}], Ambiguous: [{}], MatchedByTmdb: [{}], TmdbState: 'Done', CorrectionsDamaged: false };
        expect(summarizeReport(report)).toEqual({ State: 'Done', Total: 5, Found: 2, NotFound: 2, Ambiguous: 1, ByTmdb: 1, TmdbState: 'Done', CorrectionsDamaged: false });
    });

    it('names a refusal by its code, and anything else as an unexpected answer', () => {
        expect(listErrorKey('NoYearOrId')).toBe('admin.list.error.NoYearOrId');
        expect(listErrorKey('<img src=x>')).toBe('admin.list.error.Other');
        expect(listErrorKey(undefined)).toBe('admin.list.error.Other');
    });
});

describe('imported list card (D-09)', () => {
    const descriptors = [
        { WidgetType: 'jux.admin.genre', DisplayName: 'Genre', Category: 1, MinItems: 4, ViewMode: 'Portrait' },
        {
            WidgetType: LIST_TYPE, DisplayName: 'Imported List', Category: 3, MinItems: 4, ViewMode: 'Portrait',
            DefaultRow: { WidgetType: LIST_TYPE, Enabled: true, MinItems: 4, MaxItems: 20, ViewMode: 'Portrait', Featured: true, ExtraParams: [{ Key: 'value', Value: '' }] }
        }
    ];
    const oscars = {
        Id: 'aaaaaaaa-0000-4000-8000-000000000001', Name: '<b>Oscars</b>', EntryCount: 96, SourceFormat: 'LetterboxdList', UpdatedAtUtc: '2026-11-28T10:00:00Z', HasCollection: true,
        Matching: { State: 'Done', Total: 96, Found: 30, NotFound: 66, Ambiguous: 0, ByTmdb: 0, TmdbState: 'Done', CorrectionsDamaged: false }
    };
    const pending = { Id: 'aaaaaaaa-0000-4000-8000-000000000002', Name: 'Pending', EntryCount: 3, SourceFormat: 'GenericCsv', UpdatedAtUtc: '2026-11-28T10:00:00Z', HasCollection: false, Matching: null };

    let view;
    let config;
    let lists;
    let report;
    let fetchAnswers;

    function listRow(list, extra) {
        return { WidgetType: LIST_TYPE, Enabled: true, Order: 1, MinItems: 4, MaxItems: 20, ViewMode: 'Portrait', Featured: true, ExtraParams: [{ Key: 'value', Value: list.Id }].concat(extra || []) };
    }

    function json(status, body) {
        return Promise.resolve({ ok: status < 400, status, json: () => Promise.resolve(body), blob: () => Promise.resolve(new Blob(['x'])) });
    }

    function calls(method, pattern) {
        return window.fetch.mock.calls.filter((call) => call[1].method === method && pattern.test(call[0]));
    }

    beforeEach(() => {
        if (!HTMLDialogElement.prototype.showModal) {
            HTMLDialogElement.prototype.showModal = function () { this.setAttribute('open', ''); };
            HTMLDialogElement.prototype.close = function () {
                this.removeAttribute('open');
                this.dispatchEvent(new Event('close'));
            };
        }
        const doc = new DOMParser().parseFromString(CONFIG_HTML, 'text/html');
        view = doc.getElementById('juxHomepageConfigPage');
        document.body.appendChild(document.adoptNode(view));
        lists = [oscars, pending];
        config = {
            Enabled: true,
            Widgets: [
                { WidgetType: 'jux.admin.genre', Enabled: true, Order: 0, MinItems: 4, MaxItems: 20, ViewMode: 'Portrait', ExtraParams: [{ Key: 'value', Value: 'Drame' }] },
                listRow(oscars)
            ]
        };
        report = {
            State: 'Done', Total: 96, Found: 30, TmdbState: 'Done', CorrectionsDamaged: false,
            NotFound: [{ Key: 'u:wings', Title: '<i>Wings</i>', Year: 1927, Status: 'NotFound', Method: 'None', Candidates: [] }],
            Ambiguous: [{ Key: 't:crash|2004', Title: 'Crash', Year: 2004, Status: 'Ambiguous', Method: 'None', Candidates: [{ Id: 'c1', Name: 'Crash (Haggis)' }, { Id: 'c2', Name: 'Crash (Other)' }] }],
            MatchedByYearTolerance: [],
            MatchedByTmdb: [],
            Corrected: [{ Key: 't:heat|1995', Title: 'Heat', Year: 1995, Status: 'Found', Method: 'Manual', ItemName: 'Heat', Candidates: [] }]
        };
        fetchAnswers = {};
        window.fetch = vi.fn((url, options) => {
            const key = options.method + ' ' + url;
            if (fetchAnswers[key]) { return fetchAnswers[key](options); }
            if (/\/Report$/.test(url)) { return json(200, report); }
            return json(204, null);
        });
        window.ApiClient = {
            getPluginConfiguration: vi.fn(() => Promise.resolve(JSON.parse(JSON.stringify(config)))),
            getJSON: vi.fn((url) => {
                if (url === 'JuxHomepage/Admin/Catalog') { return Promise.resolve({ WidgetCategories: ['Native', 'Admin', 'Personalized', 'Connected'], Widgets: descriptors }); }
                if (url === 'JuxHomepage/Lists') { return Promise.resolve(JSON.parse(JSON.stringify(lists))); }
                if (/\/values$/.test(url)) { return Promise.resolve([{ Value: 'Drame', Label: 'Drame' }]); }
                return Promise.resolve(url === 'JuxHomepage/Localizations' ? {} : []);
            }),
            getUrl: (route) => route,
            getCurrentUserId: () => 'u1',
            accessToken: () => 'secret-token',
            getItems: vi.fn(() => Promise.resolve({ Items: [{ Id: 'i9', Name: 'Wings', ProductionYear: 1927 }] })),
            ajax: vi.fn(() => Promise.resolve()),
            updatePluginConfiguration: vi.fn(() => Promise.resolve({}))
        };
        window.Dashboard = { showLoadingMsg: vi.fn(), hideLoadingMsg: vi.fn(), processPluginConfigurationUpdateResult: vi.fn() };
        window.sessionStorage.clear();
    });

    afterEach(() => {
        view.dispatchEvent(new Event('viewbeforehide'));
        view.remove();
        delete window.ApiClient;
        delete window.Dashboard;
        delete window.fetch;
    });

    async function settle() {
        for (let i = 0; i < 12; i++) {
            await new Promise((r) => setTimeout(r, 0));
        }
    }

    async function open() {
        createController(view);
        view.dispatchEvent(new Event('viewshow'));
        await settle();
    }

    function card(index) {
        return view.querySelector('.jux-admin-widget-card[data-index="' + index + '"]');
    }

    async function save() {
        window.ApiClient.updatePluginConfiguration.mockClear();
        view.querySelector('.juxConfigForm').dispatchEvent(new Event('submit', { cancelable: true }));
        await settle();
        const call = window.ApiClient.updatePluginConfiguration.mock.calls[0];
        return call ? call[1].Widgets : null;
    }

    async function send(input, file) {
        Object.defineProperty(input, 'files', { value: [file], configurable: true });
        input.dispatchEvent(new Event('change', { bubbles: true }));
        await settle();
    }

    it('shows the state of the file and of its matching, and saves the row as it was loaded', async () => {
        await open();

        expect(card(1).querySelector('.jux-admin-list-status').textContent).toBe('admin.list.status');
        expect(card(1).querySelector('.jux-admin-list-counts').textContent).toBe('admin.list.counts');
        expect(card(1).querySelector('.jux-admin-list-upload')).toBeNull();
        expect([...card(1).querySelectorAll('.jux-admin-list-actions button')].map((b) => b.textContent)).toEqual(
            ['admin.list.correct', 'admin.list.match', 'admin.list.replace', 'admin.list.download']);
        expect(card(1).querySelector('.jux-admin-list-order').value).toBe('list');
        expect(card(1).querySelector('.jux-admin-featured-toggle').checked).toBe(true);
        expect(card(1).querySelector('.jux-admin-btn-remove')).not.toBeNull();

        const saved = await save();
        expect(saved[1].ExtraParams).toEqual([{ Key: 'value', Value: oscars.Id }]);
        expect(saved[1].Featured).toBe(true);
    });

    it('saves the sort of the row when the order is no longer that of the list', async () => {
        config.Widgets[1] = Object.assign(listRow(oscars, [{ Key: 'order', Value: 'sort' }]), { SortBy: 'CommunityRating', SortOrder: 'Descending' });
        await open();
        expect(card(1).querySelector('.jux-admin-list-order').value).toBe('CommunityRating:Descending');

        card(1).querySelector('.jux-admin-list-order').value = 'PremiereDate:Ascending';
        let saved = await save();
        expect(saved[1].ExtraParams).toEqual([{ Key: 'value', Value: oscars.Id }, { Key: 'order', Value: 'sort' }]);
        expect([saved[1].SortBy, saved[1].SortOrder]).toEqual(['PremiereDate', 'Ascending']);

        card(1).querySelector('.jux-admin-list-order').value = 'list';
        saved = await save();
        expect(saved[1].ExtraParams).toEqual([{ Key: 'value', Value: oscars.Id }]);
    });

    it('asks for the file of a new list row, refuses to save without it, then keeps the list the server made', async () => {
        await open();
        view.querySelector('#juxAddWidgetType').value = LIST_TYPE;
        view.querySelector('#juxBtnAddWidget').click();
        await settle();
        expect(card(2).querySelector('.jux-admin-list-upload')).not.toBeNull();
        expect(card(2).querySelector('.jux-admin-featured-toggle').checked).toBe(true);

        expect(await save()).toBeNull();
        expect(view.querySelector('#listRequired_2').style.display).toBe('');
        expect(view.querySelector('#listRequired_2').textContent).toBe('admin.list.error.NoFile');

        const made = { Id: 'aaaaaaaa-0000-4000-8000-000000000003', Name: 'Cannes', EntryCount: 2, SourceFormat: 'GenericCsv', UpdatedAtUtc: '2026-11-28T11:00:00Z', HasCollection: false, Matching: null };
        fetchAnswers['POST JuxHomepage/Lists'] = () => json(201, made);
        const file = new File(['Title,Year\r\nA,2000\r\n'], 'cannes.csv', { type: 'text/csv' });
        await send(card(2).querySelector('.jux-admin-list-upload'), file);

        const sent = calls('POST', /^JuxHomepage\/Lists$/)[0][1];
        expect(sent.body).toBe(file);
        expect(sent.headers).toEqual({ Authorization: 'MediaBrowser Token="secret-token"', 'Content-Type': 'text/csv' });
        expect(card(2).querySelector('.jux-admin-list-upload')).toBeNull();
        expect(card(2).querySelector('.jux-admin-list-counts').textContent).toBe('admin.list.counts');
        const saved = await save();
        expect(getExtraParam(saved[2], 'value')).toBe(made.Id);
        expect(saved[2].CustomDisplayName).toBe('Cannes');
    });

    it('says why the server refused a file, and leaves the row without a list', async () => {
        await open();
        view.querySelector('#juxAddWidgetType').value = LIST_TYPE;
        view.querySelector('#juxBtnAddWidget').click();
        await settle();
        fetchAnswers['POST JuxHomepage/Lists'] = () => json(400, { Error: 'NoYearOrId' });

        await send(card(2).querySelector('.jux-admin-list-upload'), new File(['Title\r\nA\r\n'], 'a.csv'));

        const error = view.querySelector('#listError_2');
        expect(error.hidden).toBe(false);
        expect(error.textContent).toBe('admin.list.error.NoYearOrId');
        expect(error.getAttribute('role')).toBe('alert');
        expect(card(2).querySelector('.jux-admin-list-upload')).not.toBeNull();
    });

    it('replaces the file of a list under the same list, and matches it again on request', async () => {
        await open();
        fetchAnswers['PUT JuxHomepage/Lists/' + oscars.Id + '/Source'] = () => json(200, Object.assign({}, oscars, { EntryCount: 97, Matching: null }));

        await send(card(1).querySelector('.jux-admin-list-replace-file'), new File(['x'], 'oscar.csv'));
        expect(calls('PUT', /\/Source$/)).toHaveLength(1);
        expect(calls('POST', /^JuxHomepage\/Lists$/)).toHaveLength(0);

        card(1).querySelector('.jux-admin-list-btn-match').click();
        await settle();
        expect(calls('POST', new RegExp(oscars.Id + '/Match$'))).toHaveLength(1);
    });

    it('asks whether the collection goes with a deleted list, and deletes the list only once the page is saved', async () => {
        await open();

        card(1).querySelector('.jux-admin-btn-remove').click();
        let dialog = view.querySelector('.jux-admin-list-confirm');
        expect(dialog.querySelector('.jux-admin-list-dialog-title').textContent).toBe('admin.list.delete.title');
        dialog.querySelector('.jux-admin-list-confirm-cancel').click();
        expect(view.querySelector('.jux-admin-list-confirm')).toBeNull();
        expect(view.querySelectorAll('.jux-admin-widget-card')).toHaveLength(2);

        card(1).querySelector('.jux-admin-btn-remove').click();
        view.querySelector('.jux-admin-list-confirm-yes').click();
        expect(view.querySelectorAll('.jux-admin-widget-card')).toHaveLength(1);
        expect(calls('DELETE', /Lists/)).toHaveLength(0);

        const saved = await save();
        expect(saved.map((w) => w.WidgetType)).toEqual(['jux.admin.genre']);
        expect(calls('DELETE', /Lists/).map((call) => call[0])).toEqual(['JuxHomepage/Lists/' + oscars.Id + '?deleteCollection=true']);
        await save();
        expect(calls('DELETE', /Lists/)).toHaveLength(1);
    });

    it('says when the server did not delete a list, and tries again at the next save', async () => {
        await open();
        const route = 'DELETE JuxHomepage/Lists/' + oscars.Id + '?deleteCollection=true';
        fetchAnswers[route] = () => json(409, { Error: 'Refused' });
        card(1).querySelector('.jux-admin-btn-remove').click();
        view.querySelector('.jux-admin-list-confirm-yes').click();

        await save();
        expect(view.querySelector('#juxDataError').hidden).toBe(false);
        expect(view.querySelector('#juxDataError').textContent).toBe('admin.data.error.CollectionRefused');

        delete fetchAnswers[route];
        await save();
        expect(calls('DELETE', /Lists/)).toHaveLength(2);
        await save();
        expect(calls('DELETE', /Lists/)).toHaveLength(2);
    });

    it('shows no file input for a list row when the lists could not be read', async () => {
        window.ApiClient.getJSON = vi.fn((url) => {
            if (url === 'JuxHomepage/Admin/Catalog') { return Promise.resolve({ WidgetCategories: ['Native', 'Admin', 'Personalized', 'Connected'], Widgets: descriptors }); }
            if (url === 'JuxHomepage/Lists') { return Promise.reject(new Error('down')); }
            return Promise.resolve(url === 'JuxHomepage/Localizations' ? {} : []);
        });
        await open();

        expect(card(1).querySelector('.jux-admin-list-upload')).toBeNull();
        expect(card(1).querySelector('.jux-admin-list-status').textContent).toBe('admin.list.error.Other');
    });

    it('keeps the collection when asked to, and asks nothing for a list that has none', async () => {
        config.Widgets.push(listRow(pending));
        await open();

        card(2).querySelector('.jux-admin-btn-remove').click();
        expect(view.querySelector('.jux-admin-list-confirm')).toBeNull();
        expect(view.querySelectorAll('.jux-admin-widget-card')).toHaveLength(2);
        card(1).querySelector('.jux-admin-btn-remove').click();
        view.querySelector('.jux-admin-list-confirm-no').click();

        await save();
        expect(calls('DELETE', /Lists/).map((call) => call[0]).sort()).toEqual([
            'JuxHomepage/Lists/' + oscars.Id + '?deleteCollection=false',
            'JuxHomepage/Lists/' + pending.Id + '?deleteCollection=false'
        ]);
    });

    it('lists the entries of a list by state in a window, their titles as text, never as markup', async () => {
        await open();

        card(1).querySelector('.jux-admin-list-btn-correct').click();
        await settle();

        const dialog = view.querySelector('.jux-admin-list-dialog');
        expect(dialog.hasAttribute('open')).toBe(true);
        expect(dialog.querySelector('.jux-admin-list-dialog-title').textContent).toBe('admin.list.dialog.title');
        expect(dialog.querySelector('.jux-admin-list-search-input').type).toBe('text');
        expect(dialog.querySelector('b, i')).toBeNull();
        const tabs = [...dialog.querySelectorAll('.jux-admin-list-tab')];
        expect(tabs.map((tab) => tab.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false', 'false', 'false']);
        expect(dialog.querySelector('.jux-admin-list-entry-title').textContent).toBe('<i>Wings</i> (1927)');

        tabs[2].click();
        expect(dialog.querySelector('.jux-admin-list-entry-empty').textContent).toBe('admin.list.empty');
        dialog.querySelector('.jux-admin-list-dialog-close').click();
        expect(view.querySelector('.jux-admin-list-dialog')).toBeNull();
    });

    it('corrects an entry: one of its candidates, a title searched in the library, no match, or the correction removed', async () => {
        await open();
        card(1).querySelector('.jux-admin-list-btn-correct').click();
        await settle();
        const dialog = view.querySelector('.jux-admin-list-dialog');
        const bodies = () => calls('PUT', /\/Corrections$/).map((call) => JSON.parse(call[1].body));

        dialog.querySelector('.jux-admin-list-none').click();
        await settle();
        expect(bodies()).toEqual([{ Key: 'u:wings', ItemId: null, NoMatch: true }]);

        const search = dialog.querySelector('.jux-admin-list-search-input');
        search.value = 'wing';
        search.dispatchEvent(new Event('input'));
        await new Promise((r) => setTimeout(r, 350));
        await settle();
        expect(window.ApiClient.getItems.mock.calls[0][1]).toMatchObject({ searchTerm: 'wing', IncludeItemTypes: 'Movie,Series', Recursive: true });
        dialog.querySelector('.jux-admin-list-search-results .jux-admin-list-pick').click();
        await settle();
        expect(bodies()[1]).toEqual({ Key: 'u:wings', ItemId: 'i9', NoMatch: false });

        dialog.querySelectorAll('.jux-admin-list-tab')[1].click();
        expect([...dialog.querySelectorAll('.jux-admin-list-entry-actions > .jux-admin-list-pick')].map((b) => b.textContent)).toEqual(['Crash (Haggis)', 'Crash (Other)']);
        dialog.querySelector('.jux-admin-list-entry-actions > .jux-admin-list-pick').click();
        await settle();
        expect(bodies()[2]).toEqual({ Key: 't:crash|2004', ItemId: 'c1', NoMatch: false });

        dialog.querySelectorAll('.jux-admin-list-tab')[4].click();
        expect(dialog.querySelector('.jux-admin-list-entry-match').textContent).toBe('admin.list.matched');
        dialog.querySelector('.jux-admin-list-uncorrect').click();
        await settle();
        expect(bodies()[3]).toEqual({ Key: 't:heat|1995', ItemId: null, NoMatch: false });
    });

    it('shows a long list page by page', async () => {
        report.NotFound = Array.from({ length: ENTRIES_PER_PAGE * 2 + 5 }, (_, n) => ({ Key: 'k' + n, Title: 'Film ' + n, Year: 2000, Status: 'NotFound', Method: 'None', Candidates: [] }));
        await open();
        card(1).querySelector('.jux-admin-list-btn-correct').click();
        await settle();
        const dialog = view.querySelector('.jux-admin-list-dialog');

        expect(dialog.querySelectorAll('.jux-admin-list-entry')).toHaveLength(ENTRIES_PER_PAGE);
        expect(dialog.querySelector('.jux-admin-list-page-prev').disabled).toBe(true);
        dialog.querySelector('.jux-admin-list-page-next').click();
        dialog.querySelector('.jux-admin-list-page-next').click();
        expect(dialog.querySelectorAll('.jux-admin-list-entry')).toHaveLength(5);
        expect(dialog.querySelector('.jux-admin-list-entry-title').textContent).toBe('Film 40 (2000)');
        expect(dialog.querySelector('.jux-admin-list-page-next').disabled).toBe(true);
    });

    it('exports what the plugin keeps as a file named by the server', async () => {
        await open();
        const saved = [];
        const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function () { saved.push(this.download); });
        URL.createObjectURL = vi.fn(() => 'blob:x');
        URL.revokeObjectURL = vi.fn();
        fetchAnswers['GET JuxHomepage/Admin/Export'] = () => Promise.resolve({
            ok: true, status: 200, blob: () => Promise.resolve(new Blob(['zip'])),
            headers: { get: () => 'attachment; filename="jellyux-homepage-20261128-101500.zip"' }
        });

        view.querySelector('#juxBtnExport').click();
        await settle();

        click.mockRestore();
        expect(saved).toEqual(['jellyux-homepage-20261128-101500.zip']);
        expect(view.querySelector('#juxDataError').hidden).toBe(true);
    });

    it('imports a file only once confirmed, then loads the page again from the server', async () => {
        await open();
        const file = new File(['zip'], 'export.zip', { type: 'application/zip' });
        const input = view.querySelector('#juxImportFile');

        await send(input, file);
        expect(view.querySelector('.jux-admin-list-confirm .jux-admin-list-dialog-title').textContent).toBe('admin.data.import.title');
        view.querySelector('.jux-admin-list-confirm-cancel').click();
        await settle();
        expect(calls('POST', /Admin\/Import$/)).toHaveLength(0);

        const loads = window.ApiClient.getPluginConfiguration.mock.calls.length;
        await send(input, file);
        view.querySelector('.jux-admin-list-confirm-yes').click();
        await settle();

        const sent = calls('POST', /Admin\/Import$/)[0][1];
        expect(sent.body).toBe(file);
        expect(sent.headers['Content-Type']).toBe('application/zip');
        expect(window.ApiClient.getPluginConfiguration.mock.calls.length).toBe(loads + 1);
    });

    it('says why the server refused an imported file', async () => {
        await open();
        fetchAnswers['POST JuxHomepage/Admin/Import'] = () => json(400, { Error: 'NewerVersion' });

        await send(view.querySelector('#juxImportFile'), new File(['zip'], 'export.zip'));
        view.querySelector('.jux-admin-list-confirm-yes').click();
        await settle();

        const error = view.querySelector('#juxDataError');
        expect(error.hidden).toBe(false);
        expect(error.textContent).toBe('admin.data.error.NewerVersion');
        expect(window.Dashboard.hideLoadingMsg).toHaveBeenCalled();
    });

    it('offers to start again without corrections when they can no longer be read', async () => {
        report.CorrectionsDamaged = true;
        await open();
        card(1).querySelector('.jux-admin-list-btn-correct').click();
        await settle();
        const dialog = view.querySelector('.jux-admin-list-dialog');
        expect(dialog.querySelector('.jux-admin-list-dialog-error').textContent).toContain('admin.list.error.Damaged');

        report.CorrectionsDamaged = false;
        dialog.querySelector('.jux-admin-list-btn-reset').click();
        await settle();

        expect(calls('DELETE', /\/Corrections$/)).toHaveLength(1);
        expect(dialog.querySelector('.jux-admin-list-dialog-error').textContent).toBe('');
    });
});
