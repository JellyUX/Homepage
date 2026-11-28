using System.Text;
using Jellyfin.Data.Events;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.TMDb;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

[Collection(BaseItemStaticCollection.Name)]
public sealed class ListResyncListenerTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-resync-" + Guid.NewGuid());
    private readonly ManualTimeProvider _clock = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<ITaskManager> _tasks = new();
    private readonly Mock<ICollectionManager> _collectionManager = new();
    private readonly List<BaseItem> _items = [];
    private readonly PluginConfiguration _configuration = new();
    private readonly FakeLifetime _lifetime = new();
    private readonly ImportedListStore _store;
    private readonly ListCollectionService _collections;
    private readonly ListMatchingService _matching;
    private readonly SectionResultCache _pages;
    private readonly ConfigurationBackup _backup;
    private readonly ListResyncListener _listener;
    private int _libraryReads;

    public ListResyncListenerTests()
    {
        _store = new ImportedListStore(_dataFolder, new FailingFileSystem(), _clock, NullLogger<ImportedListStore>.Instance);
        _library
            .Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns(() =>
            {
                Interlocked.Increment(ref _libraryReads);
                return [.. _items.Where(i => i is not BoxSet)];
            });
        _library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.FirstOrDefault(i => i.Id == id));
        BaseItem.LibraryManager = _library.Object;
        _collectionManager
            .Setup(c => c.CreateCollectionAsync(It.IsAny<CollectionCreationOptions>()))
            .ReturnsAsync((CollectionCreationOptions options) =>
            {
                var made = new BoxSet { Id = Guid.NewGuid(), Name = options.Name, LinkedChildren = [] };
                _items.Add(made);
                return made;
            });
        _collectionManager
            .Setup(c => c.AddToCollectionAsync(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>()))
            .Returns((Guid id, IEnumerable<Guid> ids) =>
            {
                var collection = (BoxSet)_items.Single(i => i.Id == id);
                collection.LinkedChildren = [.. collection.LinkedChildren, .. ids.Select(i => new LinkedChild { ItemId = i })];
                return Task.CompletedTask;
            });
        var paths = new Mock<IApplicationPaths>();
        paths.Setup(p => p.DataPath).Returns(_dataFolder);
        _collections = new ListCollectionService(_store, _collectionManager.Object, _library.Object, paths.Object, () => _configuration, NullLogger<ListCollectionService>.Instance);
        _matching = new ListMatchingService(_store, _library.Object, new Mock<ITMDbApiClient>().Object, () => _configuration, _clock, NullLogger<ListMatchingService>.Instance, _collections);
        _pages = new SectionResultCache(new SessionCache(_clock), _clock);
        _backup = new ConfigurationBackup(_dataFolder, NullLogger<ConfigurationBackup>.Instance);
        _listener = new ListResyncListener(_library.Object, _tasks.Object, _matching, _collections, _pages, _lifetime, _clock, NullLogger<ListResyncListener>.Instance, _store, _backup);
    }

    public void Dispose()
    {
        _listener.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        _listener.Dispose();
        _matching.WhenIdleForTesting().GetAwaiter().GetResult();
        _matching.Dispose();
        _collections.Dispose();
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public async Task ALibraryScan_MatchesEveryListAgainAtItsEnd_FromOneReadOfTheLibrary()
    {
        var first = Import("Title,Year\r\nHeat,1995\r\n");
        var second = Import("Title,Year\r\nRan,1985\r\n");
        var third = Import("Title,Year\r\nHeat,1995\r\nRan,1985\r\n");
        _matching.Queue(first);
        await _matching.WhenIdleForTesting();
        var readsOfOneMatching = _libraryReads;
        Assert.True(readsOfOneMatching > 0);
        await _listener.StartAsync(CancellationToken.None);
        var scan = Worker(SectionCacheInvalidationListener.LibraryScanTaskKey);

        _tasks.Raise(t => t.TaskExecuting += null, _tasks.Object, new GenericEventArgs<IScheduledTaskWorker>(scan));
        Movie("Heat", 1995);
        Movie("Ran", 1985);
        _library.Raise(l => l.ItemAdded += null, _library.Object, new ItemChangeEventArgs { Item = _items[0] });
        _clock.Advance(LibraryChangeBatcher.MaxDelay);
        await _matching.WhenIdleForTesting();
        Assert.Equal(0, _matching.GetReport(first)!.Found);

        _libraryReads = 0;
        _tasks.Raise(t => t.TaskCompleted += null, _tasks.Object, new TaskCompletionEventArgs(scan, new TaskResult()));
        await _matching.WhenIdleForTesting();

        Assert.Equal([1, 1, 2], new[] { first, second, third }.Select(id => _matching.GetReport(id)!.Found));
        Assert.Equal(readsOfOneMatching, _libraryReads);
    }

    [Fact]
    public async Task AnotherTask_OrATitleThatIsNeitherAMovieNorASeries_MatchesNothing()
    {
        var list = Import("Title,Year\r\nHeat,1995\r\n");
        await _listener.StartAsync(CancellationToken.None);
        var other = Worker("CleanCache");

        _tasks.Raise(t => t.TaskExecuting += null, _tasks.Object, new GenericEventArgs<IScheduledTaskWorker>(other));
        _tasks.Raise(t => t.TaskCompleted += null, _tasks.Object, new TaskCompletionEventArgs(other, new TaskResult()));
        _library.Raise(l => l.ItemUpdated += null, _library.Object, new ItemChangeEventArgs { Item = new Episode() });
        _clock.Advance(LibraryChangeBatcher.MaxDelay);
        await _matching.WhenIdleForTesting();

        Assert.Equal(ListMatchingState.Pending, _matching.GetReport(list)!.State);
    }

    [Fact]
    public async Task ATitleEditedOutsideAScan_MatchesTheListsAgainAfterAQuietPeriod()
    {
        var list = Import("Title,Year,tmdbID\r\nSomething else,1999,603\r\n");
        var movie = Movie("Matrix", 1999);
        await _listener.StartAsync(CancellationToken.None);
        _matching.Queue(list);
        await _matching.WhenIdleForTesting();
        Assert.Equal(0, _matching.GetReport(list)!.Found);

        // The administrator gives the title its TMDb id.
        movie.SetProviderId(MetadataProvider.Tmdb, "603");
        _library.Raise(l => l.ItemUpdated += null, _library.Object, new ItemChangeEventArgs { Item = movie });
        await _matching.WhenIdleForTesting();
        Assert.Equal(0, _matching.GetReport(list)!.Found);

        _clock.Advance(LibraryChangeBatcher.QuietDelay);
        await _matching.WhenIdleForTesting();

        Assert.Equal(1, _matching.GetReport(list)!.Found);
    }

    [Fact]
    public async Task AtServerStart_TheListsAStoppedServerLeftUnmatched_AreMatched_AndOnlyThose()
    {
        Movie("Heat", 1995);
        var done = Import("Title,Year\r\nHeat,1995\r\n");
        _matching.Queue(done);
        await _matching.WhenIdleForTesting();
        var matchedAt = _matching.GetReport(done)!.MatchedAtUtc;
        var pending = Import("Title,Year\r\nHeat,1995\r\nAbsent,2001\r\n");
        _clock.Advance(TimeSpan.FromHours(1));
        await _listener.StartAsync(CancellationToken.None);

        _lifetime.Start();
        await _matching.WhenIdleForTesting();

        Assert.Equal((ListMatchingState.Done, 1), (_matching.GetReport(pending)!.State, _matching.GetReport(pending)!.Found));
        Assert.Equal(matchedAt, _matching.GetReport(done)!.MatchedAtUtc);
    }

    [Fact]
    public async Task ASavedSection_GetsTheCollectionOfItsList_AndAChangedCollectionDropsThePagesOfTheListSections()
    {
        var heat = Movie("Heat", 1995);
        var list = Import("Title,Year\r\nHeat,1995\r\n");
        _matching.Queue(list);
        await _matching.WhenIdleForTesting();
        Assert.Empty(_collections.ItemIdsOf(list));
        await _listener.StartAsync(CancellationToken.None);
        var user = Guid.NewGuid();
        var section = new SectionId(user, ImportedListWidget.TypeName, list.ToString(), null);
        var other = new SectionId(user, "jux.test.movies", null, null);
        _pages.Set(section, 0, 20, WidgetResult.Empty, _pages.StampOf(user), TimeSpan.FromHours(1), [SectionSources.Movies, SectionSources.Lists]);
        _pages.Set(other, 0, 20, WidgetResult.Empty, _pages.StampOf(user), TimeSpan.FromHours(1), [SectionSources.Movies]);

        // The administrator saves a section for the list.
        _configuration.Widgets =
        [
            new WidgetConfig
            {
                WidgetType = ImportedListWidget.TypeName,
                ExtraParams = [new WidgetExtraParam { Key = WidgetConfig.ValueParam, Value = list.ToString() }]
            }
        ];
        await _listener.SyncAttachedAsync();

        Assert.Equal([heat.Id], _collections.ItemIdsOf(list));
        Assert.False(_pages.TryGet(section, 0, 20, out _, out _));
        Assert.True(_pages.TryGet(other, 0, 20, out _, out _));
    }

    // LIST-04: the files of a deleted list are erased a day later, never before, and never a collection.
    [Fact]
    public async Task TheFilesOfADeletedList_AreErasedADayAfterItsDeletion_AndNotAnHourBefore()
    {
        Movie("Heat", 1995);
        var kept = Import("Title,Year\r\nHeat,1995\r\n");
        var deleted = Import("Title,Year\r\nHeat,1995\r\n");
        Attach(kept, deleted);
        _matching.QueueAll();
        await _matching.WhenIdleForTesting();
        var collections = _items.OfType<BoxSet>().Count();
        Attach(kept);
        Assert.True(_store.MarkDeleted(deleted));
        await _listener.StartAsync(CancellationToken.None);
        _lifetime.Start();

        _clock.Advance(ListResyncListener.DeletedListLifetime - TimeSpan.FromHours(1));
        Assert.NotNull(_store.ReadSource(deleted));

        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Null(_store.ReadSource(deleted));
        Assert.False(Directory.Exists(Path.Combine(_dataFolder, "lists", deleted.ToString("N"))));
        Assert.NotNull(_store.ReadSource(kept));
        Assert.Equal(2, collections);
        Assert.Equal(collections, _items.OfType<BoxSet>().Count());
    }

    [Fact]
    public async Task AListNoSectionShows_IsMarkedADayAfterItsFileWasSent_ThenErasedADayLater_UnlessASectionTakesItBack()
    {
        var orphan = Import("Title,Year\r\nHeat,1995\r\n");
        var rescued = Import("Title,Year\r\nRan,1985\r\n");
        await _listener.StartAsync(CancellationToken.None);
        _lifetime.Start();
        Assert.False(_store.IsDeleted(orphan));

        _clock.Advance(ListResyncListener.DeletedListLifetime);
        Assert.True(_store.IsDeleted(orphan));
        Assert.True(_store.IsDeleted(rescued));
        Assert.NotNull(_store.ReadSource(orphan));

        // The administrator saves a section for one of the two lists.
        Attach(rescued);
        await _listener.SyncAttachedAsync();
        _clock.Advance(ListResyncListener.DeletedListLifetime);

        Assert.Null(_store.ReadSource(orphan));
        Assert.False(_store.IsDeleted(rescued));
        Assert.NotNull(_store.ReadSource(rescued));
    }

    [Fact]
    public async Task WhileABlankConfigurationWaitsForItsCopyToBeRestored_NoListIsMarked()
    {
        var list = Import("Title,Year\r\nHeat,1995\r\n");
        Assert.True(_backup.Save(new PluginConfiguration()));
        Assert.True(_backup.MarkResetIfBackupExists());
        await _listener.StartAsync(CancellationToken.None);
        _lifetime.Start();

        _clock.Advance(ListResyncListener.DeletedListLifetime + ListResyncListener.DeletedListLifetime);

        Assert.False(_store.IsDeleted(list));
        Assert.NotNull(_store.ReadSource(list));
    }

    // Found in review: only a matching unmarked a list, so a configuration put back by file left its lists
    // marked and the purge erased them a day later.
    [Fact]
    public async Task AMarkedListASectionShowsAgain_IsUnmarkedByThePurge_NeverErased()
    {
        var list = Import("Title,Year\r\nHeat,1995\r\n");
        Assert.True(_store.MarkDeleted(list));
        Attach(list);
        await _listener.StartAsync(CancellationToken.None);
        _lifetime.Start();

        _clock.Advance(ListResyncListener.DeletedListLifetime + ListResyncListener.DeletedListLifetime);

        Assert.False(_store.IsDeleted(list));
        Assert.NotNull(_store.ReadSource(list));
    }

    private void Attach(params Guid[] lists) =>
        _configuration.Widgets =
        [
            .. lists.Select(list => new WidgetConfig
            {
                WidgetType = ImportedListWidget.TypeName,
                ExtraParams = [new WidgetExtraParam { Key = WidgetConfig.ValueParam, Value = list.ToString() }]
            })
        ];

    private static IScheduledTaskWorker Worker(string key)
    {
        var task = new Mock<IScheduledTask>();
        task.SetupGet(t => t.Key).Returns(key);
        var worker = new Mock<IScheduledTaskWorker>();
        worker.SetupGet(w => w.ScheduledTask).Returns(task.Object);
        return worker.Object;
    }

    private Guid Import(string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        return _store.Create("Test", bytes, ListCsvReader.Read(bytes).Document!)!.Id;
    }

    private Movie Movie(string name, int year)
    {
        var movie = new Movie { Id = Guid.NewGuid(), Name = name, ProductionYear = year };
        _items.Add(movie);
        return movie;
    }
}
