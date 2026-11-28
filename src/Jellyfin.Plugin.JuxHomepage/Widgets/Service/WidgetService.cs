using System.Collections.Concurrent;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Widgets.Personalized;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Widgets;

/// <summary>
/// Public API surface and session cache for the JellyUX home screen widget engine.
/// <para>
/// <see cref="GetWidgetsForUser(Guid, int, string?, CancellationToken)"/> returns the cached widget layout for a user, building it via
/// <see cref="WidgetLayoutResolver"/> on a cache miss (one build per user and language at a time) and
/// storing the result in <see cref="SessionCache"/>; an expired layout is served while it is rebuilt
/// in the background (PERF-01). Configuration resolution (merging global config with per-user
/// overrides, sorting, fan-out rank, MinItems filtering) lives entirely in
/// <see cref="WidgetLayoutResolver"/> -- this class owns only the public API and the cache.
/// </para>
/// <para>
/// <see cref="GetWidgetItems"/> fetches items for a specific widget on demand (called per section
/// by the front end).
/// </para>
/// </summary>
public sealed class WidgetService
{
    private const int PageSize = 20;

    /// <summary>
    /// How many sections from the top of the layout may carry their first page in the answer to
    /// <c>Sections?include=rows</c> (DR-034): the rows a first screen and the one below it show.
    /// </summary>
    internal const int FirstScreenRows = 6;

    /// <summary>Maximum number of expired layouts waiting for their background rebuild.</summary>
    private const int MaxQueuedRebuilds = 8;

    /// <summary>
    /// Maximum number of stored layouts waiting to be computed again in the background: at least the users kept ahead
    /// after a scan (<see cref="ActiveHomeUsers.MaxKeptUsers"/>), so none of them is dropped (R11 of phase 14).
    /// </summary>
    private const int MaxQueuedComputes = ActiveHomeUsers.MaxKeptUsers;

    private readonly ConcurrentDictionary<(Guid UserId, string Lang), (long Version, Lazy<Task<IReadOnlyList<WidgetDescriptor>>> Build)> _builds = new();
    private readonly ConcurrentDictionary<(Guid UserId, string Lang), byte> _queuedRebuilds = new();
    private readonly ConcurrentDictionary<(Guid UserId, string Lang), byte> _queuedComputes = new();
    private readonly ConcurrentDictionary<SectionId, byte> _queuedSectionReads = new();
    private readonly ConcurrentDictionary<Task, byte> _backgroundRebuilds = new();
    private readonly ConcurrentDictionary<Guid, long> _watchChanges = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<string, byte>> _cachedLanguages = new();
    private readonly SemaphoreSlim _rebuildGate = new(1, 1);
    private readonly SemaphoreSlim _sectionReadGate = new(1, 1);
    private readonly IWidgetRegistry _registry;
    private readonly SessionCache _sessionCache;
    private readonly WidgetLayoutResolver _layoutResolver;
    private readonly Func<PluginConfiguration?> _getConfiguration;
    private readonly ILogger<WidgetService> _logger;
    private readonly IPersonalizationState _personalizationState;
    private readonly SectionResultCache _sectionResults;
    private readonly IUserAccessWatch _accessWatch;
    private readonly BinaryMismatchReporter _mismatchReporter;
    private readonly StoredHomeScreens _stored;
    private readonly StoredSectionReader _storedReader;
    private int _queuedRebuildCount;
    private int _queuedComputeCount;
    private int _queuedSectionReadCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="WidgetService"/> class.
    /// </summary>
    /// <param name="registry">The widget registry, used for the direct lookup in <see cref="GetWidgetItems"/>.</param>
    /// <param name="sessionCache">The session layout cache.</param>
    /// <param name="layoutResolver">Resolves the effective widget layout configuration for a user.</param>
    /// <param name="getConfiguration">
    /// Factory that returns the current plugin configuration, used here only for the session cache TTL.
    /// Defaults to <c>Plugin.Instance?.Configuration</c> in production.
    /// </param>
    /// <param name="logger">Logger.</param>
    /// <param name="personalizationState">
    /// Reports a layout built before the user's first scoring finished, which is then not cached so
    /// the personalized sections appear on the next load.
    /// </param>
    /// <param name="sectionResults">
    /// Keeps the first page of each section the layout probe read and each page a section request
    /// read, so the client's section requests read no widget (PERF-03.b, PERF-06.a).
    /// </param>
    /// <param name="accessWatch">
    /// Drops the user's cached home screen after an administrator changed what they may see.
    /// </param>
    /// <param name="mismatchReporter">
    /// Tells the administrator when a section fails because the plugin build does not match the server
    /// (COMPAT-01.a).
    /// </param>
    /// <param name="stored">The deferred level of each home screen kept on disk (DR-033).</param>
    /// <param name="storedReader">Reads a page of a deferred section from its stored order with live user data.</param>
    public WidgetService(
        IWidgetRegistry registry,
        SessionCache sessionCache,
        WidgetLayoutResolver layoutResolver,
        Func<PluginConfiguration?> getConfiguration,
        ILogger<WidgetService> logger,
        IPersonalizationState personalizationState,
        SectionResultCache sectionResults,
        IUserAccessWatch accessWatch,
        BinaryMismatchReporter mismatchReporter,
        StoredHomeScreens stored,
        StoredSectionReader storedReader)
    {
        _registry = registry;
        _sessionCache = sessionCache;
        _layoutResolver = layoutResolver;
        _getConfiguration = getConfiguration;
        _logger = logger;
        _personalizationState = personalizationState;
        _sectionResults = sectionResults;
        _accessWatch = accessWatch;
        _mismatchReporter = mismatchReporter;
        _stored = stored;
        _storedReader = storedReader;

        // A library scan, a refreshed TMDb or award list: the stored orders that read it are computed again too.
        _sectionResults.SourcesCleared += _stored.MarkSourcesStale;
    }

