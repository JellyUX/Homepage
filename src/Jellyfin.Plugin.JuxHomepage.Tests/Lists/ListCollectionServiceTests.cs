using System.Text;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Controllers;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.TMDb;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

[Collection(BaseItemStaticCollection.Name)]
public sealed class ListCollectionServiceTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-collection-" + Guid.NewGuid());
    private readonly ManualTimeProvider _clock = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<ICollectionManager> _collectionManager = new();
    private readonly Mock<IApplicationPaths> _paths = new();
    private readonly List<BaseItem> _items = [];
    private readonly List<string> _calls = [];
    private readonly List<Guid> _changed = [];
    private readonly PluginConfiguration _configuration = new();
    private readonly ImportedListStore _store;
    private readonly ListCollectionService _service;

    public ListCollectionServiceTests()
    {
        _store = new ImportedListStore(_dataFolder, new FailingFileSystem(), _clock, NullLogger<ImportedListStore>.Instance);
        _paths.Setup(p => p.DataPath).Returns(_dataFolder);
        _library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns(() => [.. _items.Where(i => i is not BoxSet)]);
        _library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.FirstOrDefault(i => i.Id == id));
        _library
            .Setup(l => l.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>(), It.IsAny<bool>()))
            .Callback((BaseItem item, DeleteOptions options, bool _) =>
            {
                _calls.Add($"delete {item.GetType().Name} files={options.DeleteFileLocation}");
                _items.Remove(item);
            });
        BaseItem.LibraryManager = _library.Object;
        _collectionManager
            .Setup(c => c.CreateCollectionAsync(It.IsAny<CollectionCreationOptions>()))
            .ReturnsAsync((CollectionCreationOptions options) =>
            {
                var made = new BoxSet
                {
                    Id = Guid.NewGuid(),
                    Name = options.Name,
                    Path = Path.Combine(_dataFolder, "collections", options.Name + " [boxset]"),
                    DisplayOrder = "PremiereDate",
                    LinkedChildren = []
                };
                _items.Add(made);
                _calls.Add("create " + options.Name);
                return made;
            });
        _collectionManager
            .Setup(c => c.AddToCollectionAsync(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>()))
            .Returns((Guid id, IEnumerable<Guid> ids) =>
            {
                var collection = (BoxSet)_items.Single(i => i.Id == id);
                var added = ids.ToList();
                collection.LinkedChildren = [.. collection.LinkedChildren, .. added.Select(i => new LinkedChild { ItemId = i })];
                _calls.Add("add " + Names(added));
                return Task.CompletedTask;
            });
        _collectionManager
            .Setup(c => c.RemoveFromCollectionAsync(It.IsAny<Guid>(), It.IsAny<IEnumerable<Guid>>()))
            .Returns((Guid id, IEnumerable<Guid> ids) =>
            {
                var collection = (BoxSet)_items.Single(i => i.Id == id);
                var removed = ids.ToList();
                collection.LinkedChildren = [.. collection.LinkedChildren.Where(c => !removed.Contains(c.ItemId!.Value))];
                _calls.Add("remove " + Names(removed));
                return Task.CompletedTask;
            });
        _service = new ListCollectionService(
            _store,
            _collectionManager.Object,
            _library.Object,
            _paths.Object,
            () => _configuration,
            NullLogger<ListCollectionService>.Instance);
        _service.CollectionChanged += _changed.Add;
    }

    public void Dispose()
    {
        _service.Dispose();
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public async Task Sync_AListASectionShows_MakesItsCollectionInListOrder_AndInTheDisplayOrderThatKeepsIt()
    {
        var c = Movie("C");
        var a = Movie("A");
        var b = Movie("B");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, c, a, b);

        await _service.SyncAsync(list, CancellationToken.None);

        var collection = Assert.Single(_items.OfType<BoxSet>());
        Assert.Equal("Ranking", collection.Name);
        Assert.Equal(ListCollectionService.ListDisplayOrder, collection.DisplayOrder);
        Assert.Equal("Default", collection.DisplayOrder);
        Assert.Equal(["create Ranking", "add C,A,B"], _calls);
        Assert.Equal([c.Id, a.Id, b.Id], _service.ItemIdsOf(list));
        Assert.Equal(collection.Id, _store.Read(list).Value!.CollectionId);
        Assert.Equal([list], _changed);
        _library.Verify(l => l.UpdateItemAsync(collection, It.IsAny<BaseItem>(), ItemUpdateType.MetadataEdit, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Sync_ATitleEnteringTheMiddleOfTheList_RebuildsTheCollectionFromThatPositionOn()
    {
        var a = Movie("A");
        var b = Movie("B");
        var c = Movie("C");
        var d = Movie("D");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a, b, d);
        await _service.SyncAsync(list, CancellationToken.None);
        _calls.Clear();

        Matched(list, a, b, c, d);
        await _service.SyncAsync(list, CancellationToken.None);

        Assert.Equal(["remove D", "add C,D"], _calls);
        Assert.Equal([a.Id, b.Id, c.Id, d.Id], _service.ItemIdsOf(list));
    }

    [Fact]
    public async Task Sync_ATitleLeavingTheListOrTheLibrary_IsTakenOutOfTheCollection()
    {
        var a = Movie("A");
        var b = Movie("B");
        var c = Movie("C");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a, b, c);
        await _service.SyncAsync(list, CancellationToken.None);
        _calls.Clear();

        // B is still in the stored matching, but the library no longer holds it.
        _items.Remove(b);
        await _service.SyncAsync(list, CancellationToken.None);

        Assert.Equal(["remove B,C", "add C"], _calls);
        Assert.Equal([a.Id, c.Id], _service.ItemIdsOf(list));
    }

    [Fact]
    public async Task Sync_WhenNothingChanged_WritesNothingAndRaisesNoChange()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        _calls.Clear();
        _changed.Clear();

        await _service.SyncAsync(list, CancellationToken.None);

        Assert.Empty(_calls);
        Assert.Empty(_changed);
    }

    [Fact]
    public async Task Sync_AListNoSectionShows_OrWithoutAnyMatch_MakesNoCollection()
    {
        var a = Movie("A");
        var unattached = Import("Unattached");
        Matched(unattached, a);
        var empty = Import("Empty");
        Attach(empty);
        Matched(empty);

        await _service.SyncAsync(unattached, CancellationToken.None);
        await _service.SyncAsync(empty, CancellationToken.None);
        await _service.SyncAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Empty(_calls);
        Assert.Empty(_service.ItemIdsOf(unattached));
    }

    [Fact]
    public async Task Sync_ACollectionChangedByHand_IsBroughtBackToTheList()
    {
        var a = Movie("A");
        var b = Movie("B");
        var stray = Movie("Stray");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a, b);
        await _service.SyncAsync(list, CancellationToken.None);
        var collection = _items.OfType<BoxSet>().Single();
        collection.DisplayOrder = "SortName";
        collection.LinkedChildren = [.. collection.LinkedChildren, new LinkedChild { ItemId = stray.Id }];
        _calls.Clear();

        await _service.SyncAsync(list, CancellationToken.None);

        Assert.Equal("Default", collection.DisplayOrder);
        Assert.Equal(["remove Stray"], _calls);
        Assert.Equal([a.Id, b.Id], _service.ItemIdsOf(list));
    }

    [Fact]
    public async Task Sync_ACollectionDeletedInJellyfin_IsMadeAgain()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        var first = _items.OfType<BoxSet>().Single();
        _items.Remove(first);
        _calls.Clear();

        await _service.SyncAsync(list, CancellationToken.None);

        var second = _items.OfType<BoxSet>().Single();
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(["create Ranking", "add A"], _calls);
        Assert.Equal(second.Id, _store.Read(list).Value!.CollectionId);
    }

    [Fact]
    public async Task DeleteCollection_DeletesTheContainerOnly_NeverATitleItHolds()
    {
        var a = Movie("A");
        var b = Movie("B");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a, b);
        await _service.SyncAsync(list, CancellationToken.None);
        _calls.Clear();

        var outcome = await _service.DeleteCollectionAsync(list, CancellationToken.None);

        Assert.Equal(ListCollectionRemoval.Deleted, outcome);
        Assert.Equal(["delete BoxSet files=True"], _calls);
        Assert.Equal([a, b], _items);
        Assert.Null(_store.Read(list).Value!.CollectionId);
        Assert.Empty(_service.ItemIdsOf(list));
        _library.Verify(l => l.DeleteItem(It.Is<BaseItem>(i => i.GetType() != typeof(BoxSet)), It.IsAny<DeleteOptions>(), It.IsAny<bool>()), Times.Never);
        _library.Verify(l => l.DeleteItem(It.IsAny<BaseItem>(), It.IsAny<DeleteOptions>()), Times.Never);
        Assert.Equal(ListCollectionRemoval.None, await _service.DeleteCollectionAsync(list, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteCollection_RefusesAFolderThatIsNotOneOfJellyfinsOwnCollections()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        var collection = _items.OfType<BoxSet>().Single();
        collection.Path = Path.Combine(Path.GetTempPath(), "media", "Movies", "Ranking [boxset]");
        _calls.Clear();

        var outcome = await _service.DeleteCollectionAsync(list, CancellationToken.None);

        Assert.Equal(ListCollectionRemoval.Refused, outcome);
        Assert.Empty(_calls);
        Assert.Contains(collection, _items);
        Assert.Equal(collection.Id, _store.Read(list).Value!.CollectionId);
    }

    [Fact]
    public async Task Detach_LeavesTheCollectionInJellyfin_AndTheListWithoutOne()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        var collection = _items.OfType<BoxSet>().Single();
        _calls.Clear();

        _service.Detach(list);

        Assert.Empty(_calls);
        Assert.Contains(collection, _items);
        Assert.Equal([a.Id], collection.LinkedChildren.Select(child => child.ItemId!.Value));
        Assert.Null(_store.Read(list).Value!.CollectionId);
        Assert.Empty(_service.ItemIdsOf(list));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DeleteList_AsksWhetherTheCollectionGoesToo_AndNeverTouchesATitle(bool deleteCollection)
    {
        var a = Movie("A");
        var b = Movie("B");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a, b);
        await _service.SyncAsync(list, CancellationToken.None);
        var collection = _items.OfType<BoxSet>().Single();
        _configuration.Widgets = [];
        _calls.Clear();
        using var matching = Matching();
        var controller = new JuxHomepageListsController(_store, matching);

        var result = await controller.DeleteList(list, deleteCollection, _service, CancellationToken.None);

        Assert.IsType<NoContentResult>(result);
        Assert.Equal(deleteCollection ? ["delete BoxSet files=True"] : [], _calls);
        Assert.Equal(!deleteCollection, _items.Contains(collection));
        Assert.Equal([a.Id, b.Id], collection.LinkedChildren.Select(child => child.ItemId!.Value));
        Assert.Contains(a, _items);
        Assert.Contains(b, _items);
        Assert.Empty(_store.ReadAll());
        Assert.True(_store.IsDeleted(list));
        Assert.NotNull(_store.ReadSource(list));
        Assert.IsType<NotFoundResult>(await controller.DeleteList(list, deleteCollection, _service, CancellationToken.None));
        Assert.IsType<NotFoundResult>(await controller.DeleteList(Guid.NewGuid(), deleteCollection, _service, CancellationToken.None));
    }

    [Fact]
    public async Task DeleteList_WhenTheCollectionMayNotBeDeleted_KeepsTheListAndSaysSo()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        _items.OfType<BoxSet>().Single().Path = Path.Combine(Path.GetTempPath(), "media", "Ranking [boxset]");
        using var matching = Matching();

        var result = await new JuxHomepageListsController(_store, matching).DeleteList(list, true, _service, CancellationToken.None);

        Assert.Equal(new ImportedListError("Refused"), Assert.IsType<ConflictObjectResult>(result).Value);
        Assert.False(_store.IsDeleted(list));
        Assert.Single(_store.ReadAll());
    }

    [Fact]
    public async Task Sync_ASectionSavedAgainForADeletedList_BringsTheListBackWithACollection()
    {
        var a = Movie("A");
        var list = Import("Ranking");
        Attach(list);
        Matched(list, a);
        await _service.SyncAsync(list, CancellationToken.None);
        using var matching = Matching();
        await new JuxHomepageListsController(_store, matching).DeleteList(list, true, _service, CancellationToken.None);
        Assert.Empty(_service.ItemIdsOf(list));

        // The configuration that showed the list is restored: its section is saved again.
        await _service.SyncAsync(list, CancellationToken.None);

        Assert.False(_store.IsDeleted(list));
        Assert.Equal([a.Id], _service.ItemIdsOf(list));
        Assert.Single(_items.OfType<BoxSet>());
    }

    [Fact]
    public async Task Matching_EndsByBringingTheCollectionInLine()
    {
        var heat = Movie("Heat", 1995);
        var ran = Movie("Ran", 1985);
        var bytes = Encoding.UTF8.GetBytes("Title,Year\r\nRan,1985\r\nAbsent,2001\r\nHeat,1995\r\n");
        var list = _store.Create("Seen", bytes, ListCsvReader.Read(bytes).Document!)!.Id;
        Attach(list);
        using var matching = Matching();

        matching.Queue(list);
        await matching.WhenIdleForTesting();

        Assert.Equal([ran.Id, heat.Id], _service.ItemIdsOf(list));
        Assert.Equal(["create Seen", "add Ran,Heat"], _calls);
    }

    // Seen on a 12.4 server: the refresh Jellyfin queues after a change saved the release date order back.
    [Fact]
    public async Task KeepListOrder_PutsTheCollectionOfAListBackInListOrder_AndLeavesAnyOtherCollectionAlone()
    {
        var list = Import("Ranking");
        Attach(list);
        Matched(list, Movie("C"), Movie("A"));
        await _service.SyncAsync(list, CancellationToken.None);
        var collection = Assert.Single(_items.OfType<BoxSet>());
        var foreign = new BoxSet { Id = Guid.NewGuid(), Name = "Mine", DisplayOrder = "PremiereDate", LinkedChildren = [] };
        _items.Add(foreign);
        _changed.Clear();

        Assert.False(await _service.KeepListOrderAsync(collection.Id, CancellationToken.None));
        collection.DisplayOrder = "PremiereDate";
        Assert.True(await _service.KeepListOrderAsync(collection.Id, CancellationToken.None));
        Assert.False(await _service.KeepListOrderAsync(foreign.Id, CancellationToken.None));

        Assert.Equal("Default", collection.DisplayOrder);
        Assert.Equal("PremiereDate", foreign.DisplayOrder);
        Assert.Equal([list], _changed);
    }

    private ListMatchingService Matching() => new(
        _store,
        _library.Object,
        new Mock<ITMDbApiClient>().Object,
        () => _configuration,
        _clock,
        NullLogger<ListMatchingService>.Instance,
        _service);

    private string Names(IEnumerable<Guid> ids) =>
        string.Join(',', ids.Select(id => _items.FirstOrDefault(i => i.Id == id)?.Name ?? _removedNames.GetValueOrDefault(id, "?")));

    private readonly Dictionary<Guid, string> _removedNames = [];

    private Movie Movie(string name, int year = 2000)
    {
        var movie = new Movie { Id = Guid.NewGuid(), Name = name, ProductionYear = year };
        _items.Add(movie);
        _removedNames[movie.Id] = name;
        return movie;
    }

    private Guid Import(string name)
    {
        var bytes = Encoding.UTF8.GetBytes("Title,Year\r\nAny,2000\r\n");
        return _store.Create(name, bytes, ListCsvReader.Read(bytes).Document!)!.Id;
    }

    private void Attach(Guid list) =>
        _configuration.Widgets =
        [
            .. _configuration.Widgets,
            new WidgetConfig
            {
                WidgetType = ImportedListWidget.TypeName,
                ExtraParams = [new WidgetExtraParam { Key = WidgetConfig.ValueParam, Value = list.ToString() }]
            }
        ];

    private void Matched(Guid list, params Movie[] movies) =>
        Assert.True(_store.WriteDerived(list, ListMatchingService.MatchesFileName, new ListMatches
        {
            Format = ImportedListStore.FormatVersion,
            Entries =
            [
                .. movies.Select((movie, position) => new ListEntryMatch
                {
                    Key = movie.Name,
                    Position = position + 1,
                    Title = movie.Name,
                    Status = ListMatchStatus.Found,
                    Method = ListMatchMethod.Title,
                    ItemId = movie.Id
                })
            ]
        }));
}
