using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Localization;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Personalized;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests;

/// <summary>
/// REV-04.b (DR-032): a playback progress report keeps the user's section pages; a playback end, a played toggle or
/// a rating drops the user's direct pages and marks the deferred ones stale, served while they are read again in
/// the background.
/// </summary>
public sealed class SectionFreshnessTests : IDisposable
{
    private const string DirectType = "jux.native.watchlist";
    private const string DeferredType = "jux.admin.genre";
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(15);

    private readonly ManualTimeProvider _clock = new();
    private readonly InMemoryFileSystem _disk = new();

    private StoredHomeScreens StoredHomes => TestWidgetServices.NewStore(_disk, _clock);
    private readonly SessionCache _sessionCache;
    private readonly SectionResultCache _cache;
    private readonly Mock<IUserDataManager> _userData = new();
    private readonly Mock<ILibraryManager> _library = new();
    private readonly WidgetRegistry _registry = new();
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly ScoringService _scoring = NewScoring();
    private int _deferredReads;

    public SectionFreshnessTests()
    {
        _sessionCache = new SessionCache(_clock);
        _cache = new SectionResultCache(_sessionCache, _clock);
        _registry.Register(Widget(DirectType, FreshnessLevel.Direct));
        _registry.Register(Widget(DeferredType, FreshnessLevel.Deferred));
    }

    public void Dispose()
    {
        _scoring.Dispose();
        _cache.Dispose();
        _sessionCache.Dispose();
    }

    [Theory]
    [InlineData(UserDataSaveReason.PlaybackProgress)]
    [InlineData(UserDataSaveReason.PlaybackStart)]
    [InlineData(UserDataSaveReason.Import)]
    [InlineData(UserDataSaveReason.UpdateUserData)]
    public async Task PlaybackStartProgressOrImport_KeepsTheUsersPagesFresh(UserDataSaveReason reason)
    {
        await StartListener();
        Store(_user, DirectType);
        Store(_user, DeferredType);

        Save(_user, reason);

        Assert.True(_cache.TryGet(Section(_user, DirectType), 0, 20, out _, out var directStale));
        Assert.True(_cache.TryGet(Section(_user, DeferredType), 0, 20, out _, out var deferredStale));
        Assert.False(directStale);
        Assert.False(deferredStale);
    }

    [Theory]
    [InlineData(UserDataSaveReason.PlaybackFinished)]
    [InlineData(UserDataSaveReason.TogglePlayed)]
    [InlineData(UserDataSaveReason.UpdateUserRating)]
    public async Task PlaybackEndToggleOrRating_DropsDirectPagesAndMarksDeferredPagesStale(UserDataSaveReason reason)
    {
        await StartListener();
        Store(_user, DirectType);
        Store(_user, DeferredType);
        Store(_other, DeferredType);

        Save(_user, reason);

        Assert.False(_cache.TryGet(Section(_user, DirectType), 0, 20, out _, out _));
        Assert.True(_cache.TryGet(Section(_user, DeferredType), 0, 20, out _, out var stale));
        Assert.True(stale);
        Assert.True(_cache.TryGet(Section(_other, DeferredType), 0, 20, out _, out var otherStale));
        Assert.False(otherStale);
    }

    [Fact]
    public async Task StalePage_IsServedAndReadAgainInTheBackground_ThenTheNewPageIsServed()
    {
        await StartListener();
        var service = Service();
        var first = await service.GetWidgetItems(_user, DeferredType, null, null, 0, 20, CancellationToken.None);
        Assert.Equal(1, _deferredReads);

        Save(_user, UserDataSaveReason.PlaybackFinished);
        var served = await service.GetWidgetItems(_user, DeferredType, null, null, 0, 20, CancellationToken.None);
        await service.WhenIdleForTesting();

        Assert.Same(first, served);
        Assert.Equal(2, _deferredReads);
        var next = await service.GetWidgetItems(_user, DeferredType, null, null, 0, 20, CancellationToken.None);
        Assert.NotSame(first, next);
        Assert.Equal(2, _deferredReads);
        Assert.True(_cache.TryGet(Section(_user, DeferredType), 0, 20, out _, out var stale));
        Assert.False(stale);
    }

    [Fact]
    public async Task DirectPage_StoredByAReadThatRacedAPlaybackEnd_IsReadAgainNotServedStale()
    {
        await StartListener();
        var service = Service();
        var directReads = 0;
        _registry.Register(Widget("jux.test.direct", FreshnessLevel.Direct, () => directReads++));
        var stamp = _cache.StampOf(_user);
        Save(_user, UserDataSaveReason.PlaybackFinished);
        Assert.True(_cache.Set(Section(_user, "jux.test.direct"), 0, 20, Page(), stamp, Ttl));

        await service.GetWidgetItems(_user, "jux.test.direct", null, null, 0, 20, CancellationToken.None);

        Assert.Equal(1, directReads);
    }