    /// <summary>
    /// Returns the ordered list of widget descriptors for the user's home screen.
    /// Widgets that return fewer items than their MinItems threshold are excluded.
    /// Results are cached per user and language; past the TTL the cached layout is still served and a
    /// rebuild is queued in the background.
    /// </summary>
    /// <param name="userId">The requesting user's identifier.</param>
    /// <param name="page">Zero-based page index (each page contains up to <c>20</c> descriptors).</param>
    /// <param name="lang">
    /// The requested language code (e.g. "fr"), or null for the default (English). Determines the
    /// language of translated widget display names and is part of the session cache key, so each
    /// language gets its own cached layout.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of the home screen layout, and whether a later page exists.</returns>
    public Task<SectionsPage> GetWidgetsForUser(
        Guid userId,
        int page,
        string? lang,
        CancellationToken cancellationToken) =>
        GetWidgetsForUser(userId, page, lang, includeRows: false, cancellationToken);

    /// <summary>
    /// Returns a page of the user's layout and, with <paramref name="includeRows"/> on the first page, the first
    /// page of the sections of the first screen that are already held in memory (DR-034).
    /// </summary>
    /// <param name="userId">The requesting user's identifier.</param>
    /// <param name="page">Zero-based page index.</param>
    /// <param name="lang">The requested language code, or null for the default.</param>
    /// <param name="includeRows">Whether the first page carries the rows already held (<see cref="SectionsPage.Rows"/>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A page of the home screen layout, and whether a later page exists.</returns>
    public async Task<SectionsPage> GetWidgetsForUser(
        Guid userId,
        int page,
        string? lang,
        bool includeRows,
        CancellationToken cancellationToken)
    {
        _accessWatch.Check(userId);
        IReadOnlyList<WidgetDescriptor> descriptors;
        if (_sessionCache.TryGet(userId, lang, SessionTtl, out var cached, out var expired) && cached is not null)
        {
            if (expired)
            {
                QueueBackgroundRebuild(userId, lang);
            }

            descriptors = cached;
        }
        else
        {
            descriptors = await BuildOnce(userId, lang).WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        var sectionsPage = Paginate(descriptors, page);
        return includeRows && page <= 0 ? sectionsPage with { Rows = HeldFirstPages(userId, sectionsPage.Sections) } : sectionsPage;
    }

    /// <summary>
    /// The key of a section in <see cref="SectionsPage.Rows"/>: the one the client script names a row by
    /// (<c>_rowKey</c> of <c>jux-homepage.js</c>).
    /// </summary>
    /// <param name="descriptor">The section.</param>
    /// <returns>Its configuration row key, or its type and instance data.</returns>
    internal static string RowKeyOf(WidgetDescriptor descriptor) =>
        string.IsNullOrEmpty(descriptor.SectionKey) ? descriptor.WidgetType + "|" + descriptor.AdditionalData : descriptor.SectionKey;

    /// <summary>
    /// The first page of the sections of the first screen, as a section request would serve it from memory, for
    /// those held there and not stale; no widget nor stored order is read for the others, which the client asks
    /// for as before (on one core, reading them here would delay the layout of every row). A natively read section
    /// is never carried: the client reads it live from Jellyfin (V17). A page whose projection fails is dropped
    /// and left to its own request, which reports it.
    /// </summary>
    private Dictionary<string, WidgetResult> HeldFirstPages(Guid userId, IReadOnlyList<WidgetDescriptor> descriptors)
    {
        var rows = new Dictionary<string, WidgetResult>(StringComparer.Ordinal);
        foreach (var descriptor in descriptors.Take(FirstScreenRows))
        {
            if (descriptor.ReadNatively)
            {
                continue;
            }

            var configRow = _layoutResolver.ResolveConfigRow(descriptor.WidgetType, descriptor.AdditionalData, descriptor.SectionKey);
            var limit = Math.Clamp(descriptor.MaxItems, 1, MaxItemsOf(configRow));
            var section = SectionOf(userId, descriptor);
            if (!_sectionResults.TryGet(section, 0, limit, out var held, out var stale) || stale)
            {
                continue;
            }

            try
            {
                _ = held!.Items;
                rows[RowKeyOf(descriptor)] = held;
            }
            catch (Exception ex)
            {
                _sectionResults.Remove(section, held!);
                _logger.LogDebug(ex, "The held page of section '{WidgetType}' failed to project for user {UserId}; left to its own request.", descriptor.WidgetType, userId);
            }
        }

        return rows;
    }

    // A section never returns more than its configured MaxItems (TODO_V4.md 5.5, F-21).
    private static int MaxItemsOf(WidgetConfig? configRow) =>
        Math.Clamp(configRow?.MaxItems ?? WidgetConfig.MaxItemsCeiling, 1, WidgetConfig.MaxItemsCeiling);

    /// <summary>
    /// Test-only seam: completes once every queued background rebuild has finished.
    /// </summary>
    /// <returns>A task that completes when no background rebuild is left.</returns>
    internal Task WhenIdleForTesting() => Task.WhenAll(_backgroundRebuilds.Keys);

    private TimeSpan SessionTtl => TimeSpan.FromMinutes(_getConfiguration()?.Cache?.SessionTtlMinutes ?? 15);

    /// <summary>Gets how long a stored layout is read again before it is computed again (DR-033).</summary>
    private TimeSpan DeferredFreshness => TimeSpan.FromHours(_getConfiguration()?.Cache?.DeferredFreshnessHours ?? 24);

    /// <summary>
    /// Builds the user's layout, or joins the build already running for the same user and language,
    /// so simultaneous misses cost one build (<c>Sections_SimultaneousMisses_BuildOnce</c>). A build
    /// started before the cache was cleared or invalidated is not joined: it read the old
    /// configuration (<c>Sections_MissAfterClear_DoesNotJoinTheBuildStartedBefore</c>). The shared
    /// build ignores any one caller's cancellation; each caller stops waiting on its own.
    /// </summary>
    private Task<IReadOnlyList<WidgetDescriptor>> BuildOnce(Guid userId, string? lang)
    {
        var key = (userId, SessionCache.NormalizeKey(lang));
        var version = _sessionCache.VersionOf(userId);
        return _builds.AddOrUpdate(
            key,
            _ => NewBuild(key, lang, version),
            (_, running) => running.Version == version ? running : NewBuild(key, lang, version)).Build.Value;
    }

    private (long Version, Lazy<Task<IReadOnlyList<WidgetDescriptor>>> Build) NewBuild((Guid UserId, string Lang) key, string? lang, long version)
    {
        Lazy<Task<IReadOnlyList<WidgetDescriptor>>>? build = null;
        build = new Lazy<Task<IReadOnlyList<WidgetDescriptor>>>(() => RunBuild(key, lang, version, build!));
        return (version, build);
    }

    // A build leaves the joinable builds when it ends, and only itself: never a later build of the same key (R11).
    private async Task<IReadOnlyList<WidgetDescriptor>> RunBuild((Guid UserId, string Lang) key, string? lang, long version, Lazy<Task<IReadOnlyList<WidgetDescriptor>>> self)
    {
        try
        {
            return await BuildAndStore(key, lang, version, compute: false, keepInMemory: true).ConfigureAwait(false);
        }
        finally
        {
            if (_builds.TryGetValue(key, out var current) && ReferenceEquals(current.Build, self))
            {
                _builds.TryRemove(KeyValuePair.Create(key, current));
            }
        }
    }

    /// <summary>
    /// Builds the layout and caches it. Unless <paramref name="compute"/> is set, a stored layout of the current
    /// configuration is read again (DR-033): its deferred rows are projected from their stored order with live user
    /// data, without scoring nor probing them; when it is older than the deferred freshness, marked due, or a row ran
    /// short, it is still served and computed again in the background. Otherwise every row is computed and the
    /// deferred ones are stored, unless the layout was built before the user's first scoring finished. A computation
    /// (<paramref name="compute"/>) warms the user's scores first and stops when it cannot: it never builds a layout
    /// served before the scoring finished, so it leaves the pending flag of a visit's build alone (R11). Without
    /// <paramref name="keepInMemory"/>, the layout is stored only, not cached (the nightly task past the kept users).
    /// </summary>
    private async Task<IReadOnlyList<WidgetDescriptor>> BuildAndStore((Guid UserId, string Lang) key, string? lang, long version, bool compute, bool keepInMemory, bool oneProbeAtATime = false)
    {
        if (compute && !await _personalizationState.WarmAsync(key.UserId, CancellationToken.None).ConfigureAwait(false))
        {
            _logger.LogDebug("Scoring queue full; the home screen of user {UserId} is computed at a later visit.", key.UserId);
            return [];
        }

        // Read before the probes, so a page probed before the user's data changed is not kept.
        var stamp = _sectionResults.StampOf(key.UserId);
        var watchChanges = _watchChanges.GetValueOrDefault(key.UserId);
        var startedAt = _stored.UtcNow;
        var ttl = SessionTtl;
        Action<WidgetDescriptor, int, WidgetResult>? keepProbedPage = keepInMemory
            ? (descriptor, limit, page) => _sectionResults.Set(
                SectionOf(key.UserId, descriptor), 0, limit, page, stamp, ttl, _registry.GetByType(descriptor.WidgetType)?.Sources)
            : null;
        var discriminant = _layoutResolver.DiscriminantOf(key.UserId);
        var stored = compute ? null : _stored.Read(key.UserId, key.Lang, discriminant, DeferredFreshness);
        var build = await _layoutResolver.BuildAsync(key.UserId, lang, keepProbedPage, stored?.Layout, _storedReader, oneProbeAtATime, CancellationToken.None).ConfigureAwait(false);

        // A layout built before the user's first scoring finished is served, never cached nor stored, so an
        // expired one is never served in its place either (Sections_PendingScoring_IsNotCachedNorServedStale).
        if (compute || !_personalizationState.TakePendingServed(key.UserId))
        {
            if (keepInMemory)
            {
                _sessionCache.Set(key.UserId, lang, build.Descriptors, version);
                _cachedLanguages.GetOrAdd(key.UserId, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal))[key.Lang] = 0;
            }

            if (build.Computed is { } computed)
            {
                computed.ComputedAtUtc = startedAt;
                computed.Discriminant = discriminant;
                _stored.Write(key.UserId, key.Lang, computed);
            }
        }

        if (stored is { } read && (!read.Fresh || build.Due))
        {
            QueueBackgroundCompute(key.UserId, lang);
        }

        // The watch state changed while this layout was built: its probes may have run before the change.
        if (keepInMemory && _watchChanges.GetValueOrDefault(key.UserId) != watchChanges)
        {
            RebuildIfDirectRowLeftOut(key.UserId, key.Lang);
        }

        return build.Descriptors;
    }

