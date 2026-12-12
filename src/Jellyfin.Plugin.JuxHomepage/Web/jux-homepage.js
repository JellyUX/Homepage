'use strict';

// JellyUX home screen. The loadSections splice (jux-loadsections-inject.js) sets window.JellyfinAPI
// before it calls window.JUXHomepage.loadSections.

(function () {
    if (typeof window.JUXHomepage !== 'undefined') {
        return;
    }

    window.JUXHomepage = {
        originalLoadSections: null,

        // Called by the splice fragment to replace Jellyfin's home rendering.
        loadSections: function (elem, apiClient, user, userSettings, page) {
            var self = this;

            // The native home in the TV layout (D-02 a), set on <html> (FIAB-05), off the home page and
            // for a user who turned JellyUX off (F-36), with no Sections request. The desktop apps run
            // the same bundle in a WebView: no reason to bail out there.
            if (document.documentElement.classList.contains('layout-tv') || !_isHomePage() ||
                window.JuxCore.isOffForUser()) {
                return _fallback(self, elem, apiClient, user, userSettings);
            }

            _mark('jux:loadsections');
            return _renderHome(self, elem, apiClient, user, userSettings);
        },

        // Drops the home kept in memory, so the next loadSections reads the server (a saved setting).
        forget: function () {
            _memory = null;
        }
    };

    // -------------------------------------------------------------------------
    // Home kept in memory (COMPAT-11, DR-026)
    // -------------------------------------------------------------------------

    // The Modern home of Jellyfin 12 is a React route: leaving it unmounts the view, coming back mounts a
    // new one and calls loadSections again (the native home answers from its own query cache). The
    // Sections pages and the rows read in the last 5 min
    // for the same user and language are kept here and painted again with no request, each row once per
    // mount: a later refresh of a row (retry, playback event) reads the server. The playback rows and the
    // watchlist, which the page just left can change, are never painted from here (V17).
    var MEMORY_MS = 5 * 60 * 1000;
    var LIVE_ROWS = ['jux.native.continue-watching', 'jux.native.next-up', 'jux.native.watchlist'];
    var _memory = null;

    function _memoryOf(userId, lang) {
        var fresh = _memory && _memory.userId === userId && _memory.lang === lang && Date.now() - _memory.at < MEMORY_MS;
        if (!fresh) {
            _memory = { userId: userId, lang: lang, at: Date.now(), pages: {}, rows: {} };
        }
        return _memory;
    }

    // Whether memory is still the home kept now and younger than MEMORY_MS: a row is read when it comes near
    // the viewport, possibly long after the mount, and a saved setting drops the memory (forget).
    function _isFresh(memory) {
        return _memory === memory && Date.now() - memory.at < MEMORY_MS;
    }

    // Whether the layout kept in memory left a live row out (no title in progress yet, an empty watchlist):
    // the server brings the row back as soon as it has items (DR-032), so that layout is asked for again
    // on the way back instead of hiding the row for MEMORY_MS.
    function _lacksLiveRow(memory) {
        var types = {};
        Object.keys(memory.pages).forEach(function (page) {
            (memory.pages[page].Sections || []).forEach(function (descriptor) { types[descriptor.WidgetType] = true; });
        });
        return LIVE_ROWS.some(function (type) { return !types[type]; });
    }

    function _rowKey(descriptor) {
        return descriptor.SectionKey || descriptor.WidgetType + '|' + (descriptor.AdditionalData || '');
    }

    // -------------------------------------------------------------------------
    // Home read ahead of loadSections (PERF-09, DR-034)
    // -------------------------------------------------------------------------

    // This script runs about 250 ms before Jellyfin knows the signed-in user, and Jellyfin calls
    // loadSections 50 to 100 ms after that (measured on 10.11.11 and 12.3). The first Sections page is asked
    // for as soon as the user is known, with the first page of the rows the server already holds
    // (include=rows), so the layout and those rows are in memory when loadSections runs; the native rows of
    // the first screen are sent when that answer arrives. Jellyfin raises no event when the user becomes
    // known: the user is looked for every PRELOAD_STEP_MS, on the home route only, for PRELOAD_WAIT_MS at
    // most. Nothing read ahead is used after AHEAD_MS: a row then reads the server as it always did (V17).
    var FIRST_SCREEN_ROWS = 6;
    var PRELOAD_STEP_MS = 20;
    var PRELOAD_WAIT_MS = 10000;
    var AHEAD_MS = 10000;
    var HOME_LANG_KEY = 'jux-home-lang:';
    var _preload = null;

    // Read by the bench (bench/perf-bench-browser.mjs, timed chain); one mark of each name is kept.
    function _mark(name) {
        try {
            performance.clearMarks(name);
            performance.mark(name);
        } catch (e) {
            // A browser without User Timing places no mark.
        }
    }

    // The page language is set before the user's own display language is known, so the home page is asked
    // for ahead in the language its last loadSections of this user read it in.
    function _homeLang(userId) {
        try {
            return window.localStorage.getItem(HOME_LANG_KEY + userId);
        } catch (e) {
            return null;
        }
    }

    function _keepHomeLang(userId, lang) {
        try {
            window.localStorage.setItem(HOME_LANG_KEY + userId, lang);
        } catch (e) {
            // Storage blocked: the next visit asks in the page language.
        }
    }

    function _readSections(apiClient, userId, page, lang) {
        var params = { userId: userId, page: page, lang: lang };
        if (page !== 0) {
            return window.JuxCore.fetchWithTimeout(apiClient, apiClient.getUrl('JuxHomepage/Sections', params));
        }
        params.include = 'rows';
        _mark('jux:sections-sent');
        return window.JuxCore.fetchWithTimeout(apiClient, apiClient.getUrl('JuxHomepage/Sections', params)).then(function (response) {
            _mark('jux:sections-arrived');
            return response;
        });
    }

    // The home route, or no route yet: Jellyfin then opens the home page of a signed-in user.
    function _opensOnHome(win) {
        var hash = (win.location.hash || '').toLowerCase();
        return /^#?!?\/?$/.test(hash) || /^#!?\/home(\.html)?([/?&]|$)/.test(hash);
    }

    function _preloadHome(win) {
        var started = Date.now();
        (function wait() {
            if (!_opensOnHome(win) || win.document.documentElement.classList.contains('layout-tv')) {
                return;
            }
            var api = win.ApiClient;
            var userId = api && typeof api.getCurrentUserId === 'function' ? api.getCurrentUserId() : null;
            if (!userId) {
                if (Date.now() - started < PRELOAD_WAIT_MS) {
                    win.setTimeout(wait, PRELOAD_STEP_MS);
                }
                return;
            }
            if (win.JuxCore.isOffForUser()) {
                return;
            }
            var lang = _homeLang(userId) || win.document.documentElement.lang || 'en';
            var ahead = _preload = { userId: userId, lang: lang, at: Date.now(), rows: {} };
            ahead.request = _readSections(api, userId, 0, lang);
            ahead.request.then(function (response) {
                if (_preload !== ahead || !response || response.Enabled === false) {
                    return;
                }
                (response.Sections || []).slice(0, FIRST_SCREEN_ROWS).forEach(function (descriptor) {
                    if (NATIVE_ROUTES[descriptor.WidgetType]) {
                        var read = _makeFetchData(api, userId, descriptor)();
                        // Unhandled here only: the row that reads it handles its failure.
                        read.catch(function () {});
                        ahead.rows[_rowKey(descriptor)] = read;
                    }
                });
            }).catch(function () {
                // loadSections reads the page itself.
            });
        })();
    }

    // The answer asked for ahead, once, when it is this user's, in this language, and recent.
    function _takePreload(userId, lang) {
        var ahead = _preload;
        _preload = null;
        return ahead && ahead.userId === userId && ahead.lang === lang && Date.now() - ahead.at < AHEAD_MS ? ahead : null;
    }

    // -------------------------------------------------------------------------
    // Fallback
    // -------------------------------------------------------------------------

    function _fallback(self, elem, apiClient, user, userSettings) {
        if (typeof window.JUXHomepage.originalLoadSections === 'function') {
            return window.JUXHomepage.originalLoadSections.call(self, elem, apiClient, user, userSettings);
        }
    }

    // -------------------------------------------------------------------------
    // Home-page detection (ported from HSS reference implementation)
    // -------------------------------------------------------------------------

    function _isHomePage() {
        var href = (location.href || '').toLowerCase();
        var hash = (location.hash || '').toLowerCase();

        var isHomeRoute =
            /(^#?!?\/?)(home)(\.html)?([/?&]|$)/.test(hash) ||
            hash.indexOf('home.html') !== -1 ||
            href.indexOf('/web/index.html#!/home') !== -1;

        var isHomeDom =
            document.querySelector('.sections') !== null &&
            (
                document.querySelector('.homePage') !== null ||
                document.querySelector('.page.homePage') !== null ||
                document.getElementById('indexPage') !== null
            );

        return !!(isHomeRoute || isHomeDom);
    }

    // -------------------------------------------------------------------------
    // Skeleton (TODO_V4.md 5.3, F-41)
    // -------------------------------------------------------------------------

    // Grey placeholders shown before the first request, in place of the native spinner, until the
    // first page of sections arrives. Built from Jellyfin's own card classes, so each placeholder has
    // the size of a real backdrop card at every screen width (measured on 8096: 359 px at 1920 px).
    var SKELETON_SECTIONS = 3;
    var SKELETON_CARDS = 8;
    var SKELETON_SHAPES = { Portrait: 'overflowPortrait', Square: 'overflowSquare', Backdrop: 'overflowBackdrop' };

    // The opening of a grey card of each native shape (C12: a portrait row waits with portrait cards,
    // so its height does not change when its cards arrive); a backdrop card by default.
    var SKELETON_CARD_OPENINGS = {
        overflowPortrait: '<div class="card overflowPortraitCard jux-skeleton-card"><div class="cardBox cardBox-bottompadded">' +
            '<div class="cardScalable"><div class="cardPadder cardPadder-overflowPortrait"></div>',
        overflowSquare: '<div class="card overflowSquareCard jux-skeleton-card"><div class="cardBox cardBox-bottompadded">' +
            '<div class="cardScalable"><div class="cardPadder cardPadder-overflowSquare"></div>',
        overflowBackdrop: '<div class="card overflowBackdropCard jux-skeleton-card"><div class="cardBox cardBox-bottompadded">' +
            '<div class="cardScalable"><div class="cardPadder cardPadder-overflowBackdrop"></div>'
    };

    function _skeletonCardsHtml(shape) {
        return new Array(SKELETON_CARDS + 1).join(
            (SKELETON_CARD_OPENINGS[shape] || SKELETON_CARD_OPENINGS.overflowBackdrop) +
            '<div class="cardImageContainer jux-skeleton-block"></div>' +
            '</div>' +
            '<div class="cardText jux-skeleton-text"><div class="jux-skeleton-bar"></div></div>' +
            '</div>' +
            '</div>');
    }

    function _skeletonHtml() {
        var section =
            '<div class="verticalSection jux-skeleton-section">' +
            '<div class="sectionTitleContainer sectionTitleContainer-cards padded-left">' +
            '<div class="jux-skeleton-bar jux-skeleton-title"></div>' +
            '</div>' +
            '<div class="jux-skeleton-row padded-left">' + _skeletonCardsHtml() + '</div>' +
            '</div>';
        return '<div class="jux-skeleton" aria-busy="true">' + new Array(SKELETON_SECTIONS + 1).join(section) + '</div>';
    }

    function _clearSkeleton(elem) {
        var skeleton = elem.querySelector('.jux-skeleton');
        if (skeleton) {
            skeleton.remove();
        }
    }

    // -------------------------------------------------------------------------
    // Home rendering
    // -------------------------------------------------------------------------

    function _renderHome(self, elem, apiClient, user, userSettings) {
        var userId = apiClient.getCurrentUserId();

        // Jellyfin calls loadSections once per mount, on a new container or on one it has just
        // emptied (destroySections), so every call starts from a blank container.
        elem.innerHTML = _skeletonHtml();
        elem.classList.add('homeSectionsContainer', 'jux-homepage-active');
        delete elem.dataset.juxShown;
        var rowObserver = _rowObservers && _rowObservers.get(elem);
        if (rowObserver) {
            rowObserver.disconnect();
            _rowObservers.delete(elem);
        }

        // Only a failed first page hands the home back to Jellyfin: a later page fails alone, below
        // a working layout.
        return _loadPage(elem, apiClient, userId, userSettings, 0, function () {
            elem.classList.remove('jux-homepage-active', 'homeSectionsContainer');
            return _fallback(self, elem, apiClient, user, userSettings);
        }).then(function (result) {
            // The page loader is armed once page 0 rendered (it raced page 0 before, TODO_V3.md 7.3),
            // unless page 0 fell back to native, and only when a later page exists.
            if (elem.classList.contains('jux-homepage-active') && elem.dataset.juxHasMore === 'true') {
                _setupLazyLoader(elem, apiClient, userId, userSettings);
            }
            return result;
        });
    }

    // A page that has not answered within 15 s fails like any other (FIAB-08): page 0 then hands the
    // home screen back to Jellyfin instead of leaving the placeholders up for good.
    function _loadPage(elem, apiClient, userId, userSettings, page, onFirstPageFailure) {
        var lang = document.documentElement.lang || 'en';
        var memory = _memoryOf(userId, lang);
        if (page === 0 && memory.pages[0] && _lacksLiveRow(memory)) {
            memory.pages = {};
        }
        var kept = memory.pages[page];
        var ahead = page === 0 ? _takePreload(userId, lang) : null;
        var read = function () {
            return _readSections(apiClient, userId, page, lang);
        };
        var request = kept ? Promise.resolve(kept) : (ahead ? ahead.request.catch(read) : read());
        // The rows read for this mount: the native ones sent ahead, then the ones the answer carries.
        var first = { at: Date.now(), rows: !kept && ahead ? ahead.rows : {} };
        if (page === 0) {
            _keepHomeLang(userId, lang);
        }
        return request.then(function (response) {
            if (response && response.Enabled !== false) {
                // Kept without its rows: on the way back a live row always reads the server (V17).
                memory.pages[page] = response.Rows
                    ? { Sections: response.Sections, HasMore: response.HasMore, Enabled: response.Enabled }
                    : response;
                Object.keys(response.Rows || {}).forEach(function (key) {
                    first.rows[key] = response.Rows[key];
                });
            }
            _clearSkeleton(elem);
            // The plugin was disabled after this page loaded: the layout comes back empty with
            // Enabled = false, and the first page hands the home screen back to Jellyfin.
            if (response && response.Enabled === false) {
                window.JuxCore.setUserEnabled(userId, false);
                elem.dataset.juxHasMore = 'false';
                return typeof onFirstPageFailure === 'function' ? onFirstPageFailure() : undefined;
            }
            window.JuxCore.setUserEnabled(userId, true);
            elem.dataset.juxHasMore = String(_hasMorePages(response));
            var descriptors = (response && response.Sections) || [];
            if (descriptors.length === 0) {
                // A first page with no section (no library, every section turned off) would leave the
                // home screen blank: Jellyfin renders it instead (Annexe.b, DEC-P04-1).
                return typeof onFirstPageFailure === 'function' ? onFirstPageFailure() : undefined;
            }

            return _featuredScript(descriptors).then(function () {
                return _buildPage(elem, apiClient, userId, userSettings, descriptors, memory, first);
            });
        }).catch(function (err) {
            console.error('[JellyUX] Sections fetch failed (page ' + page + '):', err);
            _clearSkeleton(elem);
            if (typeof onFirstPageFailure === 'function') {
                return onFirstPageFailure();
            }
            // A later page reports its failure, so the lazy loader asks for it again (FIAB-08).
            throw err;
        });
    }

    function _buildPage(elem, apiClient, userId, userSettings, descriptors, memory, first) {
        // A descriptor that throws loses its own section only (FIAB-08), never the whole page.
        var tasks = descriptors.map(function (descriptor) {
            try {
                return _buildSection(elem, apiClient, userId, userSettings, descriptor, memory, first);
            } catch (err) {
                console.error('[JellyUX] Section build failed (' + (descriptor && descriptor.WidgetType) + '):', err);
                return null;
            }
        });

        return Promise.all(tasks).then(function () {
            var containers = elem.querySelectorAll('.jux-items-container:not([data-jux-loaded])');
            Array.prototype.forEach.call(containers, function (c) {
                c.setAttribute('data-jux-loaded', '1');
                if (typeof c.resume === 'function') {
                    _resumeWhenNear(elem, c);
                }
            });
        });
    }

    // PERF-10.a: jux-featured.js is injected only when the configuration features a section, so an
    // index.html cached before that lacks it: it is loaded here, once, from the folder and version of
    // the JellyUX scripts, before the page's sections are built (a load that fails leaves cards, and
    // the next page tries again).
    var _featuredLoad = null;

    function _featuredScript(descriptors) {
        var wanted = descriptors.some(function (descriptor) { return descriptor && descriptor.Featured; });
        if (window.JuxFeatured || !wanted) {
            return Promise.resolve();
        }
        _featuredLoad = _featuredLoad || new Promise(function (resolve) {
            var own = Array.prototype.filter.call(document.scripts, function (s) {
                return /JuxHomepage\/[^/?]+\?v=/.test(s.getAttribute('src') || '');
            })[0];
            if (!own) {
                resolve();
                return;
            }
            var script = document.createElement('script');
            script.src = own.getAttribute('src').replace(/[^/?]+(?=\?)/, 'jux-featured.js');
            script.onload = script.onerror = function () {
                _featuredLoad = null;
                resolve();
            };
            document.head.appendChild(script);
        });
        return _featuredLoad;
    }

    // -------------------------------------------------------------------------
    // Section DOM building
    // -------------------------------------------------------------------------

    // Continue Watching and Next Up refresh as soon as a video stops, as on the native home; every row refreshes
    // on a user data change, which follows a playback too. Jellyfin Enhanced reads a row that monitors playback
    // as one of these two, and offers "Remove from Next Up" on its cards.
    function _dataMonitor(widgetType) {
        return /^jux\.native\.(continue-watching|next-up)$/.test(widgetType) ? 'videoplayback,markplayed' : 'markplayed';
    }

    function _buildSection(elem, apiClient, userId, userSettings, descriptor, memory, first) {
        var api = window.JellyfinAPI;
        var sectionEl = document.createElement('div');
        sectionEl.className =
            'verticalSection jux-widget-section jux-widget-' +
            descriptor.WidgetType.replace(/\./g, '-');

        // Seasonal presets set a Theme; no style reads it yet (BKL-04).
        if (descriptor.Theme) {
            sectionEl.setAttribute('data-jux-theme', descriptor.Theme);
        }

        // Title block
        var titleContainer = document.createElement('div');
        titleContainer.className = 'sectionTitleContainer sectionTitleContainer-cards padded-left';

        var seeAll = descriptor.Route && api && !api.layoutManager.tv
            ? _seeAllTarget(apiClient, userId, descriptor)
            : null;
        var titleHtml = '<h2 class="sectionTitle sectionTitle-cards jux-section-title">' +
            window.JuxCore.escHtml(descriptor.DisplayName) + '</h2>';
        if (seeAll) {
            titleContainer.innerHTML =
                '<a is="emby-linkbutton" href="' + window.JuxCore.escHtml(seeAll.href || '#') + '" ' +
                'class="button-flat button-flat-mini sectionTitleTextButton">' + titleHtml +
                '<span class="material-icons chevron_right" aria-hidden="true"></span>' +
                '</a>';
            if (seeAll.resolve) {
                titleContainer.firstChild.addEventListener('click', function (e) {
                    e.preventDefault();
                    seeAll.resolve().then(function (href) {
                        if (href) {
                            window.location.hash = href;
                        }
                    }).catch(function (err) {
                        console.error('[JellyUX] See all of ' + descriptor.WidgetType + ' failed:', err);
                    });
                });
            }
        } else {
            titleContainer.innerHTML = titleHtml;
        }

        sectionEl.appendChild(titleContainer);

        // Scroller + items container
        var scroller = document.createElement('div');
        scroller.setAttribute('is', 'emby-scroller');
        scroller.className = 'padded-top-focusscale padded-bottom-focusscale';
        scroller.setAttribute('data-centerfocus', 'true');

        var itemsContainer = document.createElement('div');
        itemsContainer.setAttribute('is', 'emby-itemscontainer');
        itemsContainer.className =
            'itemsContainer scrollSlider focuscontainer-x jux-items-container';
        itemsContainer.setAttribute('data-monitor', _dataMonitor(descriptor.WidgetType));

        // Attach native fetch + render hooks
        var shapeFn = _getShapeFn(descriptor.ViewMode);
        var useEpisodeImages = userSettings && typeof userSettings.useEpisodeImagesInNextUpAndResume === 'function'
            ? userSettings.useEpisodeImagesInNextUpAndResume()
            : false;

        var cardsHtml = _makeGetItemsHtml(descriptor, shapeFn, useEpisodeImages);
        itemsContainer._juxShape = SKELETON_SHAPES[descriptor.ViewMode];
        itemsContainer.fetchData = _tellShown(elem, _guardFetchData(_keptFetchData(_makeFetchData(apiClient, userId, descriptor), descriptor, memory, first), descriptor));
        itemsContainer.getItemsHtml = _guardGetItemsHtml(cardsHtml);
        itemsContainer.parentContainer = sectionEl;
        itemsContainer.addEventListener('click', _onSectionRetry);

        if (descriptor.Featured && window.JuxFeatured) {
            // A featured section (KTW-01) keeps the same container without the scroller: the banner,
            // or under 3 slides with a backdrop a row of cards in a scroller of its own, so a row wider
            // than the screen scrolls like the others (FIAB-01); the TV layout never gets here (FIAB-05).
            itemsContainer.className = 'itemsContainer jux-items-container jux-featured-host padded-left padded-right';
            sectionEl.classList.add('jux-featured-section');
            itemsContainer.getItemsHtml = _guardGetItemsHtml(function (items) {
                return window.JuxFeatured.html(items, descriptor) ||
                    '<div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true">' +
                    '<div class="itemsContainer scrollSlider focuscontainer-x jux-featured-cards">' + cardsHtml(items) + '</div></div>';
            });
            itemsContainer.afterRefresh = function () {
                // The cards' scroller brings the native gutter: the container drops its own around it.
                itemsContainer.classList.toggle('jux-featured-scrolling', !!itemsContainer.querySelector('.jux-featured-cards'));
                window.JuxFeatured.attach(itemsContainer, apiClient);
            };
            sectionEl.appendChild(itemsContainer);
        } else {
            scroller.appendChild(itemsContainer);
            sectionEl.appendChild(scroller);
        }
        elem.appendChild(sectionEl);

        return Promise.resolve();
    }

    function _getShapeFn(viewMode) {
        var api = window.JellyfinAPI;
        if (!api) {
            return function (overflow) {
                return overflow ? 'overflowBackdropCard' : 'backdropCard';
            };
        }
        if (viewMode === 'Portrait') { return api.getPortraitShape; }
        if (viewMode === 'Square') { return api.getSquareShape; }
        return api.getBackdropShape;
    }

    // These native sections read the native home's routes, so the filters other plugins hook there
    // apply too (F-15), and Items/Latest honours the user's home preferences (F-36). Shows are
    // episodes grouped by series (Latest on Series took 150 s, 8096); LimitFactor and MaxPerSeries
    // (F-65) are the values the server probe uses (PERF-03.c).
    var NATIVE_ROUTES = {
        'jux.native.continue-watching': { path: 'UserItems/Resume', params: { mediaTypes: 'Video' } },
        'jux.native.next-up': { path: 'Shows/NextUp', params: {} },
        'jux.native.recently-added-movies': { path: 'Items/Latest', params: { includeItemTypes: 'Movie' } },
        'jux.native.recently-added-shows': { path: 'Items/Latest', params: { includeItemTypes: 'Episode' } },
        'jux.native.recently-added-episodes': { path: 'Items/Latest', params: { includeItemTypes: 'Episode', groupItems: false } }
    };

    // Keeps at most perSeries items of each series, in order; every item when perSeries is unset.
    function _capPerSeries(items, perSeries) {
        if (!perSeries) {
            return items;
        }
        var seen = {};
        return items.filter(function (item) {
            if (!item.SeriesId) {
                return true;
            }
            seen[item.SeriesId] = (seen[item.SeriesId] || 0) + 1;
            return seen[item.SeriesId] <= perSeries;
        });
    }

    function _makeFetchData(apiClient, userId, descriptor) {
        var nativeRoute = NATIVE_ROUTES[descriptor.WidgetType];
        if (nativeRoute) {
            return function () {
                var maxItems = descriptor.MaxItems || 20;
                var params = {
                    userId: userId,
                    startIndex: 0,
                    limit: maxItems * (descriptor.LimitFactor || 1),
                    fields: 'PrimaryImageAspectRatio,DateCreated',
                    imageTypeLimit: 1,
                    enableImageTypes: 'Primary,Thumb,Backdrop',
                    enableTotalRecordCount: false
                };
                Object.keys(nativeRoute.params).forEach(function (key) {
                    params[key] = nativeRoute.params[key];
                });
                // Items/Latest answers a bare array; the container reads { Items }.
                return window.JuxCore.fetchWithTimeout(apiClient, apiClient.getUrl(nativeRoute.path, params)).then(function (result) {
                    return Array.isArray(result)
                        ? { Items: _capPerSeries(result, descriptor.MaxPerSeries).slice(0, maxItems) }
                        : result;
                });
            };
        }

        return function () {
            return window.JuxCore.fetchWithTimeout(apiClient,
                apiClient.getUrl('JuxHomepage/Section/' + descriptor.WidgetType, {
                    userId: userId,
                    additionalData: descriptor.AdditionalData || undefined,
                    sectionKey: descriptor.SectionKey || undefined,
                    startIndex: 0,
                    limit: descriptor.MaxItems || 20
                })
            );
        };
    }

    // The first read of a row in this mount paints the row kept in memory, if any; every read keeps
    // what the server answered. Live rows (LIVE_ROWS) never read the memory. Otherwise the first read
    // takes the row read for this mount (first: carried by the Sections answer or sent ahead of
    // loadSections), within AHEAD_MS of that answer; one that failed is read again.
    function _keptFetchData(fetchData, descriptor, memory, first) {
        if (!memory) {
            return fetchData;
        }
        var key = _rowKey(descriptor);
        var live = LIVE_ROWS.indexOf(descriptor.WidgetType) >= 0;
        var kept = live ? null : memory.rows[key];
        var ahead = first ? first.rows[key] : null;
        return function () {
            var result = kept;
            var read = ahead && Date.now() - first.at < AHEAD_MS ? Promise.resolve(ahead).catch(function () { return fetchData(); }) : null;
            kept = null;
            ahead = null;
            if (result && _isFresh(memory)) {
                return Promise.resolve(result);
            }
            return (read || fetchData()).then(function (result) {
                if (!live) {
                    memory.rows[key] = result;
                }
                return result;
            });
        };
    }

    // T2: the first row of a mount that has its answer tells the core the home page is on screen, and so
    // does a row Jellyfin reads again (data-monitor: the user data changed); the tab data is read ahead
    // from there (JuxCore.homeShown). A row that failed says nothing.
    function _tellShown(elem, fetchData) {
        var read = false;
        return function () {
            var again = read;
            read = true;
            return fetchData.call(this).then(function (result) {
                var failed = !!result && !!result.Items && result.Items[0] === SECTION_ERROR;
                if (!failed && (again || !elem.dataset.juxShown)) {
                    elem.dataset.juxShown = '1';
                    _mark('jux:home-shown');
                    try {
                        window.JuxCore.homeShown();
                    } catch (err) {
                        console.error('[JellyUX] Tab read ahead failed to start:', err);
                    }
                }
                return result;
            });
        };
    }

    // A failed section request (F-40) resolves to one marker row: the native container would hide an
    // empty section and never catches a rejected fetchData. The row renders the error and a retry.
    var SECTION_ERROR = { juxSectionError: true };

    // destroySections nulls the hooks of the containers it removes when the user leaves home; an
    // answer arriving later is dropped, never settled (A-02; test: jux-homepage.test.js "destroyed").
    function _guardFetchData(fetchData, descriptor) {
        return function () {
            var container = this;
            var destroyed = function () {
                return !!container && typeof container.getItemsHtml !== 'function';
            };
            return fetchData().then(function (result) {
                return destroyed() ? new Promise(function () {}) : result;
            }, function (err) {
                if (destroyed()) {
                    return new Promise(function () {});
                }
                console.error('[JellyUX] Section fetch failed (' + descriptor.WidgetType + '):', err);
                return { Items: [SECTION_ERROR] };
            });
        };
    }

    function _guardGetItemsHtml(getItemsHtml) {
        return function (items) {
            if (items.length === 1 && items[0] === SECTION_ERROR) {
                return window.JuxCore.errorHtml({ compact: true });
            }
            return getItemsHtml(items);
        };
    }

    function _onSectionRetry(event) {
        var button = event.target.closest('.jux-error-retry');
        if (!button) {
            return;
        }
        button.disabled = true;
        _resumeContainer(this);
    }

    function _resumeContainer(container) {
        // A container already removed from the page (the user left the home page) is not refreshed.
        if (!container.isConnected) {
            return;
        }
        Promise.resolve(container.resume({ refresh: true })).catch(function (err) {
            console.error('[JellyUX] Section render failed:', err);
        });
    }

    // A row is fetched once it comes within one screen below the viewport (PERF-09.a), not with
    // every other row of the page. Until then grey cards of its shape hold it at a row's height, so the
    // rows further down stay out of reach; the native render replaces them (test: jux-homepage.test.js
    // "sections loaded near the viewport"). C12: a row of the first screen is read at once, one of the
    // next screen when the page is idle (at most IDLE_TIMEOUT_MS later), or as soon as it comes on
    // screen, so the first screen does not wait for the rows below it. The TV layout never gets here:
    // it keeps the native home.
    var _rowObservers = typeof WeakMap === 'function' ? new WeakMap() : null;
    var IDLE_TIMEOUT_MS = 2000;
    var IDLE_FALLBACK_MS = 200;

    function _whenIdle(callback) {
        if (typeof window.requestIdleCallback === 'function') {
            window.requestIdleCallback(callback, { timeout: IDLE_TIMEOUT_MS });
        } else {
            setTimeout(callback, IDLE_FALLBACK_MS);
        }
    }

    function _resumeOnce(watch, container) {
        watch.screen.unobserve(container);
        if (container._juxResumed) {
            return;
        }
        container._juxResumed = true;
        _resumeContainer(container);
    }

    // The two observers of one home view: near (one screen below the viewport) and screen.
    function _rowWatch(elem) {
        var watch = _rowObservers.get(elem);
        if (watch) {
            return watch;
        }
        var near = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (!entry.isIntersecting) {
                    return;
                }
                near.unobserve(entry.target);
                if (entry.boundingClientRect.top < window.innerHeight) {
                    _resumeOnce(watch, entry.target);
                    return;
                }
                watch.screen.observe(entry.target);
                _whenIdle(function () { _resumeOnce(watch, entry.target); });
            });
        }, { rootMargin: '0px 0px 100% 0px' });
        var screen = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (entry.isIntersecting) {
                    _resumeOnce(watch, entry.target);
                }
            });
        });
        watch = {
            near: near,
            screen: screen,
            disconnect: function () {
                near.disconnect();
                screen.disconnect();
            }
        };
        _rowObservers.set(elem, watch);
        return watch;
    }

    function _resumeWhenNear(elem, container) {
        if (typeof IntersectionObserver === 'undefined' || !_rowObservers) {
            _resumeContainer(container);
            return;
        }
        container.innerHTML = container.classList.contains('jux-featured-host')
            ? '<div class="jux-featured-skeleton jux-skeleton-block"></div>'
            : _skeletonCardsHtml(container._juxShape);
        _rowWatch(elem).near.observe(container);
    }

    function _makeGetItemsHtml(descriptor, shapeFn, useEpisodeImages) {
        return function (items) {
            var api = window.JellyfinAPI;
            if (!api || !api.cardBuilder) { return ''; }
            return _cardQuality(api.cardBuilder.getCardsHtml({
                items: items,
                shape: shapeFn(true),
                preferThumb: descriptor.ViewMode === 'Portrait' ? null : 'auto',
                inheritThumb: !useEpisodeImages,
                overlayText: false,
                showTitle: true,
                showParentTitle: true,
                lazy: true,
                overlayPlayButton: true,
                context: 'home',
                centerText: true,
                allowBottomPadding: false,
                cardLayout: false,
                showYear: true,
                lines: 2
            }));
        };
    }

    // H-07: the native cards ask their images at quality 96; a JellyUX row asks 80 (20 home cards: -56 % of
    // the bytes, median SSIM 0.958 against 96, no difference visible at the displayed size).
    function _cardQuality(html) {
        return html.replace(/([?&;]quality=)96(?!\d)/g, '$180');
    }

    // -------------------------------------------------------------------------
    // Lazy loading via IntersectionObserver
    // -------------------------------------------------------------------------

    // The loader of each home container: Jellyfin reuses a container it emptied for the next render,
    // and the loader of the previous render is disconnected then (Annexe.a; test: jux-homepage.test.js
    // "disconnects the previous loader").
    var _lazyLoaders = typeof WeakMap === 'function' ? new WeakMap() : null;

    function _setupLazyLoader(elem, apiClient, userId, userSettings) {
        if (typeof IntersectionObserver === 'undefined') {
            return;
        }

        var previous = _lazyLoaders && _lazyLoaders.get(elem);
        if (previous) {
            previous.observer.disconnect();
            previous.sentinel.remove();
        }

        var currentPage = 0;
        var loading = false;
        var finished = false;

        var sentinel = document.createElement('div');
        sentinel.className = 'jux-lazy-sentinel';
        sentinel.style.height = '1px';
        elem.appendChild(sentinel);

        var observer = new IntersectionObserver(function (entries) {
            if (finished || loading || !entries[0].isIntersecting) { return; }
            loading = true;
            var nextPage = currentPage + 1;

            // The page counter moves on success only: a failed page is asked for again on the next
            // intersection instead of being skipped (FIAB-08).
            _loadPage(elem, apiClient, userId, userSettings, nextPage).then(function () {
                currentPage = nextPage;
                loading = false;

                // The server says whether a later page exists: stop as soon as it does not, so the
                // end of the layout never costs an extra, empty request.
                if (elem.dataset.juxHasMore !== 'true') {
                    finished = true;
                    observer.disconnect();
                    sentinel.remove();
                    return;
                }
                elem.appendChild(sentinel);
            }).catch(function () {
                loading = false;
            });
        }, { rootMargin: '200px' });

        observer.observe(sentinel);
        if (_lazyLoaders) {
            _lazyLoaders.set(elem, { observer: observer, sentinel: sentinel });
        }
    }

    // Pure lazy-load pagination decision: whether a /Sections response announces a later page.
    function _hasMorePages(response) {
        return !!(response && response.HasMore);
    }

    // -------------------------------------------------------------------------
    // Routing helpers
    // -------------------------------------------------------------------------

    // The "see all" of a section (F-56) from its Route (WidgetRoutes.cs), checked live on 10.11: the
    // native pages take ids, not names. A plain link is { href }; one that needs an id, the library
    // or a JellyUX tab is { resolve }, run on click, so the home screen sends no request for it.
    function _seeAllTarget(apiClient, userId, descriptor) {
        var value = descriptor.AdditionalData;
        var server = '&serverId=' + encodeURIComponent(apiClient.serverId());

        function byName(path, page, param) {
            return {
                resolve: function () {
                    return apiClient.getJSON(apiClient.getUrl(path + '/' + encodeURIComponent(value), { userId: userId }))
                        .then(function (item) {
                            return item && item.Id ? '#/' + page + '?' + param + '=' + encodeURIComponent(item.Id) + server : null;
                        });
                }
            };
        }

        // The native latest movies and shows links open the library on its Suggestions tab.
        function library(collectionType, page) {
            return {
                resolve: function () {
                    return apiClient.getJSON(apiClient.getUrl('UserViews', { userId: userId })).then(function (views) {
                        var view = ((views && views.Items) || []).filter(function (v) {
                            return v.CollectionType === collectionType;
                        })[0];
                        return view
                            ? '#/' + page + '?topParentId=' + encodeURIComponent(view.Id) + '&collectionType=' + collectionType + '&tab=1'
                            : null;
                    });
                }
            };
        }

        switch (descriptor.Route) {
            case 'nextup':
                return { href: '#/list?type=nextup' + server };
            case 'movies':
                return library('movies', 'movies');
            case 'tvshows':
                return library('tvshows', 'tv');
            case 'watchlist':
                return {
                    // The Legacy tab button, else the address of the Modern header entry (Jellyfin 12, D-13).
                    resolve: function () {
                        var tab = document.getElementById('jux-tabbtn-watchlist');
                        if (tab) {
                            tab.click();
                            return Promise.resolve(null);
                        }
                        var modern = window.juxTabModern && window.juxTabModern.isModern();
                        return Promise.resolve(modern ? '#/home?tab=2' : null);
                    }
                };
            default:
                break;
        }

        if (!value) {
            return null;
        }

        switch (descriptor.Route) {
            case 'tag':
                return { href: '#/list?tag=' + encodeURIComponent(value) + server };
            case 'item':
                return { href: '#/details?id=' + encodeURIComponent(value) + server };
            case 'genre':
                return byName('Genres', 'list', 'genreId');
            case 'studio':
                return byName('Studios', 'list', 'studioId');
            case 'person':
                return byName('Persons', 'details', 'id');
            default:
                return null;
        }
    }

    // Exported for the Vitest suite only: `module` is undefined in a browser (TODO_V2.md 15.3).
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = {
            _seeAllTarget: _seeAllTarget,
            _fallback: _fallback,
            _isHomePage: _isHomePage,
            _hasMorePages: _hasMorePages,
            _setupLazyLoader: _setupLazyLoader,
            _buildSection: _buildSection,
            _renderHome: _renderHome,
            _skeletonHtml: _skeletonHtml,
            _makeFetchData: _makeFetchData,
            _keptFetchData: _keptFetchData,
            _loadPage: _loadPage,
            _preloadHome: _preloadHome,
            _takePreload: _takePreload,
            _guardFetchData: _guardFetchData,
            _guardGetItemsHtml: _guardGetItemsHtml
        };
    } else {
        _preloadHome(window);
    }
})();

