'use strict';

// JellyUX History tab: the Movies list, and the two sub-tabs Movies | Series (FEAT-03).
// TODO_V3.md Phase 6.2, visually reworked in Phase 6 bis to use the shared window.JuxUI helpers
// (Web/jux-ui.js) instead of a bare <select> and inline styles: a native-look sort dialog, a loading
// spinner, and an icon-based empty state.
//
// Built on the shared list tab of jux-ui.js (JuxUI.createListTab, TODO_V4.md 5.1), like
// jux-watchlist.js and jux-progress.js.
//
// Unlike Series Progress, each row here is a plain BaseItemDto (see
// Watchlist/MovieHistoryViewService.cs -- history rows need no extra per-item fields, the last-played
// date is already on BaseItemDto.UserData), so this file only needs to add one thing per card: a
// favorite-toggle button, via Jellyfin's own native endpoint (the same one the classic favorite heart
// uses elsewhere in the app) -- scoped to this view only, not a global card hook.
(function () {
    if (typeof window.juxHistory !== 'undefined') {
        return;
    }

    function _sortOptions(t) {
        return [
            { value: 'LastPlayed', label: t.sortLastPlayed },
            { value: 'SortName', label: t.sortName }
        ];
    }

    function _decorateCards(container, items, t) {
        var byId = {};
        for (var i = 0; i < items.length; i++) {
            byId[items[i].Id] = items[i];
        }

        // "Watched on ...": the absolute date and time of the last play, as KefinTweaks shows it
        // (TODO_V4.md 8.5, F-58), as one more text line of the card, styled like the line above it
        // (cardBuilder puts these lines straight in the card box, with no footer around them).
        var lang = window.JuxCore.resolveLang();
        Array.prototype.forEach.call(container.querySelectorAll('.card[data-id]'), function (card) {
            var item = byId[card.getAttribute('data-id')];
            var date = item && _formatWatchedDate(item.UserData && item.UserData.LastPlayedDate, lang);
            var lines = card.querySelectorAll('.cardText');
            var last = lines[lines.length - 1];
            if (!date || !last) { return; }

            var line = document.createElement('div');
            line.className = last.className.replace('cardText-first', 'cardText-secondary') + ' jux-history-date';
            line.textContent = t.watchedOn.replace('{date}', date);
            line.title = t.watchedOn.replace('{date}', _formatWatchedDate(item.UserData.LastPlayedDate, lang, true));
            last.parentNode.insertBefore(line, last.nextSibling);
        });

        var overlays = container.querySelectorAll('.cardOverlayContainer');
        Array.prototype.forEach.call(overlays, function (overlay) {
            var card = overlay.closest('.card[data-id]');
            var item = card && byId[card.getAttribute('data-id')];
            if (!item) { return; }

            // The favorite state lives with the button and follows each confirmed toggle, so every
            // click flips the current state, not the one of the first render (F-52).
            var state = { favorite: !!(item.UserData && item.UserData.IsFavorite) };

            var button = document.createElement('button');
            button.type = 'button';
            button.setAttribute('is', 'paper-icon-button-light');
            button.className = 'cardOverlayButton cardOverlayButton-hover itemAction paper-icon-button-light jux-history-favorite-toggle';
            button.title = state.favorite ? t.removeFavorite : t.addFavorite;

            var icon = document.createElement('span');
            icon.className = 'material-icons ' + (state.favorite ? 'favorite' : 'favorite_border');
            icon.setAttribute('aria-hidden', 'true');
            button.appendChild(icon);

            button.addEventListener('click', function (event) {
                event.preventDefault();
                event.stopPropagation();
                _toggleFavorite(item.Id, state, button, icon, t);
            });

            overlay.appendChild(button);
        });
    }

    // The card shows the day, which fits a phone-width card; the time is in the tooltip.
    function _formatWatchedDate(value, lang, withTime) {
        if (!value) { return ''; }
        var date = new Date(value);
        if (isNaN(date.getTime())) { return ''; }
        var options = { day: 'numeric', month: 'short', year: 'numeric' };
        if (withTime) {
            options.hour = '2-digit';
            options.minute = '2-digit';
        }
        return date.toLocaleString(lang, options);
    }

    // The two tiles above the list (F-58): every watched movie and those of this month, from the
    // Statistics route (the same History cache, no library query). A failure only leaves them out.
    function _renderTiles(container, lang) {
        if (!container || !window.ApiClient) { return; }
        var t = window.JuxCore.labels('history', lang);
        window.JuxCore.getStatistics(window.ApiClient.getCurrentUserId()).then(function (stats) {
            container.innerHTML =
                window.JuxUI.buildStatCard('movie', stats.MoviesWatched, t.moviesWatched) +
                window.JuxUI.buildStatCard('calendar_month', stats.MoviesWatchedThisMonth, t.moviesThisMonth);
        }).catch(function (err) {
            console.error('[JellyUX] History tiles fetch failed:', err);
            container.remove();
        });
    }

    // Favorite toggle via Jellyfin's own native endpoint (POST/DELETE
    // /Users/{userId}/FavoriteItems/{itemId}) -- no JellyUX endpoint needed, same convention already
    // used for the Watchlist toggle's underlying Likes field.
    function _toggleFavorite(itemId, state, button, icon, t) {
        if (!window.ApiClient || button.disabled) { return; }
        var userId = window.ApiClient.getCurrentUserId();
        var nowFavorite = !state.favorite;

        button.disabled = true;
        window.ApiClient.updateFavoriteStatus(userId, itemId, nowFavorite).then(function () {
            state.favorite = nowFavorite;
            icon.className = 'material-icons ' + (nowFavorite ? 'favorite' : 'favorite_border');
            button.title = nowFavorite ? t.removeFavorite : t.addFavorite;
        }).catch(function (err) {
            console.error('[JellyUX] Failed to toggle favorite state:', err);
        }).then(function () {
            button.disabled = false;
        });
    }

    window.juxHistory = window.JuxUI.createListTab({
        id: 'history',
        endpoint: 'JuxHomepage/MovieHistory/Items',
        logName: 'Movie History',
        labels: 'history',
        paneId: 'jux-tab-history-movies',
        button: false,
        title: false,
        state: { sortBy: 'LastPlayed', sortOrder: 'Descending' },
        sortOptions: _sortOptions,
        emptyIcon: 'movie',
        decorate: _decorateCards,
        header: _renderTiles
    });

    window.JuxCore.readTabsAhead(window.juxHistory.readAhead);

    // -------------------------------------------------------------------------
    // History tab (FEAT-03): the Movies list above and the Series progress of jux-progress.js, as two
    // sub-tabs of one home tab. A sub-tab reads its list only when it is opened; the one shown is kept
    // in the address (&sub=movies|series), Movies by default.
    // -------------------------------------------------------------------------

    var SUBS = ['movies', 'series'];

    function _subOf(hash) {
        var match = /[?&]sub=(movies|series)(?:&|$)/.exec(hash || '');
        return match ? match[1] : SUBS[0];
    }

    // The address with its sub-tab set, other parameters kept; an empty address is the home page.
    function _withSub(hash, sub) {
        var home = !hash || hash === '#' || hash === '#/' ? '#/home' : hash;
        var bare = home.replace(/([?&])sub=[^&]*(&|$)/, function (m, lead, tail) { return tail ? lead : ''; });
        return bare + (bare.indexOf('?') < 0 ? '?' : '&') + 'sub=' + sub;
    }

    function _listOf(sub) {
        return sub === 'series' ? window.juxProgress : window.juxHistory;
    }

    function _buildTabHtml(lang) {
        var t = window.JuxCore.labels('history', lang);
        var names = { movies: t.subMovies, series: t.subSeries };
        var html = '<h2 class="sectionTitle sectionTitle-cards jux-section-title-container padded-left padded-right">' +
            window.JuxCore.escHtml(window.JuxCore.t('client.tabs.history')) + '</h2>' +
            '<div class="jux-subtabs padded-left padded-right" role="tablist">';
        SUBS.forEach(function (sub) {
            html += '<button type="button" role="tab" class="jux-subtab" id="jux-subtab-' + sub + '" data-sub="' + sub + '"' +
                ' aria-controls="jux-tab-history-' + sub + '" aria-selected="false" tabindex="-1">' +
                window.JuxCore.escHtml(names[sub]) + '</button>';
        });
        html += '</div>';
        SUBS.forEach(function (sub) {
            html += '<div class="jux-subpane" id="jux-tab-history-' + sub + '" role="tabpanel" aria-labelledby="jux-subtab-' + sub + '" hidden>' +
                '<div class="sections"></div></div>';
        });
        return html;
    }

    function _selectSub(root, sub) {
        Array.prototype.forEach.call(root.querySelectorAll('.jux-subtab'), function (button) {
            var on = button.getAttribute('data-sub') === sub;
            button.setAttribute('aria-selected', on ? 'true' : 'false');
            button.tabIndex = on ? 0 : -1;
        });
        Array.prototype.forEach.call(root.querySelectorAll('.jux-subpane'), function (pane) {
            pane.hidden = pane.id !== 'jux-tab-history-' + sub;
        });
    }

    // The Legacy tab bar keeps the tab out of the address: name it, so a reload opens History on this sub-tab.
    function _setAddressSub(sub) {
        var button = document.getElementById('jux-tabbtn-history');
        var hash = '#/home?tab=' + (button ? button.getAttribute('data-index') : '3');
        if (window.history && window.history.replaceState) {
            window.history.replaceState(window.history.state, '', _withSub(hash, sub));
        }
    }

    function _openSub(root, sub, inAddress) {
        _selectSub(root, sub);
        if (inAddress) {
            _setAddressSub(sub);
        }
        var list = _listOf(sub);
        if (list) {
            list.render();
        }
    }

    // Left and right arrows move between the two sub-tabs, as in a native tab list.
    function _onSubKey(root, event) {
        if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') { return; }
        var buttons = Array.prototype.slice.call(root.querySelectorAll('.jux-subtab'));
        var next = buttons[(buttons.indexOf(event.target) + 1) % buttons.length];
        event.preventDefault();
        next.focus();
        _openSub(root, next.getAttribute('data-sub'), true);
    }

    function openTab() {
        var pane = window.JuxCore.homePane('jux-tab-history');
        var root = pane && pane.querySelector('.sections');
        if (!root) { return; }
        root.innerHTML = _buildTabHtml(window.JuxCore.resolveLang());
        root.querySelector('.jux-subtabs').addEventListener('click', function (event) {
            var button = event.target.closest('.jux-subtab');
            if (button) { _openSub(root, button.getAttribute('data-sub'), true); }
        });
        root.querySelector('.jux-subtabs').addEventListener('keydown', function (event) { _onSubKey(root, event); });
        _openSub(root, _subOf(window.location.hash), false);
    }

    // The Modern layout of Jellyfin 12 (jux-tab-modern.js), whose History entry may sit in a menu drawer
    // not rendered yet on a narrow screen: the layout says the tab is there, not a visible entry.
    function _modern() {
        return !!(window.juxTabModern && window.juxTabModern.isModern());
    }

    // Whether the History tab can be opened: the Legacy tab button, or the Modern layout.
    function available() {
        return !!document.getElementById('jux-tabbtn-history') || _modern();
    }

    // Opens the History tab on one sub-tab the way a user does, through its tab button (Legacy) or its
    // address (Modern) (the "See progress" button of the Statistics tab opens Series). The address names
    // the History tab, so a reload or a shared link opens it again (R11).
    function showSub(sub) {
        var button = document.getElementById('jux-tabbtn-history');
        if (button) {
            _setAddressSub(sub);
            button.click();
        } else if (_modern()) {
            window.location.hash = '#/home?tab=3&sub=' + sub;
        }
    }

    window.juxHistoryTab = { open: openTab, show: showSub, available: available };

    document.addEventListener('click', function (event) {
        if (event.target.closest('#jux-tabbtn-history')) {
            openTab();
        }
    });

    // Opened before this script arrived (PERF-10.b): opened now.
    function _openIfShown() {
        if (window.JuxCore.paneOpen('jux-tab-history')) {
            openTab();
        }
    }

    _openIfShown();

    // Guarded UMD-lite export (same convention as jux-watchlist.js), so Vitest can exercise the pure
    // functions directly without a real browser/DOM.
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = {
            _sortOptions: _sortOptions,
            _buildShellHtml: window.juxHistory.buildShellHtml,
            _decorateCards: _decorateCards,
            _formatWatchedDate: _formatWatchedDate,
            _renderTiles: _renderTiles,
            _subOf: _subOf,
            _withSub: _withSub,
            openTab: openTab,
            _openIfShown: _openIfShown,
            showSub: showSub
        };
    }
})();