    /// <summary>
    /// Rebuilds an expired layout in the background (PERF-01), one rebuild at a time server-wide and at
    /// most <see cref="MaxQueuedRebuilds"/> queued, like the scoring queue: when the queue is full the
    /// expired layout is served as is and a later request queues the rebuild again
    /// (<c>Sections_AfterTtl_ServesPreviousLayoutAndRebuildsOnce</c>, <c>Sections_RebuildQueueFull_ServesExpiredWithoutQueueing</c>).
    /// </summary>
    private void QueueBackgroundRebuild(Guid userId, string? lang, bool evenFresh = false)
    {
        var key = (userId, SessionCache.NormalizeKey(lang));
        if ((!evenFresh && _builds.ContainsKey(key)) || !_queuedRebuilds.TryAdd(key, 0))
        {
            return;
        }

        if (Interlocked.Increment(ref _queuedRebuildCount) > MaxQueuedRebuilds)
        {
            Interlocked.Decrement(ref _queuedRebuildCount);
            _queuedRebuilds.TryRemove(key, out _);
            _logger.LogDebug("Layout rebuild queue full; serving the expired layout of user {UserId} as is.", userId);
            return;
        }

        var rebuild = Task.Run(async () =>
        {
            var watchChanges = _watchChanges.GetValueOrDefault(userId);
            try
            {
                await _rebuildGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    if (_sessionCache.TryGet(userId, lang, SessionTtl, out _, out var stillExpired) && (stillExpired || evenFresh))
                    {
                        // A fresh layout is rebuilt by a build of its own: the one that may still run probed too early.
                        await (evenFresh
                            ? BuildAndStore(key, lang, _sessionCache.VersionOf(userId), compute: false, keepInMemory: true)
                            : BuildOnce(userId, lang)).ConfigureAwait(false);
                    }
                }
                finally
                {
                    _rebuildGate.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to rebuild the home layout of user {UserId} in the background.", userId);
            }
            finally
            {
                _queuedRebuilds.TryRemove(key, out _);
                Interlocked.Decrement(ref _queuedRebuildCount);
            }

            // A change that came while this rebuild held its place in the queue could queue none of its own.
            if (_watchChanges.GetValueOrDefault(userId) != watchChanges)
            {
                RebuildIfDirectRowLeftOut(userId, key.Item2);
            }
        });
        TrackBackground(rebuild);
    }

