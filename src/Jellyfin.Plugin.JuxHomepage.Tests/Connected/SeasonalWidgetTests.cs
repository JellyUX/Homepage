using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Connected;

public sealed class SeasonalWidgetTests
{
    private static readonly User TestUser = new("test", "Default", "Default");

    private static SeasonalWidget BuildWidget(
        out Mock<ILibraryManager> libraryManagerMock,
        IReadOnlyList<BaseItem>? items = null,
        TimeProvider? timeProvider = null)
    {
        var userManagerMock = new Mock<IUserManager>();
        userManagerMock.Setup(m => m.GetUserById(It.IsAny<Guid>())).Returns(TestUser);

        libraryManagerMock = new Mock<ILibraryManager>();
        libraryManagerMock
            .Setup(m => m.GetItemsResult(It.IsAny<InternalItemsQuery>()))
            .Returns(new QueryResult<BaseItem>(items ?? []));

        var dtoServiceMock = new Mock<IDtoService>();
        dtoServiceMock.StubBaseItemDtos((src, _) => src.Select(i => new BaseItemDto { Id = i.Id, Name = i.Name }).ToList());

        return new SeasonalWidget(userManagerMock.Object, libraryManagerMock.Object, dtoServiceMock.Object, timeProvider);
    }

    private static WidgetPayload BuildPayload(
        string? genre = null,
        string? tag = null)
    {
        var extra = new Dictionary<string, string>();
        if (genre is not null)
        {
            extra["genre"] = genre;
        }

        if (tag is not null)
        {
            extra["tag"] = tag;
        }

        return new WidgetPayload { UserId = TestUser.Id, Limit = 20, ExtraParams = extra };
    }

    // -------------------------------------------------------------------------
    // Descriptor
    // -------------------------------------------------------------------------

    [Fact]
    public void GetDescriptor_HasExpectedProperties()
    {
        var widget = BuildWidget(out _);

        var d = widget.GetDescriptor();

        Assert.Equal("jux.connected.seasonal", d.WidgetType);
        Assert.Equal(WidgetCategory.Admin, d.Category);
        Assert.Equal(WidgetViewMode.Portrait, d.ViewMode);
        Assert.Equal(4, d.MinItems);
    }

    // -------------------------------------------------------------------------
    // Genre / tag filters
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetItemsAsync_GenreProvided_AppliesGenreFilter()
    {
        var today = DateTime.Now;
        var start = today.AddDays(-1);
        var end = today.AddDays(1);

        InternalItemsQuery? capturedQuery = null;
        var widget = BuildWidget(out var libraryManagerMock, items: [new Movie { Name = "A" }]);
        libraryManagerMock
            .Setup(m => m.GetItemsResult(It.IsAny<InternalItemsQuery>()))
            .Callback<InternalItemsQuery>(q => capturedQuery = q)
            .Returns(new QueryResult<BaseItem>([new Movie { Name = "A" }]));

        await widget.GetItemsAsync(
            BuildPayload(genre: "Horror"),
            CancellationToken.None);

        Assert.NotNull(capturedQuery);
        Assert.Equal(["Horror"], capturedQuery!.Genres);
    }

    [Fact]
    public async Task GetItemsAsync_TagProvided_AppliesTagFilter()
    {
        var today = DateTime.Now;
        var start = today.AddDays(-1);
        var end = today.AddDays(1);

        InternalItemsQuery? capturedQuery = null;
        var widget = BuildWidget(out var libraryManagerMock, items: [new Movie { Name = "A" }]);
        libraryManagerMock
            .Setup(m => m.GetItemsResult(It.IsAny<InternalItemsQuery>()))
            .Callback<InternalItemsQuery>(q => capturedQuery = q)
            .Returns(new QueryResult<BaseItem>([new Movie { Name = "A" }]));

        await widget.GetItemsAsync(
            BuildPayload(tag: "spooky"),
            CancellationToken.None);

        Assert.NotNull(capturedQuery);
        Assert.Equal(["spooky"], capturedQuery!.Tags);
    }

    [Fact]
    public async Task GetItemsAsync_NoGenreNorTag_IsHiddenWithoutQueryingTheLibrary()
    {
        // TODO_V4.md 9.2 (F-60): a preset without a filter showed the whole library.
        var today = DateTime.Now;
        var widget = BuildWidget(out var libraryManagerMock, items: [new Movie { Name = "A" }]);

        var result = await widget.GetItemsAsync(
            BuildPayload(genre: " | ", tag: ""),
            CancellationToken.None);

        Assert.Empty(result.Items);
        libraryManagerMock.Verify(m => m.GetItemsResult(It.IsAny<InternalItemsQuery>()), Times.Never);
    }

    [Fact]
    public async Task GetItemsAsync_SeveralValues_MatchAnyGenreAndAnyTag()
    {
        var today = DateTime.Now;
        InternalItemsQuery? capturedQuery = null;
        var widget = BuildWidget(out var libraryManagerMock);
        libraryManagerMock
            .Setup(m => m.GetItemsResult(It.IsAny<InternalItemsQuery>()))
            .Callback<InternalItemsQuery>(q => capturedQuery = q)
            .Returns(new QueryResult<BaseItem>([new Movie { Name = "A" }]));

        await widget.GetItemsAsync(
            BuildPayload(genre: "Horror | Horreur", tag: "halloween|"),
            CancellationToken.None);

        Assert.Equal(["Horror", "Horreur"], capturedQuery!.Genres);
        Assert.Equal(["halloween"], capturedQuery.Tags);
    }

    [Fact]
    public async Task GetItemsAsync_UnknownUser_ReturnsEmpty()
    {
        var userManagerMock = new Mock<IUserManager>();
        userManagerMock.Setup(m => m.GetUserById(It.IsAny<Guid>())).Returns((User?)null);

        var widget = new SeasonalWidget(
            userManagerMock.Object,
            new Mock<ILibraryManager>().Object,
            new Mock<IDtoService>().Object);

        var today = DateTime.Now;
        var start = today.AddDays(-1);
        var end = today.AddDays(1);

        var result = await widget.GetItemsAsync(
            BuildPayload(),
            CancellationToken.None);

        Assert.Equal(0, result.TotalRecordCount);
    }

    // -------------------------------------------------------------------------
    // Dates: those of any section, checked when the layout is built (SectionDatesTests)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetItemsAsync_NoLongerLooksAtTheCalendar_ButARowWithoutDatesStaysHidden()
    {
        var clock = new ManualTimeProvider { UtcNowValue = new DateTimeOffset(2027, 2, 1, 12, 0, 0, TimeSpan.Zero) };
        var widget = BuildWidget(out _, [new Movie { Id = Guid.NewGuid(), Name = "Fireworks" }], clock);

        var result = await widget.GetItemsAsync(BuildPayload(tag: "new year's eve"), CancellationToken.None);

        Assert.Single(result.Items);
        Assert.True(widget.RequiresDates);
    }
}
