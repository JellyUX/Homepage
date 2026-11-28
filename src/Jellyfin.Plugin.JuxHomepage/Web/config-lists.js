// JellyUX Homepage admin page: the imported lists (their section card, the window that corrects their
// matches, and what deleting one does to its Jellyfin collection).
// Imported by config.js as ./configurationpage?name=juxhomepageconfiglistsjs, a plugin page of its own
// (Plugin.GetPages), so it is served like config.js, without cache headers.

import { nameFieldHtml, selectHtml, EDITORS } from './configurationpage?name=juxhomepageconfigeditorsjs';
import { SORT_OPTIONS, sortOption } from './configurationpage?name=juxhomepageconfigsectionsjs';

export var LIST_TYPE = 'jux.connected.importedlist';

// The entries of the correction window per page.
export var ENTRIES_PER_PAGE = 20;

// The states the correction window filters by: [tab, the list of the report it shows].
export var ENTRY_TABS = [
    ['notfound', 'NotFound'],
    ['ambiguous', 'Ambiguous'],
    ['year', 'MatchedByYearTolerance'],
    ['tmdb', 'MatchedByTmdb'],
    ['corrected', 'Corrected']
];

var POLL_DELAY_MS = 1500;
var POLL_TRIES = 20;
var SEARCH_DELAY_MS = 300;

// The figures of a report, as GET Lists gives them for each list.
export function summarizeReport(report) {
    return {
        State: report.State,
        Total: report.Total,
        Found: report.Found,
        NotFound: (report.NotFound || []).length,
        Ambiguous: (report.Ambiguous || []).length,
        ByTmdb: (report.MatchedByTmdb || []).length,
        TmdbState: report.TmdbState,
        CorrectionsDamaged: !!report.CorrectionsDamaged
    };
}

// The translation key of a refusal of the server (ImportedListError.Error), by its stable code.
export function listErrorKey(code, prefix) {
    return (prefix || 'admin.list.error.') + (/^[A-Za-z]+$/.test(code || '') ? code : 'Other');
}

function el(tag, className, text) {
    var node = document.createElement(tag);
    if (className) { node.className = className; }
    if (text !== undefined) { node.textContent = text; }
    return node;
}

function button(className, label) {
    var node = el('button', 'emby-button raised ' + className);
    node.type = 'button';
    node.appendChild(el('span', '', label));
    return node;
}

// Hands a file the server sent to the browser, to be saved under a name.
function saveBlob(blob, name) {
    var link = el('a');
    link.href = URL.createObjectURL(blob);
    link.download = name;
    link.click();
    URL.revokeObjectURL(link.href);
}

function listIdOf(self, w) {
    return self.getExtraParam(w, 'value');
}

function orderOptions(self) {
    return [['list', self.t('admin.list.order.list')]].concat(SORT_OPTIONS.map(function (opt) {
        return [opt[0] + ':' + opt[1], self.t(opt[2])];
    }));
}

function currentOrder(self, w) {
    var sort = sortOption(w);
    return self.getExtraParam(w, 'order') === 'sort' ? sort[0] + ':' + sort[1] : 'list';
}

function statusText(self, list) {
    if (list.Damaged && !list.SourceFormat) { return self.t('admin.list.error.Damaged'); }
    return self.t('admin.list.status', {
        format: self.t('admin.list.format.' + list.SourceFormat),
        count: list.EntryCount,
        date: new Date(list.UpdatedAtUtc).toLocaleDateString(self._currentLang())
    });
}

function countsText(self, matching) {
    if (!matching || matching.State !== 'Done') { return self.t('admin.list.matching'); }
    return self.t('admin.list.counts', { found: matching.Found, total: matching.Total, notfound: matching.NotFound, tmdb: matching.ByTmdb });
}

