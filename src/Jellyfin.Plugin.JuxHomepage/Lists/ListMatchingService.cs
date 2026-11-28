using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.TMDb;
using Jellyfin.Plugin.JuxHomepage.TMDb.Models;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>
/// Matches the imported lists to the library in the background, a list never twice at once: the entries are read
/// again from the source file, matched without leaving the server (<see cref="ListMatcher"/>), then the
/// entries left without a match are searched on TMDb by title and year, movie first, then show, when a TMDb
/// key is configured. A search that got an answer is remembered (for good when it found an id, seven days
/// when it found none); one that failed is asked again by the next matching. A matching that ends brings
/// the collection of the list in line (<see cref="ListCollectionService"/>).
/// </summary>
public sealed class ListMatchingService : IDisposable
{
    /// <summary>The matches of a list, in its folder.</summary>
    internal const string MatchesFileName = "matches.json";

    /// <summary>The TMDb searches remembered for every list, in the lists folder.</summary>
    internal const string SearchCacheFileName = "tmdb-search.json";

    /// <summary>The number of TMDb searches running at once.</summary>
    internal const int MaxParallelSearches = 4;

    /// <summary>The largest number of TMDb searches remembered.</summary>
    internal const int MaxRememberedSearches = 20000;

    /// <summary>The number of searches TMDb may leave unanswered before a matching stops asking.</summary>
    internal const int MaxFailedSearches = 3;

    /// <summary>How long a search that found nothing is believed.</summary>
    internal static readonly TimeSpan EmptySearchLifetime = TimeSpan.FromDays(7);

    private readonly ImportedListStore _store;
    private readonly ILibraryManager _libraryManager;
    private readonly ITMDbApiClient _tmdb;
    private readonly Func<PluginConfiguration?> _getConfiguration;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ListMatchingService> _logger;
    private readonly ListCollectionService? _collections;
    private readonly SemaphoreSlim _searchThrottle = new(MaxParallelSearches, MaxParallelSearches);
    private readonly Lock _searchCacheGate = new();
    private readonly CancellationTokenSource _stopping = new();
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, bool> _runs = [];
    private Task _background = Task.CompletedTask;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ListMatchingService"/> class.</summary>
    /// <param name="store">The imported lists.</param>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="tmdb">TMDb HTTP API client.</param>
    /// <param name="getConfiguration">Accessor of the current plugin configuration.</param>
    /// <param name="timeProvider">Clock of the matching dates and of the remembered searches.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="collections">The collections of the lists, brought in line after each matching; none when null (tests).</param>
    public ListMatchingService(
        ImportedListStore store,
        ILibraryManager libraryManager,
        ITMDbApiClient tmdb,
        Func<PluginConfiguration?> getConfiguration,
        TimeProvider timeProvider,
        ILogger<ListMatchingService> logger,
        ListCollectionService? collections = null)
    {
        _collections = collections;
        _store = store;
        _libraryManager = libraryManager;
        _tmdb = tmdb;
        _getConfiguration = getConfiguration;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// Matches a list in the background. A list already waiting or being matched is matched once more
    /// after its current run, so a change made meanwhile is never left out.
    /// </summary>
    /// <param name="id">The list.</param>
    public void Queue(Guid id) => Queue(id, null);

    /// <summary>
    /// Matches every list in the background after a change of the library, which is read once for all of
    /// them.
    /// </summary>
    public void QueueAll() => QueueSharing(_store.ReadAll().Select(entry => entry.Id));

    /// <summary>
    /// Matches the lists whose matching is missing or was computed from another file: a server stopped
    /// during a matching leaves such a list.
    /// </summary>
    public void QueuePending() =>
        QueueSharing(_store.ReadAll()
            .Where(entry => entry.Read.Value is { } list
                && _store.ReadDerived<ListMatches>(entry.Id, MatchesFileName)?.SourceSha256 != list.SourceSha256)
            .Select(entry => entry.Id));

    private void QueueSharing(IEnumerable<Guid> ids)
    {
        var index = new Lazy<ListLibraryIndex>(() => ListLibraryIndex.Build(_libraryManager));
        foreach (var id in ids)
        {
            Queue(id, index);
        }
    }

    private void Queue(Guid id, Lazy<ListLibraryIndex>? sharedIndex)
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_runs.ContainsKey(id))
            {
                _runs[id] = true;
                return;
            }

