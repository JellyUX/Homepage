using System.Text;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Connected;

[Collection(BaseItemStaticCollection.Name)]
public sealed class ImportedListWidgetTests : IDisposable
{
    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-widget-" + Guid.NewGuid());
    private readonly PluginConfiguration _configuration = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly Mock<IDtoService> _dto = new();
    private readonly List<BaseItem> _items = [];
    private readonly List<InternalItemsQuery> _sectionQueries = [];
    private readonly ImportedListStore _store;
    private readonly ListCollectionService _collections;
    private readonly ImportedListWidget _widget;

    public ImportedListWidgetTests()
    {
        _store = new ImportedListStore(_dataFolder, new FailingFileSystem(), new ManualTimeProvider(), NullLogger<ImportedListStore>.Instance);
        _library.Setup(l => l.GetItemById(It.IsAny<Guid>())).Returns((Guid id) => _items.FirstOrDefault(i => i.Id == id));
        _library
            .Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery query) => [.. _items.Where(i => query.ItemIds.Contains(i.Id)).Reverse()]);
        _library
            .Setup(l => l.GetItemsResult(It.IsAny<InternalItemsQuery>()))
            .Returns((InternalItemsQuery query) =>
            {
                _sectionQueries.Add(query);
                return new QueryResult<BaseItem>([.. _items.Where(i => query.ItemIds.Contains(i.Id)).OrderBy(i => i.Name)]);
            });
        BaseItem.LibraryManager = _library.Object;
        _dto.StubBaseItemDtos((items, _) => [.. items.Select(i => new BaseItemDto { Id = i.Id, Name = i.Name })]);
        var paths = new Mock<IApplicationPaths>();
        paths.Setup(p => p.DataPath).Returns(_dataFolder);
        _collections = new ListCollectionService(
            _store,
            new Mock<ICollectionManager>().Object,
            _library.Object,
            paths.Object,
            () => _configuration,
            NullLogger<ListCollectionService>.Instance);
        _widget = new ImportedListWidget(
            TestMocks.UserManagerReturning(TestMocks.DefaultUser()).Object,
            _library.Object,
            _dto.Object,
            _collections,
            NullLogger<ImportedListWidget>.Instance);
    }

    public void Dispose()
    {
        _collections.Dispose();
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public async Task GetItemsAsync_ReadsTheCollectionInItsOrder_AndLeavesOutWhatTheUserMayNotOpen()
    {
        var third = Movie("Zulu");
        var hidden = Movie("Hidden", visible: false);
        var first = Movie("Alien");
        var list = ListWith(third, hidden, first);

        var page = await _widget.GetItemsAsync(Payload(list), CancellationToken.None);

        Assert.Equal(["Zulu", "Alien"], page.Items.Select(i => i.Name));
        Assert.Equal(2, page.TotalRecordCount);
        Assert.Equal([third.Id, first.Id], page.ItemIds);
        Assert.Empty(_sectionQueries);
    }

    [Fact]
    public async Task GetItemsAsync_CutsThePageAfterTheRightsCheck()
    {
        var movies = Enumerable.Range(1, 5).Select(i => Movie("M" + i, visible: i != 2)).ToArray();
        var list = ListWith(movies);
        var payload = Payload(list);
        payload.StartIndex = 1;
        payload.Limit = 2;

        var page = await _widget.GetItemsAsync(payload, CancellationToken.None);

        Assert.Equal(["M3", "M4"], page.Items.Select(i => i.Name));
        Assert.Equal(4, page.TotalRecordCount);
    }

    [Fact]
    public async Task GetItemsAsync_WithTheSortedOrder_AsksTheLibraryForTheTitlesOfTheCollectionInTheSortOfTheRow()
    {
        var zulu = Movie("Zulu");
        var alien = Movie("Alien");
        var list = ListWith(zulu, alien);
        var payload = Payload(list);
        payload.ExtraParams = new Dictionary<string, string> { [ImportedListWidget.OrderParam] = ImportedListWidget.SortedOrder };
        payload.SortBy = WidgetSort.CommunityRating;
        payload.SortOrder = WidgetSort.Descending;

        var page = await _widget.GetItemsAsync(payload, CancellationToken.None);

        var query = Assert.Single(_sectionQueries);
        Assert.Equal([zulu.Id, alien.Id], query.ItemIds);
        Assert.Equal(ItemSortBy.CommunityRating, query.OrderBy[0].OrderBy);
        Assert.NotNull(query.User);
        Assert.Equal(["Alien", "Zulu"], page.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task GetItemsAsync_WithoutACollection_AnUnknownListOrAnUnknownUser_IsEmpty()
    {
        var bytes = Encoding.UTF8.GetBytes("Title,Year\r\nAny,2000\r\n");
        var bare = _store.Create("Bare", bytes, ListCsvReader.Read(bytes).Document!)!.Id;
        var orphan = new ImportedListWidget(TestMocks.UserManagerReturningNull().Object, _library.Object, _dto.Object, _collections, NullLogger<ImportedListWidget>.Instance);

        Assert.Same(WidgetResult.Empty, await _widget.GetItemsAsync(Payload(bare), CancellationToken.None));
        Assert.Same(WidgetResult.Empty, await _widget.GetItemsAsync(Payload(Guid.NewGuid()), CancellationToken.None));
        Assert.Same(WidgetResult.Empty, await _widget.GetItemsAsync(new WidgetPayload { AdditionalData = "not an id" }, CancellationToken.None));
        Assert.Same(WidgetResult.Empty, await orphan.GetItemsAsync(Payload(ListWith(Movie("A"))), CancellationToken.None));
    }

    [Fact]
    public void ANewRow_IsABanner_AndTheSectionIsDeferredAndFollowsTheLists()
    {
        Assert.True(((IWidget)_widget).DefaultFeatured);
        Assert.Equal(FreshnessLevel.Deferred, _widget.Freshness);
        Assert.Contains(SectionSources.Lists, _widget.Sources);
        Assert.Equal(WidgetCategory.Connected, _widget.GetDescriptor().Category);
        Assert.Equal(ImportedListWidget.ValueParam, Assert.Single(_widget.DefaultExtraParams).Key);
    }

    // The id comes from the request: one no section shows reads nothing, whatever list it names.
    [Fact]
    public async Task GetItemsAsync_ForAListNoSectionShows_ReturnsNothing()
    {
        var list = ListWith(Movie("A"));
        _configuration.Widgets = [];

        var result = await _widget.GetItemsAsync(Payload(list), CancellationToken.None);

        Assert.Empty(result.Items);
    }

    private static WidgetPayload Payload(Guid list) => new() { UserId = Guid.NewGuid(), AdditionalData = list.ToString(), Limit = 20 };

    private TestMovie Movie(string name, bool visible = true)
    {
        var movie = new TestMovie { Id = Guid.NewGuid(), Name = name, VisibleToUser = visible };
        _items.Add(movie);
        return movie;
    }

    private Guid ListWith(params Movie[] movies)
    {
        var collection = new BoxSet { Id = Guid.NewGuid(), Name = "List", LinkedChildren = [.. movies.Select(m => new LinkedChild { ItemId = m.Id })] };
        _items.Add(collection);
        var bytes = Encoding.UTF8.GetBytes("Title,Year\r\nAny,2000\r\n");
        var list = _store.Create("List", bytes, ListCsvReader.Read(bytes).Document!)!.Id;
        Assert.Equal(ListWriteOutcome.Written, _store.Update(list, stored => stored.CollectionId = collection.Id));
        _configuration.Widgets =
        [
            .. _configuration.Widgets,
            new WidgetConfig { WidgetType = ImportedListWidget.TypeName, ExtraParams = [new WidgetExtraParam { Key = WidgetConfig.ValueParam, Value = list.ToString() }] }
        ];
        return list;
    }
}