function listActionsHtml(self, i) {
    var html = '<div class="jux-admin-list-actions">';
    [['correct', 'admin.list.correct'], ['match', 'admin.list.match'], ['replace', 'admin.list.replace'], ['download', 'admin.list.download']].forEach(function (action) {
        html += '<button type="button" class="emby-button raised jux-admin-list-btn-' + action[0] + '" data-index="' + i + '"><span>' + self.escHtml(self.t(action[1])) + '</span></button>';
    });
    html += '<input type="file" accept=".csv,text/csv" class="jux-admin-list-replace-file" data-index="' + i + '" hidden';
    html += ' aria-label="' + self.escHtml(self.t('admin.list.replace')) + '" />';
    return html + '</div>';
}

function listBlockHtml(self, w, i) {
    var list = self._lists[listIdOf(self, w)];
    var html = '<div class="jux-admin-list-file">';
    if (!list && self._listsUnread && listIdOf(self, w)) {
        // The lists could not be read: no file input, which would make a second list beside the first.
        html += '<p class="jux-admin-list-status">' + self.escHtml(self.t('admin.list.error.Other')) + '</p>';
    } else if (!list) {
        html += '<div class="inputContainer">';
        html += '<label class="inputLabel inputLabelUnfocused" for="listFile_' + i + '">' + self.escHtml(self.t('admin.list.file.label')) + '</label>';
        html += '<input id="listFile_' + i + '" type="file" accept=".csv,text/csv" class="jux-admin-list-upload" data-index="' + i + '" />';
        html += '</div>';
        html += '<div class="fieldDescription jux-admin-field-error" id="listRequired_' + i + '" style="display:none;">' + self.escHtml(self.t('admin.list.error.NoFile')) + '</div>';
    } else {
        html += '<p class="jux-admin-list-status">' + self.escHtml(statusText(self, list)) + '</p>';
        html += '<p class="jux-admin-list-counts" id="listCounts_' + i + '" role="status">' + self.escHtml(countsText(self, list.Matching)) + '</p>';
        html += listActionsHtml(self, i);
    }
    html += '<div class="fieldDescription jux-admin-field-error jux-admin-list-error" id="listError_' + i + '" role="alert" hidden></div>';
    return html + '</div>';
}

// The editor of an imported list row: its file and matching, then the order of its titles.
EDITORS.importedlist = {
    render: function (self, w, i, defaultName) {
        var html = nameFieldHtml(self, w, i, defaultName) + listBlockHtml(self, w, i);
        html += '<div class="inputContainer">';
        html += '<label class="inputLabel inputLabelUnfocused" for="listOrder_' + i + '">' + self.escHtml(self.t('admin.list.order.label')) + '</label>';
        html += selectHtml(self, 'listOrder_' + i, 'jux-admin-list-order', orderOptions(self), currentOrder(self, w));
        return html + '</div>';
    },
    read: function (self, card, w) {
        var params = [{ Key: 'value', Value: listIdOf(self, w) }];
        var orderEl = card.querySelector('.jux-admin-list-order');
        var order = orderEl ? orderEl.value : currentOrder(self, w);
        if (order !== 'list') {
            params.push({ Key: 'order', Value: 'sort' });
            w.SortBy = order.split(':')[0];
            w.SortOrder = order.split(':')[1];
        }
        w.ExtraParams = params;
    }
};