// The stale chunk guard shares nothing with the home rendering above: a function of its own.
(function () {
    if (window.JUXHomepage.chunkGuard) {
        return;
    }
    window.JUXHomepage.chunkGuard = true;

    // -------------------------------------------------------------------------
    // Stale chunk guard (TODO_V4.md 4.2, F-13)
    // -------------------------------------------------------------------------

    // A chunk cached before JellyUX was installed can outlive Ctrl+Shift+R; only fetch(url, { cache:
    // 'reload' }) replaces it (E8-04). Once per session the guard refetches and reloads; a home page
    // still native after that comes from a CDN or proxy, and a message says so. It reloads only for a
    // chunk the server patches (FIAB-04; tests: jux-homepage.test.js "asks the server before
    // reloading", "neither reloads nor blames a cache") and polls only while the home page is shown
    // (Annexe.a; test: "does not poll while another page is shown").
    var CHUNK_RELOAD_KEY = 'jux-chunk-reload';
    var CHUNK_GUARD_INTERVAL_MS = 1000;
    var CHUNK_GUARD_MAX_TICKS = 300;

    // 'ok' once the patched chunks are seen at work, 'stale' when the home page was rendered by a
    // native chunk, null while the home page is not there or not rendered yet.
    function _chunkState(win, doc) {
        var view = doc.getElementById('indexPage');
        if (!view) {
            return null;
        }

        if (_tabsMissing(win, doc)) {
            return 'stale';
        }

        if (win.JuxLoadSectionsPatched === true) {
            return 'ok';
        }

        var sections = view.querySelector('.tabContent .sections');
        return sections && sections.children.length > 0 ? 'stale' : null;
    }

    function _resourceEntries(win) {
        return win.performance && win.performance.getEntriesByType
            ? win.performance.getEntriesByType('resource')
            : [];
    }

    var HOME_HTML_CHUNK = /\/home-html\.[^/?]+\.chunk\.js(\?|$)/;
    var _homeHtmlSeen = new WeakMap();

    function _isHomeHtml(entry) {
        return HOME_HTML_CHUNK.test(entry.name);
    }

    // An observer still receives the entries the resource timing buffer (250 by default) no longer keeps.
    function _watchHomeHtml(win) {
        try {
            new win.PerformanceObserver(function (list) {
                if (list.getEntries().some(_isHomeHtml)) { _homeHtmlSeen.set(win, true); }
            }).observe({ type: 'resource', buffered: true });
        } catch (e) {
            // No observer: the buffered entries alone are read.
        }
    }

    // Only a page that loaded the home-html template owes the panes the server splices (the Modern home of
    // Jellyfin 12 never does, D-13); a pane jux-tab-modern.js made (data-jux-client) proves no patch.
    function _tabsMissing(win, doc) {
        if (!win.juxTabInjector || doc.querySelector('#jux-tab-watchlist:not([data-jux-client])')) {
            return false;
        }
        return _homeHtmlSeen.get(win) === true || _resourceEntries(win).some(_isHomeHtml);
    }

    function _readSession(win, key) {
        try {
            return win.sessionStorage.getItem(key);
        } catch (e) {
            return undefined;
        }
    }

    function _cachedChunkUrls(win) {
        return _resourceEntries(win)
            .filter(function (entry) { return /\.chunk\.js(\?|$)/.test(entry.name) && entry.transferSize === 0; })
            .map(function (entry) { return entry.name; });
    }

    function _showChunkNotice(doc, key, persistent) {
        var lang = doc.documentElement.lang;

        var notice = doc.getElementById('jux-chunk-notice');
        if (!notice) {
            notice = doc.createElement('div');
            notice.id = 'jux-chunk-notice';
            notice.className = 'jux-chunk-notice';
            notice.setAttribute('role', 'status');
            doc.body.appendChild(notice);
            // About the home page: hidden on other views (it covered the admin Save button), back on home (A-12).
            doc.addEventListener('viewshow', function (event) {
                var shown = doc.getElementById('jux-chunk-notice');
                if (shown) {
                    shown.hidden = !(event.target && event.target.id === 'indexPage');
                }
            });
        }

        notice.textContent = window.JuxCore.t('client.chunk.' + key, null, lang);
        if (persistent) {
            var close = doc.createElement('button');
            close.type = 'button';
            close.className = 'jux-chunk-notice-close';
            close.setAttribute('aria-label', window.JuxCore.t('client.chunk.close', null, lang));
            close.textContent = '×';
            close.addEventListener('click', function () { notice.remove(); });
            notice.appendChild(close);
        }
    }

    // Returns what was done: 'reload' (cached chunks refetched, page reloaded) or 'notice' (already
    // reloaded once this session, or no session storage to guard a reload loop with).
    function _repairStaleChunks(win, doc) {
        var flag = _readSession(win, CHUNK_RELOAD_KEY);
        if (flag !== null) {
            _showChunkNotice(doc, 'stale', true);
            return Promise.resolve('notice');
        }

        // Without the flag nothing would stop a reload loop: the message is shown instead (Annexe.a).
        try {
            win.sessionStorage.setItem(CHUNK_RELOAD_KEY, '1');
        } catch (e) {
            _showChunkNotice(doc, 'stale', true);
            return Promise.resolve('notice');
        }
        _showChunkNotice(doc, 'reloading', false);
        var refetches = _cachedChunkUrls(win).map(function (url) {
            return win.fetch(url, { cache: 'reload' }).catch(function () { return null; });
        });
        return Promise.all(refetches).then(function () {
            win.location.reload();
            return 'reload';
        });
    }

    // The server's patch state, or null when it does not answer (no reload then, FIAB-04.b).
    function _serverPatchStatus(win) {
        var api = win.ApiClient;
        if (!api) {
            return Promise.resolve(null);
        }
        return window.JuxCore.fetchWithTimeout(api, api.getUrl('JuxHomepage/PatchStatus')).catch(function (err) {
            console.error('[JellyUX] Patch state unavailable, the page is not reloaded:', err);
            return null;
        });
    }

    // Returns what was done: 'drift' (the server did not patch what is missing, message shown),
    // 'unknown' (no answer, nothing done) or the outcome of _repairStaleChunks.
    function _handleStaleChunks(win, doc) {
        var tabsMissing = _tabsMissing(win, doc);
        return _serverPatchStatus(win).then(function (status) {
            // Unknown: the server could not read the chunk, which says nothing of a Jellyfin Web change.
            var unchecked = tabsMissing ? status && status.TabsAnchor == null : status && status.LoadSections === 'Unknown';
            if (!status || unchecked) {
                if (unchecked) { console.error('[JellyUX] The server could not check the home chunk, the page is not reloaded.'); }
                return 'unknown';
            }
            var patched = tabsMissing ? status.TabsAnchor === true : status.LoadSections === 'Patched';
            if (!patched) {
                _showChunkNotice(doc, 'drift', true);
                return 'drift';
            }
            return _repairStaleChunks(win, doc);
        });
    }

    function _armChunkGuard(win, doc) {
        var ticks = 0;
        var timer = null;
        var done = false;

        function pause() {
            if (timer !== null) {
                win.clearInterval(timer);
                timer = null;
            }
        }

        function tick() {
            var state = _chunkState(win, doc);
            if (state === 'ok') {
                try { win.sessionStorage.removeItem(CHUNK_RELOAD_KEY); } catch (e) { /* no storage, nothing to clear */ }
            } else if (state === 'stale') {
                _handleStaleChunks(win, doc);
            }

            if (state !== null) {
                done = true;
                pause();
                return;
            }
            var home = doc.getElementById('indexPage');
            if (!home || home.classList.contains('hide')) {
                pause();
                return;
            }
            ticks++;
            if (ticks >= CHUNK_GUARD_MAX_TICKS) {
                done = true;
                pause();
            }
        }

        function start() {
            if (!done && timer === null) {
                timer = win.setInterval(tick, CHUNK_GUARD_INTERVAL_MS);
            }
        }

        _watchHomeHtml(win);
        doc.addEventListener('viewshow', start);
        start();
    }

    // Exported for the Vitest suite only, next to the exports above.
    if (typeof module !== 'undefined' && module.exports) {
        module.exports._chunkState = _chunkState;
        module.exports._repairStaleChunks = _repairStaleChunks;
        module.exports._armChunkGuard = _armChunkGuard;
    } else {
        _armChunkGuard(window, document);
    }
})();