    [Fact]
    public async Task SectionRead_KeepsItsSources_SoAnotherSourceChangeKeepsItsPage()
    {
        var service = Service();
        var reads = 0;
        var widget = Widget("jux.test.series", FreshnessLevel.Deferred, () => reads++);
        Mock.Get(widget).SetupGet(w => w.Sources).Returns([SectionSources.Series]);
        _registry.Register(widget);

        await service.GetWidgetItems(_user, "jux.test.series", null, null, 0, 20, CancellationToken.None);
        _cache.ClearSources([SectionSources.Movies]);
        await service.GetWidgetItems(_user, "jux.test.series", null, null, 0, 20, CancellationToken.None);
        Assert.Equal(1, reads);

        _cache.ClearSources([SectionSources.Series]);
        await service.GetWidgetItems(_user, "jux.test.series", null, null, 0, 20, CancellationToken.None);
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task StaleSectionReadsInTheBackground_DoNotHoldBackALayoutRebuild()
    {
        using var slowGate = new ManualResetEventSlim(false);
        var slowReads = 0;
        _registry.Register(Widget("jux.test.slow", FreshnessLevel.Deferred, () =>
        {
            if (Interlocked.Increment(ref slowReads) > 1)
            {
                slowGate.Wait(TimeSpan.FromSeconds(10));
            }
        }));
        var layoutReads = 0;
        var layout = Widget("jux.test.layout", FreshnessLevel.Deferred, () => Interlocked.Increment(ref layoutReads));
        Mock.Get(layout).Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>())).Returns(layout);
        _registry.Register(layout);
        var service = Service(new PluginConfiguration { Widgets = [new WidgetConfig { WidgetType = "jux.test.layout", Enabled = true, MinItems = 1 }] });
        await StartListener();
        var other = Guid.NewGuid();
        await service.GetWidgetsForUser(other, page: 0, lang: "en", CancellationToken.None);
        var readsBefore = layoutReads;

        await service.GetWidgetItems(_user, "jux.test.slow", null, null, 0, 20, CancellationToken.None);
        Save(_user, UserDataSaveReason.PlaybackFinished);
        await service.GetWidgetItems(_user, "jux.test.slow", null, null, 0, 20, CancellationToken.None);
        Assert.True(SpinWait.SpinUntil(() => slowReads == 2, TimeSpan.FromSeconds(5)));
        _clock.UtcNowValue += TimeSpan.FromMinutes(16);
        await service.GetWidgetsForUser(other, page: 0, lang: "en", CancellationToken.None);