// The members of the page that deal with the imported lists, merged into the page object.
export function listsTab(view, byId) {
    function request(method, route, body, fileType) {
        var headers = { Authorization: 'MediaBrowser Token="' + ApiClient.accessToken() + '"' };
        if (body !== undefined && !(body instanceof Blob)) {
            headers['Content-Type'] = 'application/json';
            body = JSON.stringify(body);
        } else if (body) {
            headers['Content-Type'] = fileType || 'text/csv';
        }
        return window.fetch(ApiClient.getUrl('JuxHomepage/' + route), { method: method, headers: headers, body: body });
    }

    // Resolves with the JSON of an answer, or rejects with the code the server refused with.
    function answer(response) {
        if (response.ok) { return response.status === 204 || response.status === 202 ? null : response.json(); }
        return response.json().catch(function () { return {}; }).then(function (refusal) {
            throw new Error(refusal && refusal.Error ? refusal.Error : 'Other');
        });
    }

    return {
        // The lists of the server by id, with the figures of their matching.
        _lists: {},
        // The lists whose section was removed from the page: id -> whether their collection goes too.
        _listDeletions: {},
        _listDialog: null,
        _listsBound: false,
        _listsUnread: false,

        isImportedList: function (widgetType) {
            return widgetType === LIST_TYPE;
        },

        // Reads the lists of the server; the first read binds the list actions of the cards.
        loadLists: function () {
            var self = this;
            if (!self._listsBound) {
                self._listsBound = true;
                self.bindLists();
            }
            return ApiClient.getJSON(ApiClient.getUrl('JuxHomepage/Lists')).then(function (lists) {
                self._lists = {};
                (lists || []).forEach(function (list) { self._lists[list.Id] = list; });
                self._listsUnread = false;
            }).catch(function () {
                self._lists = {};
                self._listsUnread = true;
            });
        },

        // A list row cannot be saved before its file was sent.
        listRequiredError: function (w, i) {
            return this.isImportedList(w.WidgetType) && !this._lists[listIdOf(this, w)]
                ? { errorId: 'listRequired_' + i, fieldId: 'listFile_' + i }
                : null;
        },

        showListError: function (index, code) {
            var error = byId('listError_' + index);
            if (!error) { return; }
            error.textContent = code ? this.t(listErrorKey(code)) : '';
            error.hidden = !code;
        },

        // Shows the figures of a list again while its matching runs, without rendering the cards anew.
        watchList: function (id, tries) {
            var self = this;
            if (!view.isConnected || tries <= 0) { return; }
            request('GET', 'Lists/' + id + '/Report').then(answer).then(function (report) {
                if (!self._lists[id]) { return; }
                self._lists[id].Matching = summarizeReport(report);
                self.state.sortedWidgets.forEach(function (w, i) {
                    var counts = listIdOf(self, w) === id ? byId('listCounts_' + i) : null;
                    if (counts) { counts.textContent = countsText(self, self._lists[id].Matching); }
                });
                if (report.State !== 'Done') {
                    window.setTimeout(function () { self.watchList(id, tries - 1); }, POLL_DELAY_MS);
                }
            }).catch(function () {});
        },

        // Sends the file of a new list, or of a list whose file is replaced; the row keeps the list.
        sendListFile: function (index, file) {
            var self = this;
            var row = self.state.sortedWidgets[index];
            var known = self._lists[listIdOf(self, row)];
            if (!file || !row) { return Promise.resolve(); }
            self.showListError(index, '');
            return (known ? request('PUT', 'Lists/' + known.Id + '/Source', file) : request('POST', 'Lists', file)).then(answer).then(function (list) {
                self.readDomIntoState();
                self._lists[list.Id] = list;
                // A section without a name of its own takes the name of its list, as a row takes the label of its value.
                if (!known && !row.CustomDisplayName && list.Name) { row.CustomDisplayName = list.Name; }
                row.ExtraParams = [{ Key: 'value', Value: list.Id }].concat(row.ExtraParams.filter(function (p) { return p.Key !== 'value'; }));
                self.renderWidgets();
                self.watchList(list.Id, POLL_TRIES);
            }).catch(function (err) { self.showListError(index, err.message); });
        },

        matchListAgain: function (index) {
            var self = this;
            var id = listIdOf(self, self.state.sortedWidgets[index]);
            self.showListError(index, '');
            return request('POST', 'Lists/' + id + '/Match').then(answer).then(function () {
                self._lists[id].Matching = null;
                self.watchList(id, POLL_TRIES);
            }).catch(function (err) { self.showListError(index, err.message); });
        },

        downloadList: function (index) {
            var self = this;
            var list = self._lists[listIdOf(self, self.state.sortedWidgets[index])];
            return request('GET', 'Lists/' + list.Id + '/Source').then(function (response) {
                if (!response.ok) { throw new Error('Other'); }
                return response.blob();
            }).then(function (blob) {
                saveBlob(blob, (list.Name || 'list') + '.csv');
            }).catch(function (err) { self.showListError(index, err.message); });
        },

        // Removes the row of a list from the page; the list itself is deleted once the page is saved.
        removeListRow: function (index, deleteCollection) {
            this.readDomIntoState();
            var id = listIdOf(this, this.state.sortedWidgets[index]);
            if (this._lists[id]) { this._listDeletions[id] = deleteCollection; }
            this.state.sortedWidgets.splice(index, 1);
            this.populateAddSelect();
            this.renderWidgets();
        },

        // Asks whether the collection of a list goes with it; a list without a collection needs no answer.
        askListRemoval: function (index) {
            var self = this;
            var list = self._lists[listIdOf(self, self.state.sortedWidgets[index])];
            if (!list || !list.HasCollection) {
                self.removeListRow(index, false);
                return;
            }
            self.askInDialog('admin.list.delete.', [['yes', true], ['no', false], ['cancel', null]], function (deleteCollection) {
                self.removeListRow(index, deleteCollection);
            });
        },

        // Asks a question in a window: its title and text are the keys under a prefix, each choice a button
        // named by its key; a choice whose value is null only closes the window.
        askInDialog: function (prefix, choices, onChoice) {
            var self = this;
            var dialog = el('dialog', 'jux-admin-list-dialog jux-admin-list-confirm');
            var title = el('h3', 'jux-admin-list-dialog-title', self.t(prefix + 'title'));
            title.id = 'juxListConfirmTitle';
            dialog.setAttribute('aria-labelledby', title.id);
            dialog.appendChild(title);
            dialog.appendChild(el('p', '', self.t(prefix + 'text')));
            var actions = el('div', 'jux-admin-list-actions');
            choices.forEach(function (choice) {
                var choiceButton = button('jux-admin-list-confirm-' + choice[0], self.t(prefix + choice[0]));
                choiceButton.addEventListener('click', function () {
                    dialog.close();
                    if (choice[1] !== null) { onChoice(choice[1]); }
                });
                actions.appendChild(choiceButton);
            });
            dialog.appendChild(actions);
            dialog.addEventListener('close', function () { dialog.remove(); });
            view.appendChild(dialog);
            dialog.showModal();
        },

        // ---- The export and the import of everything the plugin keeps (Settings tab).

        showDataError: function (code) {
            var error = byId('juxDataError');
            error.textContent = code ? this.t(listErrorKey(code, 'admin.data.error.')) : '';
            error.hidden = !code;
        },

        exportData: function () {
            var self = this;
            self.showDataError('');
            return request('GET', 'Admin/Export').then(function (response) {
                if (!response.ok) { throw new Error('Other'); }
                var name = /filename="?([^";]+)/.exec((response.headers && response.headers.get('Content-Disposition')) || '');
                return response.blob().then(function (blob) { saveBlob(blob, name ? name[1] : 'jellyux-homepage.zip'); });
            }).catch(function (err) { self.showDataError(err.message); });
        },

        // Replaces what the server keeps by the content of a file, once the administrator confirmed it;
        // the page is then loaded again from the server.
        importData: function (file) {
            var self = this;
            if (!file) { return; }
            self.showDataError('');
            self.askInDialog('admin.data.import.', [['yes', true], ['cancel', null]], function () {
                Dashboard.showLoadingMsg();
                request('POST', 'Admin/Import', file, 'application/zip').then(answer).then(function () {
                    self._listDeletions = {};
                    self.loadConfig();
                }).catch(function (err) {
                    Dashboard.hideLoadingMsg();
                    self.showDataError(err.message);
                });
            });
        },

        // After a save: deletes the lists whose section was removed and is not back on the page.
        flushListDeletions: function () {
            var self = this;
            var shown = self.state.sortedWidgets.map(function (w) { return listIdOf(self, w); });
            var pending = self._listDeletions;
            self._listDeletions = {};
            return Promise.all(Object.keys(pending).filter(function (id) { return shown.indexOf(id) === -1; }).map(function (id) {
                return request('DELETE', 'Lists/' + id + '?deleteCollection=' + (pending[id] ? 'true' : 'false')).then(answer).then(function () {
                    delete self._lists[id];
                }).catch(function (err) {
                    // Kept for the next save, and said: the choice about the collection was not carried out.
                    console.error('[JellyUX Config] List ' + id + ' was not deleted:', err);
                    self._listDeletions[id] = pending[id];
                    self.showDataError(err.message === 'Refused' ? 'CollectionRefused' : 'ListNotDeleted');
                });
            }));
        },

        // ---- The window that corrects the matches of a list.

        openListDialog: function (index) {
            var self = this;
            var list = self._lists[listIdOf(self, self.state.sortedWidgets[index])];
            var dialog = el('dialog', 'jux-admin-list-dialog');
            var title = el('h3', 'jux-admin-list-dialog-title', self.t('admin.list.dialog.title', { name: list.Name || self.translatedWidgetName(LIST_TYPE, self.getDescriptor(LIST_TYPE)) }));
            title.id = 'juxListDialogTitle';
            dialog.setAttribute('aria-labelledby', title.id);
            var close = button('jux-admin-list-dialog-close', self.t('admin.list.dialog.close'));
            close.addEventListener('click', function () { dialog.close(); });
            var head = el('div', 'jux-admin-list-dialog-head');
            head.appendChild(title);
            head.appendChild(close);
            dialog.appendChild(head);
            ['tabs', 'error', 'entries', 'pager'].forEach(function (part) {
                dialog.appendChild(el(part === 'entries' ? 'ul' : 'div', 'jux-admin-list-dialog-' + part));
            });
            dialog.querySelector('.jux-admin-list-dialog-tabs').setAttribute('role', 'tablist');
            dialog.querySelector('.jux-admin-list-dialog-error').setAttribute('role', 'alert');
            dialog.addEventListener('close', function () {
                self._listDialog = null;
                dialog.remove();
                self.watchList(list.Id, 1);
            });
            view.appendChild(dialog);
            self._listDialog = { el: dialog, id: list.Id, tab: ENTRY_TABS[0][0], page: 0, report: null };
            dialog.showModal();
            return self.loadListReport(POLL_TRIES);
        },

        // Reads the report of the open window, again while the matching that follows a correction runs.
        loadListReport: function (tries) {
            var self = this;
            var open = self._listDialog;
            if (!open) { return Promise.resolve(); }
            return request('GET', 'Lists/' + open.id + '/Report').then(answer).then(function (report) {
                if (self._listDialog !== open) { return null; }
                if (report.State === 'Running' && tries > 1) {
                    return new Promise(function (resolve) { window.setTimeout(resolve, POLL_DELAY_MS); }).then(function () {
                        return self.loadListReport(tries - 1);
                    });
                }
                open.report = report;
                self.renderListDialog();
                return null;
            }).catch(function (err) { self.showListDialogError(err.message); });
        },

        showListDialogError: function (code) {
            var open = this._listDialog;
            if (!open) { return; }
            var error = open.el.querySelector('.jux-admin-list-dialog-error');
            error.textContent = code ? this.t(listErrorKey(code)) : '';
            if (code !== 'Damaged') { return; }
            var reset = button('jux-admin-list-btn-reset', this.t('admin.list.reset'));
            reset.addEventListener('click', this.resetListCorrections.bind(this));
            error.appendChild(reset);
        },

        resetListCorrections: function () {
            var self = this;
            return request('DELETE', 'Lists/' + self._listDialog.id + '/Corrections').then(answer).then(function () {
                self.showListDialogError('');
                return self.loadListReport(POLL_TRIES);
            }).catch(function (err) { self.showListDialogError(err.message); });
        },

        // Saves the correction of an entry: a title to pin, no match at all, or the correction removed.
        correctListEntry: function (entry, itemId, noMatch) {
            var self = this;
            self.showListDialogError('');
            return request('PUT', 'Lists/' + self._listDialog.id + '/Corrections', { Key: entry.Key, ItemId: itemId || null, NoMatch: !!noMatch }).then(answer).then(function () {
                return self.loadListReport(POLL_TRIES);
            }).catch(function (err) { self.showListDialogError(err.message); });
        },

        renderListDialog: function () {
            var self = this;
            var open = self._listDialog;
            var report = open.report;
            var tabs = open.el.querySelector('.jux-admin-list-dialog-tabs');
            tabs.textContent = '';
            ENTRY_TABS.forEach(function (tab) {
                var tabButton = button('jux-admin-list-tab', self.t('admin.list.tab.' + tab[0], { count: (report[tab[1]] || []).length }));
                tabButton.setAttribute('role', 'tab');
                tabButton.setAttribute('aria-selected', open.tab === tab[0] ? 'true' : 'false');
                tabButton.addEventListener('click', function () {
                    open.tab = tab[0];
                    open.page = 0;
                    self.renderListDialog();
                });
                tabs.appendChild(tabButton);
            });
            if (report.CorrectionsDamaged) { self.showListDialogError('Damaged'); }
            var entries = report[ENTRY_TABS.filter(function (tab) { return tab[0] === open.tab; })[0][1]] || [];
            var pages = Math.max(1, Math.ceil(entries.length / ENTRIES_PER_PAGE));
            open.page = Math.min(open.page, pages - 1);
            var list = open.el.querySelector('.jux-admin-list-dialog-entries');
            list.textContent = '';
            entries.slice(open.page * ENTRIES_PER_PAGE, (open.page + 1) * ENTRIES_PER_PAGE).forEach(function (entry) {
                list.appendChild(self.listEntryRow(entry));
            });
            if (!entries.length) { list.appendChild(el('li', 'jux-admin-list-entry-empty', self.t('admin.list.empty'))); }
            self.renderListPager(pages);
        },

        renderListPager: function (pages) {
            var self = this;
            var open = self._listDialog;
            var pager = open.el.querySelector('.jux-admin-list-dialog-pager');
            pager.textContent = '';
            if (pages < 2) { return; }
            [['prev', -1], ['next', 1]].forEach(function (step) {
                var stepButton = button('jux-admin-list-page-' + step[0], self.t('admin.list.' + step[0]));
                stepButton.disabled = open.page + step[1] < 0 || open.page + step[1] >= pages;
                stepButton.addEventListener('click', function () {
                    open.page += step[1];
                    self.renderListDialog();
                });
                pager.appendChild(stepButton);
            });
            pager.insertBefore(el('span', 'jux-admin-list-page', self.t('admin.list.page', { page: open.page + 1, pages: pages })), pager.lastChild);
        },

        // One entry of the window: its title, what it is matched to, and the ways to correct it.
        listEntryRow: function (entry) {
            var self = this;
            var row = el('li', 'jux-admin-list-entry');
            var text = el('div', 'jux-admin-list-entry-text');
            text.appendChild(el('span', 'jux-admin-list-entry-title', entry.Title + (entry.Year ? ' (' + entry.Year + ')' : '')));
            if (entry.ItemName) { text.appendChild(el('span', 'jux-admin-list-entry-match', self.t('admin.list.matched', { name: entry.ItemName }))); }
            row.appendChild(text);
            var actions = el('div', 'jux-admin-list-entry-actions');
            (entry.Candidates || []).forEach(function (candidate) {
                var pick = button('jux-admin-list-pick', candidate.Name);
                pick.addEventListener('click', function () { self.correctListEntry(entry, candidate.Id, false); });
                actions.appendChild(pick);
            });
            actions.appendChild(self.listEntrySearch(entry));
            var corrected = entry.Method === 'Manual';
            if (!corrected || entry.Status === 'Found') {
                var none = button('jux-admin-list-none', self.t('admin.list.nomatch'));
                none.addEventListener('click', function () { self.correctListEntry(entry, null, true); });
                actions.appendChild(none);
            }
            if (corrected) {
                var undo = button('jux-admin-list-uncorrect', self.t('admin.list.uncorrect'));
                undo.addEventListener('click', function () { self.correctListEntry(entry, null, false); });
                actions.appendChild(undo);
            }
            row.appendChild(actions);
            return row;
        },

        // The search of a library title to pin an entry to: the movies and series whose name holds what is typed.
        listEntrySearch: function (entry) {
            var self = this;
            var box = el('div', 'jux-admin-list-search');
            var input = el('input', 'emby-input jux-admin-list-search-input');
            input.type = 'text';
            input.setAttribute('inputmode', 'search');
            input.setAttribute('autocomplete', 'off');
            input.setAttribute('aria-label', self.t('admin.list.search.label', { title: entry.Title }));
            input.placeholder = self.t('admin.list.search.placeholder');
            var results = el('div', 'jux-admin-list-search-results');
            var timer = null;
            input.addEventListener('input', function () {
                window.clearTimeout(timer);
                timer = window.setTimeout(function () { self.searchLibrary(input.value.trim(), entry, results); }, SEARCH_DELAY_MS);
            });
            box.appendChild(input);
            box.appendChild(results);
            return box;
        },

        searchLibrary: function (term, entry, results) {
            var self = this;
            results.textContent = '';
            if (term.length < 2) { return Promise.resolve(); }
            var query = { searchTerm: term, IncludeItemTypes: 'Movie,Series', Recursive: true, Limit: 6 };
            return ApiClient.getItems(ApiClient.getCurrentUserId(), query).then(function (found) {
                results.textContent = '';
                (found.Items || []).forEach(function (item) {
                    var pick = button('jux-admin-list-pick', item.Name + (item.ProductionYear ? ' (' + item.ProductionYear + ')' : ''));
                    pick.addEventListener('click', function () { self.correctListEntry(entry, item.Id, false); });
                    results.appendChild(pick);
                });
                if (!(found.Items || []).length) { results.appendChild(el('span', 'jux-admin-list-entry-empty', self.t('admin.list.search.none'))); }
            }).catch(function () { self.showListDialogError('Other'); });
        },

        // Binds the list actions of the cards once, on the list of cards itself: the cards are rendered anew
        // on every change. The remove button of a list row is caught before the Sections tab removes the row.
        bindLists: function () {
            var self = this;
            var cards = byId('juxWidgetList');
            var importFile = byId('juxImportFile');
            byId('juxBtnExport').addEventListener('click', function () { self.exportData(); });
            byId('juxBtnImport').addEventListener('click', function () { importFile.click(); });
            importFile.addEventListener('change', function () {
                self.importData(importFile.files[0]);
                importFile.value = '';
            });
            var actions = { correct: 'openListDialog', match: 'matchListAgain', download: 'downloadList' };
            cards.addEventListener('click', function (event) {
                var target = event.target.closest('button');
                var index = target ? parseInt(target.getAttribute('data-index'), 10) : NaN;
                var row = self.state.sortedWidgets[index];
                if (!row || !self.isImportedList(row.WidgetType)) { return; }
                if (target.classList.contains('jux-admin-btn-remove')) {
                    event.stopPropagation();
                    self.askListRemoval(index);
                    return;
                }
                var action = Object.keys(actions).filter(function (name) { return target.classList.contains('jux-admin-list-btn-' + name); })[0];
                if (action) { self[actions[action]](index); }
                if (target.classList.contains('jux-admin-list-btn-replace')) { target.parentNode.querySelector('.jux-admin-list-replace-file').click(); }
            }, true);
            cards.addEventListener('change', function (event) {
                var input = event.target;
                if (input.classList.contains('jux-admin-list-upload') || input.classList.contains('jux-admin-list-replace-file')) {
                    self.sendListFile(parseInt(input.getAttribute('data-index'), 10), input.files[0]);
                }
            });
        }
    };
}
