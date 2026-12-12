// Injects the 3 JellyUX tab buttons (Watchlist/History/Statistics) into the home page's
// native tab bar (.emby-tabs-slider), so they sit alongside the built-in "Home"/"Favorites" tabs.
//
// TODO_V3.md Phase 4.1. Modeled directly on the jellyfin-plugin-custom-tabs approach (verified
// against its real source, not just its README): a plain <button data-index="N"> appended into
// .emby-tabs-slider is enough -- Jellyfin's native "emby-tabs" custom element handles the click and
// visibility toggling itself, keyed by DOM position among the home view's .tabContent panes. N is
// therefore read from the real position of each pane spliced by Inject/TransformationPatches.cs,
// not hardcoded: another plugin's pane before ours would shift it (TODO_V4.md 4.1, F-12).
//
// The tab bar is rebuilt from scratch by React on every view mount (home.js calls setTabs(), which
// replaces .headerTabs innerHTML entirely), so this script must re-run each time a view is shown, not
// just once at initial page load (see the viewshow listener at the end).
if (typeof window.juxTabInjector === 'undefined') {
    window.juxTabInjector = {
        // buttonId is deliberately distinct from the content pane's id (jux-tab-* -- see
        // Inject/TransformationPatches.cs's HomeTabIds, spliced server-side into the home-html
        // chunk): reusing the same id for both caused document.getElementById(paneId) to always
        // find the (always-present) pane and wrongly conclude the button already existed, so no
        // button was ever created. Bug found by live DOM inspection on jellyux-test.
        tabs: [
            { buttonId: 'jux-tabbtn-watchlist', paneId: 'jux-tab-watchlist', label: 'client.tabs.watchlist' },
            { buttonId: 'jux-tabbtn-history', paneId: 'jux-tab-history', label: 'client.tabs.history' },
            { buttonId: 'jux-tabbtn-statistics', paneId: 'jux-tab-statistics', label: 'client.tabs.statistics', shortLabel: 'client.tabs.statisticsShort' }
        ],

        init: function () {
            var target = this.retiredTabTarget(window.location.hash);
            if (target) {
                window.location.replace(target);
                return;
            }
            this.waitForUI();
        },

        // FEAT-03.b: Progress became a sub-tab of History, so Statistics moved from tab 5 to tab 4. The
        // address of an old link to tab 5, or null when the address names a live tab (3 and 4 still do,
        // so they are kept). Jellyfin Enhanced adds its pages as native tabs from tab 5 and names the page
        // of its links with jeTab: those are left alone.
        retiredTabTarget: function (hash) {
            if (!/^#\/home(\.html)?\?/.test(hash || '') || !/[?&]tab=5(&|$)/.test(hash) || /[?&]jeTab=/.test(hash)) {
                return null;
            }
            return hash.replace(/([?&])tab=5(?=&|$)/, '$1tab=4');
        },

        // One poller at a time, every 200 ms for at most 10 s (Annexe.a: init runs at load and on every
        // viewshow, and each call used to start its own endless poller while the bar was missing;
        // test: jux-tab-injector.test.js "keeps one poller").
        _waitTimer: null,
        _waitTries: 0,

        waitForUI: function () {
            var self = this;
            if (!_legacyHome(window.location.hash)) {
                return;
            }

            if (document.querySelector('.emby-tabs-slider')) {
                self.createTabs();
                return;
            }
            if (self._waitTimer !== null) {
                return;
            }
            self._waitTries = 0;
            self._waitTimer = setInterval(function () {
                self._waitTries++;
                var found = !!document.querySelector('.emby-tabs-slider');
                if (found || self._waitTries >= 50) {
                    clearInterval(self._waitTimer);
                    self._waitTimer = null;
                    if (found) {
                        self.waitForUI();
                    }
                }
            }, 200);
        },

        createTabs: function () {
            var tabsSlider = document.querySelector('.emby-tabs-slider');
            if (!tabsSlider || _nativeTabsOnly()) {
                _leaveJuxTab(tabsSlider);
                return;
            }

            if (tabsSlider.querySelector('#' + this.tabs[0].buttonId)) {
                // Already created for this view mount.
                return;
            }

            this.tabs.forEach(function (tab) {
                if (document.getElementById(tab.buttonId)) {
                    return;
                }

                var paneIndex = _paneIndex(tab.paneId);
                if (paneIndex < 0) {
                    return;
                }

                var title = document.createElement('div');
                title.className = 'emby-button-foreground';
                title.appendChild(_label('jux-tab-label', window.JuxCore.t(tab.label)));
                // A narrow screen shows the short label instead (jux-ui.css), so more tabs fit (F-47).
                if (tab.shortLabel) {
                    title.appendChild(_label('jux-tab-label-short', window.JuxCore.t(tab.shortLabel)));
                    title.firstChild.classList.add('jux-tab-label-long');
                }

                // NOT document.createElement('button', { is: 'emby-button' }): confirmed live on
                // jellyux-test that this second-argument form throws ("t.toLowerCase is not a
                // function") on this Jellyfin Web build, aborting the whole forEach before any
                // button is appended -- the exact cause of a real regression (v2.3.0.0) where the
                // entire custom tab bar silently disappeared. setAttribute after creation is inert
                // for real customized-built-in upgrade, but harmless here since the click routing
                // is delegation-based on the slider/tabs controller, not on this button being a
                // real emby-button instance (confirmed working before and after this revert).
                var button = document.createElement('button');
                button.type = 'button';
                button.setAttribute('is', 'emby-button');
                button.className = 'emby-tab-button emby-button';
                button.setAttribute('data-index', paneIndex);
                button.id = tab.buttonId;
                button.appendChild(title);

                // Belt-and-suspenders pane switch: confirmed live on jellyux-test that the very
                // first click on a freshly-injected tab (right after a page load/reload) can leave
                // the tab bar's own selection state unresolved for a beat -- the MutationObserver
                // below reacts as soon as Jellyfin's controller does settle it, but a fixed short
                // delay after our own button's click guarantees the pane switches immediately
                // regardless of that timing, without needing to fully reverse-engineer the
                // minified controller's internal warm-up behavior.
                button.addEventListener('click', function () {
                    setTimeout(function () { _activatePane(tab.paneId); }, 50);
                });

                tabsSlider.appendChild(button);
            });

            _watchActiveTabButton(tabsSlider);
            _openAddressedTab(tabsSlider);
        }
    };

    // A page loaded on #/home?tab=N (N >= 2: native tabs are 0 and 1) never renders the home tab, whose
    // patched loadSections alone provides the card builder (window.JellyfinAPI): the Watchlist showed a
    // count without cards. The router has read the address already, so the native Home button is clicked
    // (Legacy bar, or the hidden native bar of the Modern layout, unknown yet: isModern reads the header);
    // the address keeps no tab meanwhile, so createTabs opens nothing early. Once the card builder exists
    // the address is put back and the tab opened (button, or jux-tab-modern.js). Tab 5 -> 4 (FEAT-03.b).
    // A page that left the home address meanwhile (signed out: the login page) is left alone (R11), and
    // so is the address of a Jellyfin Enhanced tab (jeTab), which needs no card builder.
    var _DEFERRED_POLL_MS = 100;
    var _DEFERRED_MAX_TRIES = 100;

    function _deferAddressedTab() {
        var hash = window.juxTabInjector.retiredTabTarget(window.location.hash) || window.location.hash;
        var match = /^#\/home(?:\.html)?\?(?:[^#]*&)?tab=(\d+)(?:&|$)/.exec(hash);
        if (!match || Number(match[1]) < 2 || window.JellyfinAPI || /[?&]jeTab=/.test(hash)) {
            return;
        }
        var home = hash.replace(/([?&])tab=\d+(&|$)/, function (all, before, after) {
            return after ? before : '';
        }).replace(/\?$/, '');
        window.history.replaceState(window.history.state, '', home);
        _openDeferredTab(hash, home, 0, false);
    }

    // The tab bar the deferred tab is opened from: the native bar once it holds the JellyUX buttons
    // (Legacy), the hidden native bar as soon as it exists (Modern), else null.
    function _deferredBar(modern) {
        var slider = document.querySelector('.emby-tabs-slider');
        if (!slider) {
            return null;
        }
        return modern || slider.querySelector('[id^="jux-tabbtn-"]') ? slider : null;
    }

    function _modernLayout() {
        return !!(window.juxTabModern && window.juxTabModern.isModern());
    }

    function _openDeferredTab(hash, home, tries, homeShown) {
        if (window.location.hash !== home || _keptNativeHome()) {
            return;
        }
        var modern = _modernLayout();
        var bar = _deferredBar(modern);
        homeShown = _clickNativeHome(bar, homeShown);
        var ready = bar && window.JellyfinAPI;
        if (!ready && tries < _DEFERRED_MAX_TRIES) {
            setTimeout(function () { _openDeferredTab(hash, home, tries + 1, homeShown); }, _DEFERRED_POLL_MS);
            return;
        }
        window.history.replaceState(window.history.state, '', hash);
        if (modern) {
            window.juxTabModern.sync();
        } else {
            _openAddressedTab(bar);
        }
    }

    // No JellyUX button to open the deferred tab with (TV, JellyUX off for the user): the native home stays,
    // its address without the tab; true once done.
    function _keptNativeHome() {
        var slider = document.querySelector('.emby-tabs-slider');
        if (!slider || !_nativeTabsOnly()) {
            return false;
        }
        _clickFirstTab(slider);
        return true;
    }

    // Clicks the native Home button, the first of the bar (the JellyUX ones come after the native ones),
    // once the bar is there and the card builder still missing; true once done (done: already), so it
    // happens once.
    function _clickNativeHome(bar, done) {
        if (done) {
            return true;
        }
        if (!bar || window.JellyfinAPI) {
            return false;
        }
        _clickFirstTab(bar);
        return true;
    }

    // The Legacy home opens no JellyUX tab from its address (#/home?tab=4 after the tab 5 redirect, or a
    // bookmark): the tab it names is opened the way a user does, by its button (FEAT-03.b), when the view
    // mounts (createTabs) and when the address changes on the home page already shown (hashchange). A
    // tab already open is left as it is.
    function _openAddressedTab(tabsSlider) {
        var match = /^#\/home(?:\.html)?\?(?:[^#]*&)?tab=(\d+)(?:&|$)/.exec(window.location.hash);
        var button = match && tabsSlider && tabsSlider.querySelector('[id^="jux-tabbtn-"][data-index="' + match[1] + '"]');
        if (button && !button.classList.contains('emby-tab-button-active')) {
            button.click();
        }
    }

    // An address naming a JellyUX tab where the bar has no JellyUX button (TV, JellyUX off for the user): the
    // router showed the tab's pane, the native home is shown instead and the address drops the tab.
    function _leaveJuxTab(tabsSlider) {
        var match = tabsSlider && _nativeTabsOnly() && /^#\/home(?:\.html)?\?(?:[^#]*&)?tab=(\d+)(?:&|$)/.exec(window.location.hash);
        var index = match ? Number(match[1]) : -1;
        var named = window.juxTabInjector.tabs.some(function (tab) { return _paneIndex(tab.paneId) === index; });
        if (!named) {
            return;
        }
        var home = window.location.hash.replace(/([?&])tab=\d+(&|$)/, function (all, before, after) {
            return after ? before : '';
        }).replace(/\?$/, '');
        window.history.replaceState(window.history.state, '', home);
        _clickFirstTab(tabsSlider);
    }

    function _clickFirstTab(tabsSlider) {
        var homeButton = tabsSlider.querySelector('.emby-tab-button');
        if (homeButton) {
            homeButton.click();
        }
    }

    // Turned off for this user (TODO_V4.md 8.3), or the TV layout, whose home stays native (jux-homepage.js):
    // the home view keeps its native tabs only.
    function _nativeTabsOnly() {
        return (window.JuxCore && window.JuxCore.isOffForUser()) || document.documentElement.classList.contains('layout-tv');
    }

    // The home route with the Legacy tab bar. The Modern layout of Jellyfin 12 hides that bar:
    // jux-tab-modern.js puts the tabs in its header instead (D-13).
    function _legacyHome(hash) {
        if (window.juxTabModern && window.juxTabModern.isModern()) {
            return false;
        }
        return hash === '' || hash === '#/home' || hash === '#/home.html' || hash.indexOf('#/home?') === 0 || hash.indexOf('#/home.html?') === 0;
    }

    function _label(className, text) {
        var span = document.createElement('span');
        span.className = className;
        span.textContent = text;
        return span;
    }

    // Manual pane activation for our own tabs. Confirmed by live DOM inspection on jellyux-test:
    // clicking a freshly-injected tab can leave the corresponding ".tabContent.is-active" pane
    // unswitched even though the tab bar's own visual selection looks right (TODO_V3.md Phase 5
    // manual test report -- "obligé de rafraîchir plusieurs fois avant de voir les médias"). Every
    // click afterwards works fine, so this isn't a permanent break, just an unreliable first switch.
    // Rather than depend on fully reverse-engineering Jellyfin's minified tab controller to find
    // the exact cause, two independent, idempotent mechanisms guarantee the pane switches anyway:
    // a MutationObserver reacting to the button's own "emby-tab-button-active" class (below), and a
    // fixed-delay fallback on each button's own click handler (see createTabs above). Whichever
    // fires first wins; the other is a harmless no-op repeat.
    var _tabBarObserver = null;
    var _observedSlider = null;

    // The panes of the view holding paneId, never the whole document: Jellyfin keeps up to 3 views
    // in the DOM, each with its own .tabContent panes (E2-04).
    function _viewPanes(pane) {
        var view = pane.closest('.page') || pane.parentNode;
        return Array.prototype.slice.call(view.querySelectorAll('.tabContent'));
    }

    function _paneIndex(paneId) {
        var pane = window.JuxCore.homePane(paneId);
        return pane ? _viewPanes(pane).indexOf(pane) : -1;
    }

    function _activatePane(paneId) {
        var target = window.JuxCore.homePane(paneId);
        if (!target) {
            return;
        }

        _viewPanes(target).forEach(function (pane) {
            pane.classList.toggle('is-active', pane === target);
        });
    }

    function _watchActiveTabButton(tabsSlider) {
        if (_observedSlider === tabsSlider) {
            return;
        }

        if (_tabBarObserver) {
            _tabBarObserver.disconnect();
        }

        _observedSlider = tabsSlider;
        _tabBarObserver = new MutationObserver(function (mutations) {
            for (var i = 0; i < mutations.length; i++) {
                var button = mutations[i].target;
                if (button.id && button.id.indexOf('jux-tabbtn-') === 0 && button.classList.contains('emby-tab-button-active')) {
                    _activatePane(button.id.replace('jux-tabbtn-', 'jux-tab-'));
                }
            }
        });

        _tabBarObserver.observe(tabsSlider, { attributes: true, attributeFilter: ['class'], subtree: true });
    }

    _deferAddressedTab();
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { window.juxTabInjector.init(); });
    } else {
        window.juxTabInjector.init();
    }

    // Jellyfin dispatches viewshow (bubbling) on each view it shows, once the view's tab bar is set:
    // injecting there, without a delay, adds the JellyUX tabs in the same frame as the native ones, so
    // the centered bar never shifts under the pointer (TODO_V4.md 7.5, F-42: a fixed 800 ms delay
    // moved the Home button by 217 px). waitForUI still polls if the bar is not rendered yet.
    document.addEventListener('viewshow', function () { window.juxTabInjector.init(); });

    // The Modern home of Jellyfin 12 sends no viewshow when only its address changes: an old link to tab 5
    // followed in the app is caught here (FEAT-03.b).
    window.addEventListener('hashchange', function () {
        var target = window.juxTabInjector.retiredTabTarget(window.location.hash);
        if (target) {
            window.location.replace(target);
            return;
        }
        if (_legacyHome(window.location.hash)) {
            _openAddressedTab(document.querySelector('.emby-tabs-slider'));
        }
    });
}