    /// <summary>
    /// Told that the user ended a playback, toggled a played state or rated a title (DR-032): a direct row the cached
    /// layout left out, Continue Watching before the first playback or an empty watchlist, may have items now. A layout
    /// being built is checked again when it ends, since its probes may have run before the change.
    /// </summary>
    /// <param name="userId">The user.</param>
    public void WatchStateChanged(Guid userId)
    {
        _watchChanges.AddOrUpdate(userId, 1, (_, changes) => changes + 1);
        if (_cachedLanguages.TryGetValue(userId, out var languages))
        {
            foreach (var lang in languages.Keys)
            {
                RebuildIfDirectRowLeftOut(userId, lang);
            }
        }
    }

    /// <summary>
    /// Rebuilds the cached layout in the background when it lacks a direct row of the configuration: the row was left
    /// out for want of items, and only a rebuild brings it back before the layout expires. A layout with every direct
    /// row is left alone (its rows are read live), and so is a missing deferred row, which a computation brings back.
    /// </summary>
    private void RebuildIfDirectRowLeftOut(Guid userId, string lang)
    {
        if (!_sessionCache.TryGet(userId, lang, SessionTtl, out var cached, out _) || cached is null)
        {
            return;
        }

        var held = cached.Select(descriptor => descriptor.SectionKey).ToHashSet(StringComparer.Ordinal);
        if (!_layoutResolver.DirectSectionKeys(userId).All(held.Contains))
        {
            QueueBackgroundRebuild(userId, lang, evenFresh: true);
        }
    }

