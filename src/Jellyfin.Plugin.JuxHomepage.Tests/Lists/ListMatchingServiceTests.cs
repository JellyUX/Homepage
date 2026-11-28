using System.Text;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.TMDb;
using Jellyfin.Plugin.JuxHomepage.TMDb.Models;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

public sealed class ListMatchingServiceTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-match-" + Guid.NewGuid());
    private readonly ManualTimeProvider _clock = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<ITMDbApiClient> _tmdb = new();
    private readonly List<BaseItem> _items = [];
    private readonly ImportedListStore _store;
    private readonly ListMatchingService _service;
    private string? _tmdbKey = "key";

    public ListMatchingServiceTests()
    {
        _store = new ImportedListStore(_dataFolder, new FailingFileSystem(), _clock, NullLogger<ImportedListStore>.Instance);
        _library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns(() => [.. _items]);
        _library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.FirstOrDefault(i => i.Id == id));
        _tmdb.Setup(t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _tmdb.Setup(t => t.SearchShowAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _service = new ListMatchingService(
            _store,
            _library.Object,
            _tmdb.Object,
            () => new PluginConfiguration { ApiKeys = new ApiKeysConfig { TMDb = _tmdbKey } },
            _clock,
            NullLogger<ListMatchingService>.Instance);
    }

    public void Dispose()
    {
        _service.WhenIdleForTesting().GetAwaiter().GetResult();
        _service.Dispose();
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public async Task Report_CountsEachKindOfMatch_AndListsWhatAnAdministratorMustLookAt()
    {
        var heat = Movie("Heat", 1995);
        var byId = Movie("Matrix", 1999, tmdb: "603");
        var parasite = Movie("Parasite", 2019);
        Movie("Crash", 2004, tmdb: "1");
        Movie("Crash", 2004, tmdb: "2");
        var id = Import("Title,Year,tmdbID\r\nHeat,1995,\r\nThe Matrix,1999,603\r\nParasite,2020,\r\nCrash,2004,\r\nUnknown film,2001,\r\nNo year,,\r\n");

        var before = _service.GetReport(id)!;
        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.Equal(ListMatchingState.Pending, before.State);
        Assert.Equal(ListMatchingState.Done, report.State);
        Assert.Equal((6, 3, 1, 1, 0), (report.Total, report.Found, report.FoundById, report.FoundByTitle, report.FoundByCorrection));
        Assert.Equal(5, report.LibraryItemCount);
        Assert.Equal(parasite.Id, Assert.Single(report.MatchedByYearTolerance).ItemId);
        Assert.Equal(2, Assert.Single(report.Ambiguous).Candidates.Count);
        Assert.Equal(["Unknown film", "No year"], report.NotFound.Select(e => e.Title));
        Assert.Empty(report.MatchedByTmdb);
        Assert.Equal((ListTmdbState.Done, 0), (report.TmdbState, report.TmdbUnsearched));
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, report.MatchedAtUtc);
        Assert.Equal(heat.Id, _store.ReadDerived<ListMatches>(id, ListMatchingService.MatchesFileName)!.Entries[0].ItemId);
        Assert.Null(_service.GetReport(Guid.NewGuid()));
    }

    [Fact]
    public async Task Match_AnEntryTheLibraryNamesOtherwise_IsFoundThroughTheIdTmdbGivesForItsTitleAndYear()
    {
        var film = Movie("Un simple accident", 2025, tmdb: "1160956");
        _tmdb.Setup(t => t.SearchMovieAsync("It Was Just an Accident", 2025, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(7, "1987-01-01"), Result(1160956, "2025-10-01")]);
        var id = Import("Title,Year\r\nIt Was Just an Accident,2025\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        var match = Assert.Single(report.MatchedByTmdb);
        Assert.Equal((film.Id, "Un simple accident", 1160956, true), (match.ItemId, match.ItemName, match.TmdbId, match.TmdbSearched));
        Assert.Equal(1, report.Found);
        _tmdb.Verify(t => t.SearchShowAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Match_WhenNoMovieAnswers_SearchesAShow_AndAcceptsAYearOneOff()
    {
        var series = Series("Tchernobyl", 2019, tmdb: "87108");
        _tmdb.Setup(t => t.SearchShowAsync("Chernobyl miniseries", 2020, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(87108, firstAirDate: "2019-05-06")]);
        var id = Import("Title,Year\r\nChernobyl miniseries,2020\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();

        Assert.Equal(series.Id, Assert.Single(_service.GetReport(id)!.MatchedByTmdb).ItemId);
    }

    [Fact]
    public async Task Match_AMovieOfTheSameNameTheLibraryLacks_DoesNotHideTheShowItHolds()
    {
        var series = Series("Tchernobyl", 2019, tmdb: "87108");
        _tmdb.Setup(t => t.SearchMovieAsync("Chernobyl", 2019, It.IsAny<CancellationToken>())).ReturnsAsync([Result(608558, "2019-04-01")]);
        _tmdb.Setup(t => t.SearchShowAsync("Chernobyl", 2019, It.IsAny<CancellationToken>())).ReturnsAsync([Result(87108, firstAirDate: "2019-05-06")]);
        var id = Import("Title,Year\r\nChernobyl,2019\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var first = Assert.Single(_service.GetReport(id)!.MatchedByTmdb);
        _service.Queue(id);
        await _service.WhenIdleForTesting();

        Assert.Equal((series.Id, 87108), (first.ItemId, first.TmdbId));
        Assert.Equal(series.Id, Assert.Single(_service.GetReport(id)!.MatchedByTmdb).ItemId);
        _tmdb.Verify(t => t.SearchMovieAsync("Chernobyl", 2019, It.IsAny<CancellationToken>()), Times.Once);
        _tmdb.Verify(t => t.SearchShowAsync("Chernobyl", 2019, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_AMovieThatLeftTheLibrary_IsSearchedAsAShowByTheNextMatching()
    {
        var film = Movie("Titre local", 2019, tmdb: "608558");
        _tmdb.Setup(t => t.SearchMovieAsync("Chernobyl", 2019, It.IsAny<CancellationToken>())).ReturnsAsync([Result(608558, "2019-04-01")]);
        var id = Import("Title,Year\r\nChernobyl,2019\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var held = Assert.Single(_service.GetReport(id)!.MatchedByTmdb).ItemId;
        _items.Remove(film);
        _service.Queue(id);
        await _service.WhenIdleForTesting();

        Assert.Equal(film.Id, held);
        Assert.Equal(608558, Assert.Single(_service.GetReport(id)!.NotFound).TmdbId);
        _tmdb.Verify(t => t.SearchShowAsync("Chernobyl", 2019, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_ATitleTmdbKnowsAndTheLibraryLacks_StaysNotFoundWithItsTmdbId()
    {
        _tmdb.Setup(t => t.SearchMovieAsync("Absent", 2010, It.IsAny<CancellationToken>())).ReturnsAsync([Result(42, "2010-03-03")]);
        var id = Import("Title,Year\r\nAbsent,2010\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();

        var missing = Assert.Single(_service.GetReport(id)!.NotFound);
        Assert.Equal((42, true), (missing.TmdbId, missing.TmdbSearched));
    }

    [Fact]
    public async Task Match_WithoutATmdbKey_SearchesNothingAndSaysSo()
    {
        _tmdbKey = null;
        var id = Import("Title,Year\r\nAbsent,2010\r\nOther,2011\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.Equal((ListTmdbState.NoKey, 2), (report.TmdbState, report.TmdbUnsearched));
        _tmdb.Verify(t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Match_ASearchTmdbDidNotAnswer_IsAskedAgainByTheNextMatching_AnAnsweredOneIsNot()
    {
        var film = Movie("Titre local", 2012, tmdb: "9");
        _tmdb.Setup(t => t.SearchMovieAsync("Failing", 2012, It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<TMDbTitleSearchResult>?)null);
        var id = Import("Title,Year\r\nFailing,2012\r\nAnswered,2013\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var partial = _service.GetReport(id)!;
        _tmdb.Setup(t => t.SearchMovieAsync("Failing", 2012, It.IsAny<CancellationToken>())).ReturnsAsync([Result(9, "2012-06-06")]);
        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var done = _service.GetReport(id)!;

        Assert.Equal((ListTmdbState.Partial, 1), (partial.TmdbState, partial.TmdbUnsearched));
        Assert.Equal((ListTmdbState.Done, 0), (done.TmdbState, done.TmdbUnsearched));
        Assert.Equal(film.Id, Assert.Single(done.MatchedByTmdb).ItemId);
        _tmdb.Verify(t => t.SearchMovieAsync("Failing", 2012, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _tmdb.Verify(t => t.SearchMovieAsync("Answered", 2013, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_ASearchThatFoundNothing_IsBelievedSevenDays_OneThatFoundAnIdForGood()
    {
        _tmdb.Setup(t => t.SearchMovieAsync("Known", 2010, It.IsAny<CancellationToken>())).ReturnsAsync([Result(42, "2010-03-03")]);
        var id = Import("Title,Year\r\nKnown,2010\r\nNowhere,2011\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        _clock.Advance(ListMatchingService.EmptySearchLifetime - TimeSpan.FromMinutes(1));
        _service.Queue(id);
        await _service.WhenIdleForTesting();
        _tmdb.Verify(t => t.SearchMovieAsync("Nowhere", 2011, It.IsAny<CancellationToken>()), Times.Once);

        _clock.Advance(TimeSpan.FromMinutes(2));
        _service.Queue(id);
        await _service.WhenIdleForTesting();

        _tmdb.Verify(t => t.SearchMovieAsync("Nowhere", 2011, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _tmdb.Verify(t => t.SearchMovieAsync("Known", 2010, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_NeverRunsMoreThanFourTmdbSearchesAtOnce()
    {
        var release = new TaskCompletionSource<IReadOnlyList<TMDbTitleSearchResult>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var started = new SemaphoreSlim(0);
        var inFlight = 0;
        var mostInFlight = 0;
        _tmdb.Setup(t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(async () =>
            {
                var now = Interlocked.Increment(ref inFlight);
                InterlockedMax(ref mostInFlight, now);
                started.Release();
                var answer = await release.Task;
                Interlocked.Decrement(ref inFlight);
                return answer;
            });
        var id = Import("Title,Year\r\n" + string.Concat(Enumerable.Range(0, 9).Select(i => $"Film {i},2000\r\n")));

        _service.Queue(id);
        try
        {
            for (var i = 0; i < ListMatchingService.MaxParallelSearches; i++)
            {
                Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(30)));
            }

            Assert.Equal(ListMatchingService.MaxParallelSearches, Volatile.Read(ref inFlight));
            Assert.Equal(ListMatchingState.Running, _service.GetReport(id)!.State);
        }
        finally
        {
            release.SetResult([]);
        }

        await _service.WhenIdleForTesting();

        Assert.Equal(ListMatchingService.MaxParallelSearches, mostInFlight);
        Assert.Equal(9, _service.GetReport(id)!.NotFound.Count);
    }

    [Fact]
    public async Task Match_WhenTmdbStopsAnswering_StopsAskingForTheRestOfTheList()
    {
        _tmdb.Setup(t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<TMDbTitleSearchResult>?)null);
        var id = Import("Title,Year\r\n" + string.Concat(Enumerable.Range(0, 40).Select(i => $"Film {i},2000\r\n")));

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.Equal((ListTmdbState.Partial, 40), (report.TmdbState, report.TmdbUnsearched));
        _tmdb.Verify(
            t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
            Times.AtMost(ListMatchingService.MaxFailedSearches + ListMatchingService.MaxParallelSearches));
    }

    [Fact]
    public async Task Match_WhenASearchThrows_KeepsTheAnswersAlreadyGiven()
    {
        _tmdb.Setup(t => t.SearchMovieAsync("Boom", 2001, It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("unexpected"));
        var id = Import("Title,Year\r\nAnswered,2000\r\nBoom,2001\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        _service.Queue(id);
        await _service.WhenIdleForTesting();

        _tmdb.Verify(t => t.SearchMovieAsync("Answered", 2000, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_ARememberedSearchFileWithAnEmptyValue_IsAskedAgain()
    {
        var id = Import("Title,Year\r\nAbsent,2010\r\n");
        File.WriteAllText(Path.Combine(_dataFolder, "lists", ListMatchingService.SearchCacheFileName), "{\"absent|2010\":null}");

        _service.Queue(id);
        await _service.WhenIdleForTesting();

        Assert.Equal(ListMatchingState.Done, _service.GetReport(id)!.State);
        _tmdb.Verify(t => t.SearchMovieAsync("Absent", 2010, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Match_ASourceThatIsNotTheOneTheListDescribes_IsNeverReportedDone()
    {
        var id = Import("Title,Year\r\nHeat,1995\r\n");
        File.WriteAllText(Path.Combine(_dataFolder, "lists", id.ToString("N"), ImportedListStore.SourceFileName), "Title,Year\r\nOther,2001\r\nMore,2002\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();

        Assert.Equal(ListMatchingState.Pending, _service.GetReport(id)!.State);
    }

    [Fact]
    public async Task Dispose_DuringAMatching_EndsItWithoutAnError_AndLaterRequestsAreIgnored()
    {
        var release = new TaskCompletionSource<IReadOnlyList<TMDbTitleSearchResult>?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var started = new SemaphoreSlim(0);
        var tmdb = new Mock<ITMDbApiClient>();
        tmdb.Setup(t => t.SearchMovieAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                started.Release();
                return release.Task;
            });
        var service = new ListMatchingService(
            _store,
            _library.Object,
            tmdb.Object,
            () => new PluginConfiguration { ApiKeys = new ApiKeysConfig { TMDb = "key" } },
            _clock,
            NullLogger<ListMatchingService>.Instance);
        var id = Import("Title,Year\r\nAbsent,2010\r\n");

        service.Queue(id);
        Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(30)));
        service.Dispose();
        release.SetResult([]);
        await service.WhenIdleForTesting();
        service.Queue(id);
        service.Dispose();

        await service.WhenIdleForTesting();
        Assert.NotEqual(ListMatchingState.Running, service.GetReport(id)!.State);
    }

    [Fact]
    public async Task SetCorrection_SurvivesANewFileOfTheList_InAnotherOrder()
    {
        Movie("Heat", 1995);
        var longCut = Movie("Heat (version longue)", 1996);
        var id = Import("Position,Name,Year,URL\r\n1,Heat,1995,https://boxd.it/aaaa\r\n2,Unknown,2001,https://boxd.it/bbbb\r\n");
        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var key = _service.GetReport(id)!.NotFound.Single().Key.Replace("bbbb", "aaaa", StringComparison.Ordinal);

        var saved = _service.SetCorrection(id, new ListCorrectionRequest { Key = key, ItemId = longCut.Id });
        await _service.WhenIdleForTesting();
        var corrected = _service.GetReport(id)!;
        var newer = "Position,Name,Year,URL\r\n1,Unknown,2001,https://boxd.it/bbbb\r\n2,Added,2002,https://boxd.it/cccc\r\n3,Heat (4K),1995,https://boxd.it/aaaa\r\n";
        _store.ReplaceSource(id, Encoding.UTF8.GetBytes(newer), ListCsvReader.Read(Encoding.UTF8.GetBytes(newer)).Document!);
        var stale = _service.GetReport(id)!;
        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var replaced = _service.GetReport(id)!;

        Assert.Equal(ListCorrectionOutcome.Saved, saved);
        Assert.Equal((1, 1), (corrected.Found, corrected.FoundByCorrection));
        Assert.Equal(ListMatchingState.Pending, stale.State);
        Assert.Equal((3, 1, 1), (replaced.Total, replaced.Found, replaced.FoundByCorrection));
        var pinned = _store.ReadDerived<ListMatches>(id, ListMatchingService.MatchesFileName)!.Entries.Single(e => e.Method == ListMatchMethod.Manual);
        Assert.Equal((3, longCut.Id), (pinned.Position, pinned.ItemId));
    }

    [Fact]
    public async Task SetCorrection_CanForbidAMatch_ThenBeRemoved()
    {
        var heat = Movie("Heat", 1995);
        var id = Import("Title,Year\r\nHeat,1995\r\n");
        const string Key = "t:heat|1995";

        var forbidden = _service.SetCorrection(id, new ListCorrectionRequest { Key = Key, NoMatch = true });
        await _service.WhenIdleForTesting();
        var without = _service.GetReport(id)!;
        var removed = _service.SetCorrection(id, new ListCorrectionRequest { Key = Key });
        await _service.WhenIdleForTesting();
        var back = _service.GetReport(id)!;

        Assert.Equal((ListCorrectionOutcome.Saved, ListCorrectionOutcome.Saved), (forbidden, removed));
        Assert.Equal((0, ListMatchMethod.Manual), (without.Found, Assert.Single(without.NotFound).Method));
        Assert.Equal(0, without.TmdbUnsearched);
        Assert.Equal((1, 1), (back.Found, back.FoundByTitle));
        Assert.Empty(_store.ReadCorrections(id).Value!);
        Assert.Equal(heat.Id, _store.ReadDerived<ListMatches>(id, ListMatchingService.MatchesFileName)!.Entries[0].ItemId);
    }

    [Fact]
    public async Task SetCorrection_ToAnAlternateVersion_PinsItsPrimaryVersion()
    {
        var primary = Movie("Heat", 1995);
        var alternate = new Movie { Id = Guid.NewGuid(), Name = "Heat - 4K", ProductionYear = 1995, PrimaryVersionId = primary.Id };
        _items.Add(alternate);
        var id = Import("Title,Year\r\nUnknown,2001\r\n");

        var saved = _service.SetCorrection(id, new ListCorrectionRequest { Key = "t:unknown|2001", ItemId = alternate.Id });
        await _service.WhenIdleForTesting();
        var match = _store.ReadDerived<ListMatches>(id, ListMatchingService.MatchesFileName)!.Entries[0];

        Assert.Equal(ListCorrectionOutcome.Saved, saved);
        Assert.Equal((ListMatchMethod.Manual, primary.Id, false), (match.Method, match.ItemId, match.CorrectionTargetMissing));
        Assert.Equal(ListCorrectionOutcome.UnknownItem, _service.SetCorrection(id, new ListCorrectionRequest { Key = "t:unknown|2001", ItemId = Guid.Empty }));
    }

    [Fact]
    public void SetCorrection_RefusesWhatItCannotAttach()
    {
        var heat = Movie("Heat", 1995);
        var episode = new Episode { Id = Guid.NewGuid(), Name = "Pilot" };
        _items.Add(episode);
        var id = Import("Title,Year\r\nHeat,1995\r\n");
        const string Key = "t:heat|1995";

        Assert.Equal(ListCorrectionOutcome.UnknownList, _service.SetCorrection(Guid.NewGuid(), new ListCorrectionRequest { Key = Key, ItemId = heat.Id }));
        Assert.Equal(ListCorrectionOutcome.UnknownEntry, _service.SetCorrection(id, new ListCorrectionRequest { Key = "t:other|1995", ItemId = heat.Id }));
        Assert.Equal(ListCorrectionOutcome.UnknownEntry, _service.SetCorrection(id, new ListCorrectionRequest { ItemId = heat.Id }));
        Assert.Equal(ListCorrectionOutcome.UnknownItem, _service.SetCorrection(id, new ListCorrectionRequest { Key = Key, ItemId = Guid.NewGuid() }));
        Assert.Equal(ListCorrectionOutcome.UnknownItem, _service.SetCorrection(id, new ListCorrectionRequest { Key = Key, ItemId = episode.Id }));

        var folder = Path.Combine(_dataFolder, "lists", id.ToString("N"));
        File.WriteAllText(Path.Combine(folder, ImportedListStore.CorrectionsFileName), "{");
        Assert.Equal(ListCorrectionOutcome.Damaged, _service.SetCorrection(id, new ListCorrectionRequest { Key = Key, ItemId = heat.Id }));
    }

    [Fact]
    public async Task Match_WithCorrectionsThatCannotBeRead_MatchesWithoutThemAndSaysSo()
    {
        var heat = Movie("Heat", 1995);
        var id = Import("Title,Year\r\nHeat,1995\r\n");
        File.WriteAllText(Path.Combine(_dataFolder, "lists", id.ToString("N"), ImportedListStore.CorrectionsFileName), "{");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.True(report.CorrectionsDamaged);
        Assert.Equal(1, report.FoundByTitle);
        Assert.Equal(heat.Id, _store.ReadDerived<ListMatches>(id, ListMatchingService.MatchesFileName)!.Entries[0].ItemId);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        do
        {
            seen = Volatile.Read(ref target);
        }
        while (value > seen && Interlocked.CompareExchange(ref target, value, seen) != seen);
    }

    // Seen on the 43 real lists: "The Return" (2003) was answered by "The Lord of the Rings: The Return of the
    // King", which the library held; "Glass Onion" is right although TMDb titles it with its subtitle.
    [Fact]
    public async Task Match_ATmdbResultUnderAnotherTitle_IsKeptOnlyWhenOneOfItsAlternativeTitlesIsThatOfTheEntry()
    {
        Movie("Le Seigneur des anneaux : Le Retour du roi", 2003, tmdb: "122");
        var onion = Movie("Glass Onion : Une histoire à couteaux tirés", 2022, tmdb: "661374");
        var parrain = Movie("Le Parrain", 1972, tmdb: "238");
        _tmdb.Setup(t => t.SearchMovieAsync("The Return", 2003, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(122, "2003-12-17", title: "The Lord of the Rings: The Return of the King", original: "The Lord of the Rings: The Return of the King")]);
        _tmdb.Setup(t => t.SearchMovieAsync("Glass Onion", 2022, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(661374, "2022-11-23", title: "Glass Onion: A Knives Out Mystery", original: "Glass Onion: A Knives Out Mystery")]);
        _tmdb.Setup(t => t.SearchMovieAsync("The Godfather", 1972, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(238, "1972-03-14", title: "Il Padrino", original: "THE GODFATHER!")]);
        _tmdb.Setup(t => t.GetAlternativeTitlesAsync(false, 122, It.IsAny<CancellationToken>())).ReturnsAsync(["LOTR 3", "The Return of the King"]);
        _tmdb.Setup(t => t.GetAlternativeTitlesAsync(false, 661374, It.IsAny<CancellationToken>())).ReturnsAsync(["Knives Out 2", "Glass Onion"]);
        var id = Import("Title,Year\r\nThe Return,2003\r\nGlass Onion,2022\r\nThe Godfather,1972\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.Equal(new[] { onion.Id, parrain.Id }.Order(), report.MatchedByTmdb.Select(m => m.ItemId!.Value).Order());
        var refused = Assert.Single(report.NotFound);
        Assert.Equal(("The Return", true), (refused.Title, refused.TmdbSearched));
        Assert.Equal(ListTmdbState.Done, report.TmdbState);
        _tmdb.Verify(t => t.GetAlternativeTitlesAsync(false, 238, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Match_WhenTmdbDoesNotAnswerForTheAlternativeTitles_TheEntryStaysToBeSearched()
    {
        Movie("Glass Onion : Une histoire à couteaux tirés", 2022, tmdb: "661374");
        _tmdb.Setup(t => t.SearchMovieAsync("Glass Onion", 2022, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Result(661374, "2022-11-23", title: "Glass Onion: A Knives Out Mystery")]);
        _tmdb.Setup(t => t.GetAlternativeTitlesAsync(false, 661374, It.IsAny<CancellationToken>())).ReturnsAsync((IReadOnlyList<string>?)null);
        var id = Import("Title,Year\r\nGlass Onion,2022\r\n");

        _service.Queue(id);
        await _service.WhenIdleForTesting();
        var report = _service.GetReport(id)!;

        Assert.Empty(report.MatchedByTmdb);
        Assert.False(Assert.Single(report.NotFound).TmdbSearched);
    }

    private static TMDbTitleSearchResult Result(int id, string? releaseDate = null, string? firstAirDate = null, string? title = null, string? original = null) =>
        new() { Id = id, ReleaseDate = releaseDate, FirstAired = firstAirDate, MovieTitle = title, OriginalMovieTitle = original };

    private Guid Import(string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        return _store.Create("Test", bytes, ListCsvReader.Read(bytes).Document!)!.Id;
    }

    private Movie Movie(string name, int year, string? tmdb = null)
    {
        var movie = new Movie { Id = Guid.NewGuid(), Name = name, ProductionYear = year };
        if (tmdb is not null)
        {
            movie.SetProviderId(MetadataProvider.Tmdb, tmdb);
        }

        _items.Add(movie);
        return movie;
    }

    private Series Series(string name, int year, string? tmdb = null)
    {
        var series = new Series { Id = Guid.NewGuid(), Name = name, ProductionYear = year };
        if (tmdb is not null)
        {
            series.SetProviderId(MetadataProvider.Tmdb, tmdb);
        }

        _items.Add(series);
        return series;
    }
}
