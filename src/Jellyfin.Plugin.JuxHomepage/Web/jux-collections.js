'use strict';

// JellyUX collections: sort controls on the Collection (BoxSet) page. TODO_V3.md Phase 7.2. The
// collections an item belongs to are listed by the section Jellyfin 12 has of its own on the detail
// page (COMPAT-07).
//
// Page-hook idiom: same as jux-series-flatten.js -- JuxCore.watchDetailPages (item id read from
// location.hash, the shared body MutationObserver, a hashchange re-arm). Confirmed with the user to keep this over
// KefinTweaks' window.Emby.Page.onViewShow monkey-patch.
(function () {
    if (typeof window.juxCollections !== 'undefined') {
        return;
    }

    var _syncObserver;

    window.juxCollections = {
        init: function () {
            _syncObserver = window.JuxCore.watchDetailPages(_run);
        }
    };

    function _run() {
        _tryCollectionSort();
    }

    function _isBoxSet(item) {
        return !!item && item.Type === 'BoxSet';
    }

    function _sortFields() {
        var t = window.JuxCore.labels('collections');
        return [
            { value: 'SortName', label: t.sortTitle },
            { value: 'PremiereDate', label: t.releaseDate },
            { value: 'DateCreated', label: t.dateAdded },
            { value: 'CommunityRating', label: t.communityRating },
            { value: 'CriticRating', label: t.criticRating }
        ];
    }

    function _storageKeys(collectionId) {
        return {
            sort: 'jux-collection-sort-' + collectionId,
            order: 'jux-collection-order-' + collectionId
        };
    }

    // The saved sort of a collection; blocked storage (Annexe.a) means the default sort, and a change
    // that cannot be saved still applies to the page shown.
    function _readSort(keys) {
        try {
            return {
                sortBy: localStorage.getItem(keys.sort) || 'SortName',
                sortOrder: localStorage.getItem(keys.order) || 'Ascending'
            };
        } catch (e) {
            return { sortBy: 'SortName', sortOrder: 'Ascending' };
        }
    }

    function _saveSort(keys, state) {
        try {
            localStorage.setItem(keys.sort, state.sortBy);
            localStorage.setItem(keys.order, state.sortOrder);
        } catch (e) {
            // Storage blocked: the sort lasts for this page only.
        }
    }

    // -------------------------------------------------------------------------
    // Collection (BoxSet) page sort
    // -------------------------------------------------------------------------

    function _tryCollectionSort() {
        var itemId = window.JuxCore.currentDetailItemId();
        if (!itemId) {
            return;
        }

        var activePage = document.querySelector('.libraryPage:not(.hide)');
        if (!activePage) {
            return;
        }

        if (activePage.querySelector('.jux-collection-sort-btn') ||
            activePage.dataset.juxCollectionSortChecked === itemId) {
            return;
        }

        if (!window.ApiClient) {
            return;
        }

        var userId = window.ApiClient.getCurrentUserId();
        if (!userId) {
            return;
        }

        // In-flight guard (JuxCore.runInFlight): the button-existence check above can't see a button a
        // still-pending earlier call has not created yet.
        window.JuxCore.runInFlight(activePage, 'juxCollectionSortPending', itemId, function () {
            return _renderCollectionSort(activePage, userId, itemId);
        });
    }

    function _renderCollectionSort(activePage, userId, itemId) {
        return window.JuxCore.getItem(userId, itemId).then(function (item) {
            if (!_isBoxSet(item)) {
                // Final: an item's Type never changes, and only a collection gets a sort button.
                activePage.dataset.juxCollectionSortChecked = itemId;
                return;
            }

            // Confirmed live on jellyux-test: the collection's item grid is a plain .itemsContainer
            // carrying the collectionItemsContainer class, inside a .verticalSection whose own
            // .sectionTitle is the natural place for a sort button (no separate ".collectionItems"
            // wrapper on this Jellyfin Web build).
            var itemsContainer = activePage.querySelector('.itemsContainer.collectionItemsContainer');
            if (!itemsContainer) {
                return;
            }

            var section = itemsContainer.closest('.verticalSection');
            var titleContainer = section ? section.querySelector('.sectionTitleContainer, .sectionTitle') : null;
            if (!titleContainer) {
                return;
            }

            var keys = _storageKeys(itemId);
            var state = _readSort(keys);

            var button = document.createElement('button');
            button.type = 'button';
            button.className = 'jux-sort-button jux-collection-sort-btn';
            button.innerHTML =
                '<span class="material-icons sort" aria-hidden="true"></span>' +
                '<span class="jux-sort-button-label">' + window.JuxCore.escHtml(window.JuxUI.labelFor(_sortFields(), state.sortBy)) + '</span>' +
                '<span class="material-icons arrow_drop_down" aria-hidden="true"></span>';

            button.addEventListener('click', function () {
                if (!window.JuxUI) {
                    return;
                }

                window.JuxUI.openSortDialog({
                    title: window.JuxCore.labels('collections').sortDialogTitle,
                    sortOptions: _sortFields(),
                    currentSortBy: state.sortBy,
                    currentSortOrder: state.sortOrder,
                    onChange: function (sortBy, sortOrder) {
                        state.sortBy = sortBy;
                        state.sortOrder = sortOrder;
                        _saveSort(keys, state);
                        button.querySelector('.jux-sort-button-label').textContent = window.JuxUI.labelFor(_sortFields(), sortBy);
                        var liveItemsContainer = activePage.querySelector('.itemsContainer.collectionItemsContainer') || itemsContainer;
                        _resortCollection(itemId, liveItemsContainer, state);
                    }
                });
            });

            titleContainer.appendChild(button);

            if (state.sortBy !== 'SortName' || state.sortOrder !== 'Ascending') {
                // Delayed: confirmed live that resorting immediately here can race Jellyfin's own
                // native fetch/render of this same collection page, which replaces the .itemsContainer
                // element with a fresh one once its own async items fetch completes -- if that happens
                // after our resort, our sorted cards render into a node that's already been detached
                // from the document, invisibly. A short delay gives native rendering time to settle
                // first, and the container is re-queried fresh below (rather than reusing the possibly
                // now-detached `itemsContainer` captured above) so a resort scheduled just before a
                // native replacement still targets the live element.
                setTimeout(function () {
                    var liveItemsContainer = activePage.querySelector('.itemsContainer.collectionItemsContainer') || itemsContainer;
                    _resortCollection(itemId, liveItemsContainer, state);
                }, 1000);
            }
        }).catch(function (err) {
            console.error('[JellyUX] Collection sort setup failed:', err);
        });
    }

    function _resortCollection(collectionId, itemsContainer, state) {
        var api = window.JellyfinAPI;
        if (!api || !api.cardBuilder || !window.ApiClient) {
            return;
        }

        var userId = window.ApiClient.getCurrentUserId();
        var url = window.ApiClient.getUrl('Items', {
            userId: userId,
            ParentId: collectionId,
            SortBy: state.sortBy,
            SortOrder: state.sortOrder,
            Fields: 'PrimaryImageAspectRatio'
        });

        window.JuxCore.fetchWithTimeout(window.ApiClient, url).then(function (result) {
            var items = (result && result.Items) || [];
            itemsContainer.innerHTML = api.cardBuilder.getCardsHtml({
                items: items,
                shape: api.getPortraitShape(false),
                showTitle: true,
                overlayText: false,
                centerText: true,
                lazy: true,
                lines: 2
            });
            window.JuxCore.observeCardImages(itemsContainer);
        }).catch(function (err) {
            console.error('[JellyUX] Collection re-sort fetch failed:', err);
        });
    }

    window.juxCollections.init();

    // Guarded UMD-lite export (same convention as jux-watchlist.js), so Vitest can exercise the pure
    // functions directly without a real browser/DOM.
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = {
            _isBoxSet: _isBoxSet,
            _sortFields: _sortFields,
            _storageKeys: _storageKeys,
            _currentDetailItemId: window.JuxCore.currentDetailItemId,
            _syncObserver: _syncObserver,
            _resortCollection: _resortCollection
        };
    }
})();