            _runs[id] = false;
            var run = Task.Run(() => RunAsync(id, sharedIndex));
            _background = Task.WhenAll(_background, run);
        }
    }

    /// <summary>Builds the matching report of a list.</summary>
    /// <param name="id">The list.</param>
    /// <returns>The report, or null for an unknown list.</returns>
    public ListReport? GetReport(Guid id)
    {
        var read = _store.Read(id);
        if (read.Status == StoredReadStatus.Missing)
        {
            return null;
        }

        var matches = _store.ReadDerived<ListMatches>(id, MatchesFileName);
        var entries = matches?.Entries ?? [];
        bool running;
        lock (_gate)
        {
            running = _runs.ContainsKey(id);
        }

        var current = matches is not null && matches.SourceSha256 == read.Value?.SourceSha256;
        return new ListReport
        {
            List = ImportedListSummary.From(id, read),
            State = running ? ListMatchingState.Running : current ? ListMatchingState.Done : ListMatchingState.Pending,
            MatchedAtUtc = matches?.MatchedAtUtc,
            LibraryItemCount = matches?.LibraryItemCount ?? 0,
            TmdbState = matches?.TmdbState ?? ListTmdbState.NotNeeded,
            TmdbUnsearched = entries.Count(NeedsSearch),
            CorrectionsDamaged = matches?.CorrectionsDamaged ?? false,
            Total = entries.Count,
            Found = entries.Count(e => e.Status == ListMatchStatus.Found),
            FoundById = entries.Count(e => e.Method == ListMatchMethod.Id),
            FoundByTitle = entries.Count(e => e.Method == ListMatchMethod.Title),
            FoundByCorrection = entries.Count(e => e is { Status: ListMatchStatus.Found, Method: ListMatchMethod.Manual }),
            NotFound = entries.Where(e => e.Status == ListMatchStatus.NotFound).ToList(),
            Ambiguous = entries.Where(e => e.Status == ListMatchStatus.Ambiguous).ToList(),
            MatchedByYearTolerance = entries.Where(e => e.Method == ListMatchMethod.YearTolerance).ToList(),
            MatchedByTmdb = entries.Where(e => e.Method == ListMatchMethod.Tmdb).ToList(),
            Corrected = entries.Where(e => e.Method == ListMatchMethod.Manual).ToList()
        };
    }

    /// <summary>
    /// Saves, replaces or removes the correction of one entry, then matches the list again. The correction
    /// is attached to the key of the entry, so it survives a new file of the list.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="request">The correction.</param>
    /// <returns>How it ended.</returns>
    public ListCorrectionOutcome SetCorrection(Guid id, ListCorrectionRequest request)
    {
        if (_store.Read(id).Status == StoredReadStatus.Missing)
        {
            return ListCorrectionOutcome.UnknownList;
        }

        var document = ReadEntries(id);
        if (document is null)
        {
            return ListCorrectionOutcome.Damaged;
        }

        if (string.IsNullOrEmpty(request.Key) || !document.Entries.Any(e => ListKeys.OfEntry(e) == request.Key))
        {
            return ListCorrectionOutcome.UnknownEntry;
        }

        // The matching knows a movie by the id of its primary version, so that id is the one pinned.
        Guid? pinned = null;
        if (request is { NoMatch: false, ItemId: { } itemId })
        {
            var item = itemId.Equals(Guid.Empty) ? null : _libraryManager.GetItemById(itemId);
            if (item is not (Movie or Series))
            {
                return ListCorrectionOutcome.UnknownItem;
            }

            pinned = ListLibraryIndex.PrimaryIdOf(item);
        }

        var key = request.Key;
        var outcome = _store.UpdateCorrections(id, corrections =>
        {
            if (request.NoMatch)
            {
                corrections[key] = new ListCorrection { NoMatch = true };
            }
            else if (pinned is { } target)
            {
                corrections[key] = new ListCorrection { ItemId = target };
            }
            else
            {
                corrections.Remove(key);
            }
        });
        switch (outcome)
        {
            case ListWriteOutcome.Written:
                Queue(id);
                return ListCorrectionOutcome.Saved;
            case ListWriteOutcome.Missing:
                return ListCorrectionOutcome.UnknownList;
            case ListWriteOutcome.Damaged:
                return ListCorrectionOutcome.Damaged;
            default:
                return ListCorrectionOutcome.NotStored;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _stopping.Cancel();
        _stopping.Dispose();
        _searchThrottle.Dispose();
    }

    /// <summary>Completes when no matching is queued or running.</summary>
    /// <returns>A task for the tests to await.</returns>
    internal async Task WhenIdleForTesting()
    {
        while (true)
        {
            Task background;
            lock (_gate)
            {
                if (_runs.Count == 0)
                {
                    return;
                }

                background = _background;
            }

            await background.ConfigureAwait(false);
        }
    }

    private static bool NeedsSearch(ListEntryMatch match) =>
        match is { Status: ListMatchStatus.NotFound, Method: ListMatchMethod.None, TmdbSearched: false, Year: not null }
        && ListKeys.FoldTitle(match.Title).Length > 0;

    private static Guid? FindMovie(ListLibraryIndex index, int? tmdbId) =>
        index.FindByTmdb(tmdbId?.ToString(System.Globalization.CultureInfo.InvariantCulture), series: false);

    private static Guid? FindShow(ListLibraryIndex index, int? tmdbId) =>
        index.FindByTmdb(tmdbId?.ToString(System.Globalization.CultureInfo.InvariantCulture), series: true);

    // A remembered answer stands while the library holds its movie; else the show must have been asked too,
    // and an answer without any id is believed for a limited time.
    private static bool IsSettled(RememberedSearch known, ListLibraryIndex index, DateTime now) =>
        FindMovie(index, known.MovieId) is not null
        || (known.ShowSearched && (known.MovieId is not null || known.ShowId is not null || now - known.SearchedAtUtc < EmptySearchLifetime));

    // The first result of the year, or of a year next to it, kept only when TMDb knows it by the title of the
    // entry: its title or original title in the search answer, otherwise one of its alternative titles (one
    // more request). Measured on 204 matches of 43 real lists: the only match this refuses was a wrong one
    // ("The Return" of 2003 answered by a title that merely holds these words); the titles of the answer
    // alone would have refused four right ones. A result without any title is kept: nothing to compare.
    // Answered is false when TMDb did not answer for the alternative titles.
    private async Task<(bool Answered, int? Id)> PickAsync(IReadOnlyList<TMDbTitleSearchResult> results, string title, int year, bool show, CancellationToken cancellationToken)
    {
        var picked = results.FirstOrDefault(r => r.Year == year) ?? results.FirstOrDefault(r => r.Year is { } y && Math.Abs(y - year) == 1);
        if (picked is null)
        {
            return (true, null);
        }

        var wanted = ListKeys.FoldTitle(title);
        bool IsWanted(string known) => string.Equals(ListKeys.FoldTitle(known), wanted, StringComparison.Ordinal);
        if (!picked.Titles.Any() || picked.Titles.Any(IsWanted))
        {
            return (true, picked.Id);
        }

        var others = await _tmdb.GetAlternativeTitlesAsync(show, picked.Id, cancellationToken).ConfigureAwait(false);
        return others is null ? (false, null) : (true, others.Any(IsWanted) ? picked.Id : null);
    }

    // A list has one run at a time (Queue), so two lists are matched side by side; they share the TMDb
    // throttle and the remembered searches. The library read shared by a batch serves the first pass only:
    // a list queued again meanwhile reads the library anew.
    private async Task RunAsync(Guid id, Lazy<ListLibraryIndex>? sharedIndex)
    {
        var again = true;
        while (again)
        {
            try
            {
                await MatchAsync(id, sharedIndex?.Value, _stopping.Token).ConfigureAwait(false);
                sharedIndex = null;
                if (_collections is not null)
                {
                    await _collections.SyncAsync(id, _stopping.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogDebug("The matching of list {ListId} stopped with the server.", id);
            }
            catch (ObjectDisposedException)
            {
                _logger.LogDebug("The matching of list {ListId} stopped with the server.", id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "The matching of list {ListId} failed.", id);
            }

            lock (_gate)
            {
                again = _runs[id] && !_disposed;
                if (again)
                {
                    _runs[id] = false;
                }
                else
                {
                    _runs.Remove(id);
                }
            }
        }
    }

    private ImportedListDocument? ReadEntries(Guid id) => ReadEntries(id, out _);

    private ImportedListDocument? ReadEntries(Guid id, out string sourceSha256)
    {
        var source = _store.ReadSource(id);
        var read = source is null ? null : ListCsvReader.Read(source);
        sourceSha256 = source is null ? string.Empty : Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(source));
        if (read?.Document is null)
        {
            _logger.LogError("The source file of list {ListId} is missing or cannot be read as a list ({Error}).", id, read?.Error);
        }

        return read?.Document;
    }

    private async Task MatchAsync(Guid id, ListLibraryIndex? sharedIndex, CancellationToken cancellationToken)
    {
        // The matches carry the hash of the bytes they were computed from: a report is "done" only when that
        // hash is the one the description of the list gives.
        var document = ReadEntries(id, out var sourceSha256);
        if (document is null)
        {
            return;
        }

        var corrections = _store.ReadCorrections(id);
        var started = _timeProvider.GetTimestamp();
        var index = sharedIndex ?? ListLibraryIndex.Build(_libraryManager);
        var indexTime = _timeProvider.GetElapsedTime(started);
        var entries = document.Entries
            .Select(entry => ListMatcher.MatchLocal(entry, index, corrections.Value ?? new Dictionary<string, ListCorrection>()))
            .ToList();
        var tmdbState = await SearchUnmatchedAsync(entries, index, cancellationToken).ConfigureAwait(false);

        _store.WriteDerived(id, MatchesFileName, new ListMatches
        {
            Format = ImportedListStore.FormatVersion,
            SourceSha256 = sourceSha256,
            MatchedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
            LibraryItemCount = index.Count,
            TmdbState = tmdbState,
            CorrectionsDamaged = corrections.Status == StoredReadStatus.Damaged,
            Entries = entries
        });
        _logger.LogInformation(
            "List {ListId}: {Found} of {Total} entries matched to {LibraryCount} library titles read in {IndexMs} ms (TMDb search: {TmdbState}).",
            id,
            entries.Count(e => e.Status == ListMatchStatus.Found),
            entries.Count,
            index.Count,
            (long)indexTime.TotalMilliseconds,
            tmdbState);
    }

    private async Task<ListTmdbState> SearchUnmatchedAsync(List<ListEntryMatch> entries, ListLibraryIndex index, CancellationToken cancellationToken)
    {
        var unmatched = entries.Where(NeedsSearch).ToLookup(e => ListKeys.TitleYear(ListKeys.FoldTitle(e.Title), e.Year!.Value), StringComparer.Ordinal);
        if (unmatched.Count == 0)
        {
            return ListTmdbState.NotNeeded;
        }

        if (string.IsNullOrWhiteSpace(_getConfiguration()?.ApiKeys?.TMDb))
        {
            return ListTmdbState.NoKey;
        }

        var cache = _store.ReadDerived<Dictionary<string, RememberedSearch>>(null, SearchCacheFileName) ?? [];
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var answers = new Dictionary<string, RememberedSearch>(StringComparer.Ordinal);
        var toAsk = new List<string>();
        foreach (var key in unmatched.Select(group => group.Key))
        {
            if (cache.TryGetValue(key, out var known) && known is not null && IsSettled(known, index, now))
            {
                answers[key] = known;
            }
            else
            {
                toAsk.Add(key);
            }
        }

        // The answers are remembered even when the run is cut short (server stopping, a search that throws).
        var asked = new Dictionary<string, RememberedSearch>(StringComparer.Ordinal);
        try
        {
            await AskAsync(toAsk, unmatched, cache, asked, index, now, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (asked.Count > 0)
            {
                Dictionary<string, RememberedSearch> remembered;
                lock (asked)
                {
                    remembered = new(asked, StringComparer.Ordinal);
                }

                foreach (var (key, answer) in remembered)
                {
                    answers[key] = answer;
                }

                // Another list may have remembered searches meanwhile: the file is read again and both are kept.
                lock (_searchCacheGate)
                {
                    var stored = _store.ReadDerived<Dictionary<string, RememberedSearch>>(null, SearchCacheFileName) ?? [];
                    foreach (var (key, answer) in remembered)
                    {
                        stored[key] = answer;
                    }

                    var kept = stored.Where(pair => pair.Value is not null).OrderByDescending(pair => pair.Value.SearchedAtUtc).Take(MaxRememberedSearches);
                    _store.WriteDerived(null, SearchCacheFileName, kept.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
                }
            }
        }

        foreach (var group in unmatched)
        {
            if (!answers.TryGetValue(group.Key, out var answer))
            {
                continue;
            }

            foreach (var match in group)
            {
                match.TmdbSearched = true;
                match.TmdbId = answer.MovieId ?? answer.ShowId;
                if (FindMovie(index, answer.MovieId) is { } movie)
                {
                    match.Found(movie, ListMatchMethod.Tmdb, index);
                }
                else if (FindShow(index, answer.ShowId) is { } show)
                {
                    match.TmdbId = answer.ShowId;
                    match.Found(show, ListMatchMethod.Tmdb, index);
                }
            }
        }

        return answers.Count == unmatched.Count ? ListTmdbState.Done : ListTmdbState.Partial;
    }

    // Stops asking once TMDb has left MaxFailedSearches searches unanswered (refused key, rate limit, open
    // circuit): the rest of the list would only repeat the failure. The entries stay to be searched.
    private async Task AskAsync(
        List<string> keys,
        ILookup<string, ListEntryMatch> unmatched,
        Dictionary<string, RememberedSearch> cache,
        Dictionary<string, RememberedSearch> answers,
        ListLibraryIndex index,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var failed = 0;
        var throttle = _searchThrottle;
        var searches = keys.Select(async key =>
        {
            var entry = unmatched[key].First();
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (Volatile.Read(ref failed) >= MaxFailedSearches)
                {
                    return;
                }

                var answer = await SearchAsync(entry.Title, entry.Year!.Value, cache.GetValueOrDefault(key)?.MovieId, index, now, cancellationToken).ConfigureAwait(false);
                if (answer is null)
                {
                    Interlocked.Increment(ref failed);
                    return;
                }

                lock (answers)
                {
                    answers[key] = answer;
                }
            }
            finally
            {
                throttle.Release();
            }
        }).ToList();
        try
        {
            await Task.WhenAll(searches).ConfigureAwait(false);
        }
        finally
        {
            // Every search has ended before the answers are read, even when one of them threw.
            await Task.WhenAll(searches.Select(search => search.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default))).ConfigureAwait(false);
        }

        if (failed >= MaxFailedSearches)
        {
            _logger.LogWarning("TMDb left {Failed} searches unanswered: the matching stopped asking, the entries left are searched by the next matching.", failed);
        }
    }
    // Null when TMDb did not answer (no key, rate limit, open circuit, timeout): the entry stays to be searched.
    // A movie the library lacks does not end the search: a show of the same name and year may be the one it
    // holds. A movie id already known is not asked again.
    private async Task<RememberedSearch?> SearchAsync(string title, int year, int? knownMovieId, ListLibraryIndex index, DateTime now, CancellationToken cancellationToken)
    {
        var movieId = knownMovieId;
        if (movieId is null)
        {
            var movies = await _tmdb.SearchMovieAsync(title, year, cancellationToken).ConfigureAwait(false);
            if (movies is null)
            {
                return null;
            }

            var (answered, picked) = await PickAsync(movies, title, year, show: false, cancellationToken).ConfigureAwait(false);
            if (!answered)
            {
                return null;
            }

            movieId = picked;
        }

        if (FindMovie(index, movieId) is not null)
        {
            return new RememberedSearch { MovieId = movieId, SearchedAtUtc = now };
        }

        var shows = await _tmdb.SearchShowAsync(title, year, cancellationToken).ConfigureAwait(false);
        if (shows is null)
        {
            return null;
        }

        var (showAnswered, showId) = await PickAsync(shows, title, year, show: true, cancellationToken).ConfigureAwait(false);
        return showAnswered ? new RememberedSearch { MovieId = movieId, ShowId = showId, ShowSearched = true, SearchedAtUtc = now } : null;
    }
    /// <summary>What TMDb answered for a title and a year.</summary>
    internal sealed class RememberedSearch
    {
        /// <summary>Gets or sets the TMDb id of the movie found, or null.</summary>
        public int? MovieId { get; set; }

        /// <summary>Gets or sets the TMDb id of the show found, or null.</summary>
        public int? ShowId { get; set; }

        /// <summary>Gets or sets a value indicating whether TMDb was asked for a show (not needed while the library holds the movie).</summary>
        public bool ShowSearched { get; set; }

        /// <summary>Gets or sets when TMDb answered.</summary>
        public DateTime SearchedAtUtc { get; set; }
    }
}