    /// <summary>
    /// Returns whether the user has a stored layout in <paramref name="lang"/>, of the current configuration and still
    /// fresh, which a build reads again without scoring nor probing (DR-033).
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="lang">The language of the layout.</param>
    /// <returns>True when the stored layout is fresh.</returns>
    public bool HasFreshStoredLayout(Guid userId, string? lang) =>
        _stored.Read(userId, SessionCache.NormalizeKey(lang), _layoutResolver.DiscriminantOf(userId), DeferredFreshness) is { Fresh: true };

    /// <summary>
    /// Computes the user's layout in <paramref name="lang"/> and stores its deferred rows (the nightly task, DR-033):
    /// scoring and probes included, behind the same gate as the background rebuilds, so one layout is built at a time
    /// on the server; the layout and its first pages are cached as a visit would leave them.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="lang">The language of the layout.</param>
    /// <param name="keepInMemory">Whether the layout and its first pages are cached too, or only stored.</param>
    /// <param name="cancellationToken">Cancels the wait for the gate; a computation once started runs to its end.</param>
    /// <returns>A task that completes once the layout is stored.</returns>
    public async Task ComputeAsync(Guid userId, string? lang, bool keepInMemory, CancellationToken cancellationToken)
    {
        await _rebuildGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await BuildAndStore((userId, SessionCache.NormalizeKey(lang)), lang, _sessionCache.VersionOf(userId), compute: true, keepInMemory, oneProbeAtATime: true).ConfigureAwait(false);
        }
        finally
        {
            _rebuildGate.Release();
        }
    }

    /// <summary>
    /// Computes the user's layout in <paramref name="lang"/> again in the background, its deferred rows stored (S5: the
    /// active users after a library scan): one build at a time server-wide, at most <see cref="MaxQueuedComputes"/>
    /// queued; a full queue leaves the user to their next visit.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="lang">The language of the layout.</param>
    public void ComputeInBackground(Guid userId, string? lang) => QueueBackgroundCompute(userId, lang);

    /// <summary>
    /// Computes a stored layout again in the background (DR-033): one build at a time server-wide, behind the same gate
    /// as the expired layouts, at most <see cref="MaxQueuedComputes"/> queued; the stored layout is served meanwhile.
    /// </summary>
    private void QueueBackgroundCompute(Guid userId, string? lang)
    {
        var key = (userId, SessionCache.NormalizeKey(lang));
        if (!_queuedComputes.TryAdd(key, 0))
        {
            return;
        }

        if (Interlocked.Increment(ref _queuedComputeCount) > MaxQueuedComputes)
        {
            Interlocked.Decrement(ref _queuedComputeCount);
            _queuedComputes.TryRemove(key, out _);
            _logger.LogDebug("Home screen compute queue full; serving the stored layout of user {UserId} as is.", userId);
            return;
        }

        TrackBackground(Task.Run(async () =>
        {
            try
            {
                await _rebuildGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await BuildAndStore(key, lang, _sessionCache.VersionOf(userId), compute: true, keepInMemory: true).ConfigureAwait(false);
                }
                finally
                {
                    _rebuildGate.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to compute the home screen of user {UserId} in the background.", userId);
            }
            finally
            {
                _queuedComputes.TryRemove(key, out _);
                Interlocked.Decrement(ref _queuedComputeCount);
            }
        }));
    }

    /// <summary>
    /// Reads a stale section page again in the background (REV-04.b, DR-032) and stores it, in a queue of its own so
    /// that a burst of stale pages after playback ends never holds back a layout rebuild: one at a time server-wide,
    /// at most <see cref="MaxQueuedRebuilds"/> queued, the stale page served meanwhile (<c>StalePage_IsServedAndReadAgainInTheBackground_ThenTheNewPageIsServed</c>).
    /// </summary>
    private void QueueBackgroundSectionRead(SectionId section, IWidget widget, WidgetPayload payload)
    {
        if (!_queuedSectionReads.TryAdd(section, 0))
        {
            return;
        }

        if (Interlocked.Increment(ref _queuedSectionReadCount) > MaxQueuedRebuilds)
        {
            Interlocked.Decrement(ref _queuedSectionReadCount);
            _queuedSectionReads.TryRemove(section, out _);
            _logger.LogDebug("Section read queue full; serving the stale {WidgetType} page of user {UserId} as is.", section.WidgetType, section.UserId);
            return;
        }

        TrackBackground(Task.Run(async () =>
        {
            try
            {
                await _sectionReadGate.WaitAsync().ConfigureAwait(false);
                try
                {
                    var stamp = _sectionResults.StampOf(section.UserId);
                    var result = await ReadSection(section, widget, payload, CancellationToken.None).ConfigureAwait(false);
                    _ = result.Items;
                    _sectionResults.Set(section, payload.StartIndex, payload.Limit, result, stamp, SessionTtl, widget.Sources);
                }
                finally
                {
                    _sectionReadGate.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to read the {WidgetType} section of user {UserId} again in the background.", section.WidgetType, section.UserId);
            }
            finally
            {
                _queuedSectionReads.TryRemove(section, out _);
                Interlocked.Decrement(ref _queuedSectionReadCount);
            }
        }));
    }

    private void TrackBackground(Task task)
    {
        _backgroundRebuilds.TryAdd(task, 0);
        _ = task.ContinueWith(t => _backgroundRebuilds.TryRemove(t, out _), TaskScheduler.Default);
    }

    /// <summary>
    /// Fetches items for a specific widget on demand.
    /// Called by <c>GET /JuxHomepage/Section/{widgetType}</c> when the front end loads a section.
    /// </summary>
    /// <param name="userId">The requesting user's identifier.</param>
    /// <param name="widgetType">The widget type identifier.</param>
    /// <param name="additionalData">Optional instance-specific data (e.g. library ID).</param>
    /// <param name="sectionKey">The section's key from the layout, naming its configuration row (F-27).</param>
    /// <param name="startIndex">Zero-based start index for pagination.</param>
    /// <param name="limit">Maximum number of items to return.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="WidgetResult"/>, or null if the widget type is not registered.</returns>
    public async Task<WidgetResult?> GetWidgetItems(
        Guid userId,
        string widgetType,
        string? additionalData,
        string? sectionKey,
        int startIndex,
        int limit,
        CancellationToken cancellationToken)
    {
        var widget = _registry.GetByType(widgetType);
        if (widget is null)
        {
            return null;
        }

        // Forward the configured ExtraParams (e.g. "excludeWatched" for personalized widgets, or a
        // Discover instance's filter parameters) so on-demand section fetches honor the same
        // settings as the layout probe.
        var configRow = _layoutResolver.ResolveConfigRow(widgetType, additionalData, sectionKey);
        var extra = configRow?.GetExtraParamsDictionary();

        var maxItems = MaxItemsOf(configRow);

        var payload = new WidgetPayload
        {
            UserId = userId,
            AdditionalData = additionalData,
            StartIndex = Math.Max(0, startIndex),
            Limit = Math.Clamp(limit, 1, maxItems),
            ExtraParams = extra,
            SortBy = configRow?.SortBy ?? WidgetSort.SortName,
            SortOrder = configRow?.SortOrder ?? WidgetSort.Ascending,
            MaxItems = maxItems
        }.WithFeatured(configRow, widget.GetDescriptor());

        // The page the layout probe or an earlier request kept is served without reading the widget
        // (Section_AfterLayoutBuild_IsServedFromTheProbe, Section_ReadTwice_ReadsItsWidgetOnce).
        var section = new SectionId(userId, widgetType, additionalData, sectionKey);
        _accessWatch.Check(userId);
        WidgetResult? stored = null;
        var hit = _sectionResults.TryGet(section, payload.StartIndex, payload.Limit, out stored, out var stale);

        // A direct page is never served stale (V17): one stored by a read that raced a playback end is read again.
        hit &= !(stale && widget.Freshness == FreshnessLevel.Direct);
        var stamp = _sectionResults.StampOf(userId);
        try
        {
            var result = hit ? stored! : await ReadSection(section, widget, payload, cancellationToken).ConfigureAwait(false);
            if (hit && stale)
            {
                QueueBackgroundSectionRead(section, widget, payload);
            }

            // Projected here, so a failed projection is answered like a failed read and never kept.
            _ = result.Items;
            if (!hit)
            {
                _sectionResults.Set(section, payload.StartIndex, payload.Limit, result, stamp, SessionTtl, widget.Sources);
            }

            return result;
        }
        catch (Exception ex)
        {
            if (hit)
            {
                _sectionResults.Remove(section, stored!);
            }

            _logger.LogError(ex, "Widget '{WidgetType}' threw an exception during GetWidgetItems for user {UserId}.", widgetType, userId);
            await _mismatchReporter.ReportAsync(widgetType, ex).ConfigureAwait(false);

            return WidgetResult.Empty;
        }
    }

    /// <summary>
    /// Reads a page of a section: a deferred section's first page from its stored order with live user data when a
    /// stored layout of the current configuration holds it (DR-033), otherwise from its widget.
    /// </summary>
    private Task<WidgetResult> ReadSection(SectionId section, IWidget widget, WidgetPayload payload, CancellationToken cancellationToken)
    {
        if (widget.Freshness == FreshnessLevel.Deferred
            && payload.StartIndex == 0
            && _stored.IdsOf(section.UserId, _layoutResolver.DiscriminantOf(section.UserId), section, DeferredFreshness) is { } stored)
        {
            // An order no longer fresh (a scan, a new scoring) is still served, and computed again (R11).
            if (!stored.Fresh)
            {
                QueueBackgroundCompute(section.UserId, stored.Lang);
            }

            return Task.FromResult(_storedReader.Read(widget, payload, stored.Ids).Page);
        }

        return widget.GetItemsAsync(payload, cancellationToken);
    }

    private static SectionId SectionOf(Guid userId, WidgetDescriptor descriptor) =>
        new(userId, descriptor.WidgetType, descriptor.AdditionalData, descriptor.SectionKey);

    /// <summary>
    /// Returns whether JellyUX runs for the user: enabled globally and not turned off by the user
    /// (TODO_V4.md 8.3, F-36).
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <returns>True when JellyUX runs for this user.</returns>
    public bool IsEnabledFor(Guid userId) => _layoutResolver.IsEnabledFor(userId);

    /// <summary>
    /// Drops the cached layout of a user whose own settings changed, so the next home screen shows
    /// them at once.
    /// </summary>
    /// <param name="userId">The user.</param>
    public void InvalidateUser(Guid userId) => _sessionCache.Invalidate(userId);

    internal static SectionsPage Paginate(IReadOnlyList<WidgetDescriptor> all, int page)
    {
        var skip = Math.Max(0, page) * PageSize;
        return new SectionsPage(all.Skip(skip).Take(PageSize).ToList().AsReadOnly(), skip + PageSize < all.Count);
    }
}