        var rebuilt = SpinWait.SpinUntil(() => layoutReads > readsBefore, TimeSpan.FromSeconds(3));
        slowGate.Set();
        await service.WhenIdleForTesting();
        Assert.True(rebuilt, "the layout rebuild waited behind a background section read");
    }

    [Fact]
    public async Task ANewScoringSnapshot_MarksTheUsersPagesStaleAgain()
    {
        await StartListener();
        Store(_user, DeferredType);
        Store(_other, DeferredType);
        var computedAt = _clock.GetUtcNow().UtcDateTime;
        StoredHomes.Write(_user, "en", new StoredLayout { ComputedAtUtc = computedAt, Discriminant = "d" });
        StoredHomes.Write(_other, "en", new StoredLayout { ComputedAtUtc = computedAt, Discriminant = "d" });
        _clock.Advance(TimeSpan.FromSeconds(1));

        _scoring.GetTopGenres(_user, 5);
        await _scoring.WhenIdleForTesting();

        // The personalized rows were stored from the former scores: due again, the other user's stay fresh (DR-033).
        Assert.False(StoredHomes.Read(_user, "en", "d", TimeSpan.FromDays(1))!.Value.Fresh);
        Assert.True(StoredHomes.Read(_other, "en", "d", TimeSpan.FromDays(1))!.Value.Fresh);

        Assert.True(_cache.TryGet(Section(_user, DeferredType), 0, 20, out _, out var stale));
        Assert.True(stale);
        Assert.True(_cache.TryGet(Section(_other, DeferredType), 0, 20, out _, out var otherStale));
        Assert.False(otherStale);
    }

    // A direct row left out of the cached layout for want of items (no title in progress yet, an empty watchlist)
    // stayed out until the layout expired, 15 min later: nothing a user does rebuilt the layout (V17).
    [Theory]
    [InlineData(UserDataSaveReason.PlaybackFinished)]
    [InlineData(UserDataSaveReason.TogglePlayed)]
    [InlineData(UserDataSaveReason.UpdateUserRating)]
    public async Task WatchStateChange_RebuildsACachedLayoutThatLeftOutADirectRow(UserDataSaveReason reason)
    {
        var inProgress = 0;
        var service = ServiceWithRow("jux.test.resume", FreshnessLevel.Direct, () => inProgress);
        await StartListener(service);
        Assert.Empty((await service.GetWidgetsForUser(_user, page: 0, lang: "fr", CancellationToken.None)).Sections);

        inProgress = 1;
        Save(_user, reason);
        await service.WhenIdleForTesting();

        Assert.True(_sessionCache.TryGet(_user, "fr", Ttl, out var cached, out _));
        Assert.Single(cached!);
    }

    [Fact]
    public async Task WatchStateChange_LeavesALayoutAloneWhenNoDirectRowIsLeftOut_OrOnAProgressReport()
    {
        var probes = 0;
        var inProgress = 0;
        var service = ServiceWithRow("jux.test.resume", FreshnessLevel.Direct, () => { Interlocked.Increment(ref probes); return inProgress; });
        await StartListener(service);
        await service.GetWidgetsForUser(_user, page: 0, lang: "en", CancellationToken.None);
        var built = probes;

        Save(_user, UserDataSaveReason.PlaybackProgress);
        await service.WhenIdleForTesting();
        Assert.Equal(built, probes);

        inProgress = 1;
        Save(_user, UserDataSaveReason.TogglePlayed);
        await service.WhenIdleForTesting();
        Assert.True(probes > built);
        built = probes;

        Save(_user, UserDataSaveReason.PlaybackFinished);
        await service.WhenIdleForTesting();
        Assert.Equal(built, probes);
    }

    [Fact]
    public async Task WatchStateChange_LeavesADeferredRowLeftOutToItsOwnComputation()
    {
        var probes = 0;
        var service = ServiceWithRow("jux.test.deferred", FreshnessLevel.Deferred, () => { Interlocked.Increment(ref probes); return 0; });
        await StartListener(service);
        await service.GetWidgetsForUser(_user, page: 0, lang: "en", CancellationToken.None);
        var built = probes;

        Save(_user, UserDataSaveReason.PlaybackFinished);
        await service.WhenIdleForTesting();

        Assert.Equal(built, probes);
    }

    [Fact]
    public async Task WatchStateChange_DuringABuild_RebuildsTheLayoutThatBuildLeavesWithoutADirectRow()
    {
        // A layout whose probes ran before the change is cached after it (a build queued by a library scan).
        using var probing = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var inProgress = 0;
        var service = ServiceWithRow("jux.test.resume", FreshnessLevel.Direct, () =>
        {
            var seen = inProgress;
            probing.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return seen;
        });
        await StartListener(service);
        var build = Task.Run(() => service.GetWidgetsForUser(_user, page: 0, lang: "en", CancellationToken.None));
        Assert.True(probing.Wait(TimeSpan.FromSeconds(10)));

        inProgress = 1;
        Save(_user, UserDataSaveReason.TogglePlayed);
        release.Set();
        Assert.Empty((await build).Sections);
        await service.WhenIdleForTesting();

        Assert.True(_sessionCache.TryGet(_user, "en", Ttl, out var cached, out _));
        Assert.Single(cached!);
    }

    [Fact]
    public async Task WatchStateChange_DuringABackgroundRebuild_RebuildsTheLayoutAgain()
    {
        // The rebuild a first change queued has probed the row as empty when a second change gives it an item.
        using var probing = new ManualResetEventSlim(false);
        using var release = new ManualResetEventSlim(false);
        var inProgress = 0;
        var hold = false;
        var service = ServiceWithRow("jux.test.resume", FreshnessLevel.Direct, () =>
        {
            var seen = inProgress;
            if (hold)
            {
                hold = false;
                probing.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }

            return seen;
        });
        await StartListener(service);
        Assert.Empty((await service.GetWidgetsForUser(_user, page: 0, lang: "en", CancellationToken.None)).Sections);

        hold = true;
        Save(_user, UserDataSaveReason.TogglePlayed);
        Assert.True(probing.Wait(TimeSpan.FromSeconds(10)));
        inProgress = 1;
        Save(_user, UserDataSaveReason.PlaybackFinished);
        release.Set();

        // The second rebuild is queued by the first one as it ends: waited for by its result.
        var rebuilt = SpinWait.SpinUntil(
            () => _sessionCache.TryGet(_user, "en", Ttl, out var cached, out _) && cached!.Count == 1,
            TimeSpan.FromSeconds(5));
        await service.WhenIdleForTesting();
        Assert.True(rebuilt, "the layout was not rebuilt after the change that came during the rebuild");
    }

    [Fact]
    public async Task WatchStateChange_RebuildsTheLayoutOfEveryLanguageTheUserHolds()
    {
        var inProgress = 0;
        var service = ServiceWithRow("jux.test.resume", FreshnessLevel.Direct, () => inProgress);
        await StartListener(service);
        Assert.Empty((await service.GetWidgetsForUser(_user, page: 0, lang: "fr", CancellationToken.None)).Sections);
        Assert.Empty((await service.GetWidgetsForUser(_user, page: 0, lang: "en", CancellationToken.None)).Sections);

        inProgress = 1;
        Save(_user, UserDataSaveReason.PlaybackFinished);
        await service.WhenIdleForTesting();

        Assert.True(_sessionCache.TryGet(_user, "fr", Ttl, out var french, out _));
        Assert.Single(french!);
        Assert.True(_sessionCache.TryGet(_user, "en", Ttl, out var english, out _));
        Assert.Single(english!);
    }

    private WidgetService ServiceWithRow(string type, FreshnessLevel level, Func<int> itemCount)
    {
        var widget = new Mock<IWidget>();
        widget.SetupGet(w => w.WidgetType).Returns(type);
        widget.SetupGet(w => w.DefaultDisplayName).Returns(type);
        widget.SetupGet(w => w.Freshness).Returns(level);
        widget.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>())).Returns(() => widget.Object);
        widget.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = type });
        widget.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => itemCount() > 0 ? Page() : WidgetResult.Empty);
        _registry.Register(widget.Object);
        return Service(new PluginConfiguration { Widgets = [new WidgetConfig { WidgetType = type, Enabled = true, MinItems = 1 }] });
    }

    private static ScoringService NewScoring()
    {
        var users = new Mock<IUserManager>();
        users.Setup(m => m.GetUserById(It.IsAny<Guid>())).Returns(new User("test", "Default", "Default"));
        var library = new Mock<ILibraryManager>();
        library.Setup(m => m.GetItemIds(It.IsAny<InternalItemsQuery>())).Returns([]);
        library.Setup(m => m.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([]);
        return new ScoringService(users.Object, library.Object, new Mock<IUserDataManager>().Object, () => new PluginConfiguration());
    }

    private static SectionId Section(Guid user, string type) => new(user, type, null, null);

    private static WidgetResult Page() => new([new BaseItemDto()], 1);

    private async Task StartListener(WidgetService? service = null)
    {
        var listener = new SectionCacheInvalidationListener(
            _userData.Object, _library.Object, _cache, _registry, Mock.Of<ITaskManager>(), _scoring, StoredHomes, service ?? Service(), _clock, NullLogger<SectionCacheInvalidationListener>.Instance);
        await listener.StartAsync(CancellationToken.None);
    }

    private void Store(Guid user, string type) =>
        Assert.True(_cache.Set(Section(user, type), 0, 20, Page(), _cache.StampOf(user), Ttl));

    private void Save(Guid user, UserDataSaveReason reason) =>
        _userData.Raise(m => m.UserDataSaved += null, new UserDataSaveEventArgs { UserId = user, SaveReason = reason, Item = new Movie() });

    private WidgetService Service(PluginConfiguration? configuration = null)
    {
        var config = configuration ?? new PluginConfiguration();
        var resolver = new WidgetLayoutResolver(
            _registry,
            Mock.Of<IUserConfigurationStore>(),
            new LocalizationService(new Dictionary<string, IReadOnlyDictionary<string, string>>()),
            () => config,
            NullLogger<WidgetLayoutResolver>.Instance);
        return TestWidgetServices.Create(_registry, _sessionCache, resolver, () => config, sectionResults: _cache);
    }

    private IWidget Widget(string type, FreshnessLevel level, Action? onRead = null)
    {
        var mock = new Mock<IWidget>();
        mock.SetupGet(w => w.WidgetType).Returns(type);
        mock.SetupGet(w => w.Freshness).Returns(level);
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
            {
                if (type == DeferredType)
                {
                    Interlocked.Increment(ref _deferredReads);
                }

                onRead?.Invoke();

                return Page();
            });
        mock.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = type });
        return mock.Object;
    }
}
