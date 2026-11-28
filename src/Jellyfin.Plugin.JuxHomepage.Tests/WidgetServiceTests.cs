using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Localization;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Personalized;
using MediaBrowser.Model.Activity;
using MediaBrowser.Model.Dto;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests;

public sealed class WidgetServiceTests : IDisposable
{
    private readonly SessionCache _sessionCache = new();
    private readonly List<SectionResultCache> _sectionResults = [];
    private readonly Mock<IUserConfigurationStore> _userConfigStoreMock = new();

    // -------------------------------------------------------------------------
    // MinItems filtering
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_WidgetMeetsMinItems_IncludedInResult()
    {
        const string widgetType = "enough-items";
        const int minItems = 4;

        var widget = MakeWidget(widgetType, totalRecordCount: 10);
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets:
            [
                new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = minItems, Order = 0 }
            ]);

        var result = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Single(result);
        Assert.Equal(widgetType, result[0].WidgetType);
    }

    [Fact]
    public async Task GetWidgetsForUser_WidgetBelowMinItems_ExcludedFromResult()
    {
        const string widgetType = "few-items";
        const int minItems = 4;

        var widget = MakeWidget(widgetType, totalRecordCount: 2);
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets:
            [
                new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = minItems, Order = 0 }
            ]);

        var result = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Empty(result);
    }

    // -------------------------------------------------------------------------
    // Order sorting
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_WidgetsSortedByOrder()
    {
        var wA = MakeWidget("a", totalRecordCount: 10);
        var wB = MakeWidget("b", totalRecordCount: 10);
        var wC = MakeWidget("c", totalRecordCount: 10);

        var service = BuildService(
            registeredWidgets: [wA, wB, wC],
            globalWidgets:
            [
                new WidgetConfig { WidgetType = "a", Enabled = true, MinItems = 1, Order = 20 },
                new WidgetConfig { WidgetType = "b", Enabled = true, MinItems = 1, Order = 5 },
                new WidgetConfig { WidgetType = "c", Enabled = true, MinItems = 1, Order = 10 }
            ]);

        var result = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Equal(3, result.Count);
        Assert.Equal("b", result[0].WidgetType);
        Assert.Equal("c", result[1].WidgetType);
        Assert.Equal("a", result[2].WidgetType);
    }

    // -------------------------------------------------------------------------
    // Pagination
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_Pagination_Page0Returns20()
    {
        var widgets = Enumerable.Range(0, 25)
            .Select(i => MakeWidget($"w{i:D2}", totalRecordCount: 10))
            .ToArray();

        var configs = widgets
            .Select((w, i) => new WidgetConfig
            {
                WidgetType = $"w{i:D2}",
                Enabled = true,
                MinItems = 1,
                Order = i
            })
            .ToArray();

        var service = BuildService(registeredWidgets: widgets, globalWidgets: configs);
        var userId = Guid.NewGuid();

        var page0 = (await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)).Sections;
        var page1 = (await service.GetWidgetsForUser(userId, page: 1, lang: "en", CancellationToken.None)).Sections;

        Assert.Equal(20, page0.Count);
        Assert.Equal(5, page1.Count);
    }

    // -------------------------------------------------------------------------
    // Multi-instance (admin widgets via ExtraParams["value"])
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_TwoRowsSameType_ProduceTwoDescriptorsWithDistinctAdditionalData()
    {
        const string widgetType = "jux.admin.genre";

        // One widget registered; two config rows differing only in ExtraParams["value"].
        var widget = MakeWidget(widgetType, totalRecordCount: 10);
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets:
            [
                new WidgetConfig
                {
                    WidgetType = widgetType,
                    CustomDisplayName = "Action",
                    Enabled = true,
                    MinItems = 1,
                    Order = 0,
                    AllowUserOverride = false,
                    ExtraParams = [new WidgetExtraParam { Key = "value", Value = "Action" }]
                },
                new WidgetConfig
                {
                    WidgetType = widgetType,
                    CustomDisplayName = "Comedy",
                    Enabled = true,
                    MinItems = 1,
                    Order = 10,
                    AllowUserOverride = false,
                    ExtraParams = [new WidgetExtraParam { Key = "value", Value = "Comedy" }]
                }
            ]);

        var result = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Equal(2, result.Count);
        Assert.Equal("Action", result[0].AdditionalData);
        Assert.Equal("Comedy", result[1].AdditionalData);
        Assert.Equal("Action", result[0].DisplayName);
        Assert.Equal("Comedy", result[1].DisplayName);
    }

    // -------------------------------------------------------------------------
    // Localization (11.3): DisplayName is translated per-request when no CustomDisplayName is set,
    // but an explicit CustomDisplayName always wins regardless of language.
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_NoCustomDisplayName_TranslatesUsingRequestedLanguage()
    {
        const string widgetType = "jux.native.my-media";
        var localization = new LocalizationService(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string> { [widgetType] = "Mes médias" },
            ["en"] = new Dictionary<string, string> { [widgetType] = "My Media" }
        });

        var widget = MakeWidget(widgetType, totalRecordCount: 10);
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets: [new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = 1, Order = 0 }],
            localizationService: localization);

        var resultEn = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;
        var resultFr = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "fr", CancellationToken.None)).Sections;

        Assert.Equal("My Media", resultEn[0].DisplayName);
        Assert.Equal("Mes médias", resultFr[0].DisplayName);
    }

    [Fact]
    public async Task GetWidgetsForUser_CustomDisplayNameSet_IgnoresTranslationRegardlessOfLanguage()
    {
        const string widgetType = "jux.native.my-media";
        var localization = new LocalizationService(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            ["fr"] = new Dictionary<string, string> { [widgetType] = "Mes médias" },
            ["en"] = new Dictionary<string, string> { [widgetType] = "My Media" }
        });

        var widget = MakeWidget(widgetType, totalRecordCount: 10);
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets:
            [
                new WidgetConfig { WidgetType = widgetType, CustomDisplayName = "Ma section perso", Enabled = true, MinItems = 1, Order = 0 }
            ],
            localizationService: localization);

        var resultEn = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;
        var resultFr = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "fr", CancellationToken.None)).Sections;

        Assert.Equal("Ma section perso", resultEn[0].DisplayName);
        Assert.Equal("Ma section perso", resultFr[0].DisplayName);
    }

    // -------------------------------------------------------------------------
    // GetWidgetItems
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 4)]
    public async Task GetWidgetsForUser_ProbeAsksTheClientPageAndCountsItemsWithoutTotal(bool readNatively, int expectedLimit)
    {
        // The probe reads the first page the client requests from the Section endpoint, MaxItems
        // items (PERF-03.b), or MinItems items for a section the client reads from a native route
        // (F-05); it decides from what came back, a widget that skips the count query reporting the
        // page size as its total.
        const string widgetType = "page-size-total";
        const int minItems = 4;
        var limits = new List<int>();
        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.DefaultDisplayName).Returns(widgetType);
        mock.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>()))
            .Returns(() => mock.Object);
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WidgetPayload p, CancellationToken _) =>
            {
                limits.Add(p.Limit);
                var items = Enumerable.Range(0, p.Limit).Select(_ => new BaseItemDto()).ToList();
                return new WidgetResult(items, items.Count);
            });
        mock.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = widgetType, ReadNatively = readNatively });

        var service = BuildService(
            registeredWidgets: [mock.Object],
            globalWidgets: [new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = minItems, MaxItems = 9, Order = 0 }]);

        var result = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Equal(widgetType, Assert.Single(result).WidgetType);
        Assert.Equal(expectedLimit, Assert.Single(limits));
    }

    [Fact]
    public async Task GetWidgetsForUser_LayoutCarriesTheWidgetsNativeParameters()
    {
        // PERF-03.c: the client reads a native section with the values its server widget probed with.
        const string widgetType = "native-latest";
        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.DefaultDisplayName).Returns(widgetType);
        mock.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>())).Returns(() => mock.Object);
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>())).ReturnsAsync(new WidgetResult([], 5));
        mock.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = widgetType, LimitFactor = 10, MaxPerSeries = 2 });
        var service = BuildService([mock.Object], [new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = 1 }]);

        var descriptor = Assert.Single((await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections);

        Assert.Equal(10, descriptor.LimitFactor);
        Assert.Equal(2, descriptor.MaxPerSeries);
    }

    // -------------------------------------------------------------------------
    // Session cache and pending personalization (F-03)
    // -------------------------------------------------------------------------

    [Fact]
    public async Task GetWidgetsForUser_PendingPersonalizationServed_LayoutNotCachedUntilReady()
    {
        const string widgetType = "any-widget";
        var userId = Guid.NewGuid();
        var pendingState = new Mock<IPersonalizationState>();
        pendingState.SetupSequence(s => s.TakePendingServed(userId)).Returns(true).Returns(false);

        var service = BuildService(
            registeredWidgets: [MakeWidget(widgetType, totalRecordCount: 10)],
            globalWidgets: [new WidgetConfig { WidgetType = widgetType, Enabled = true, MinItems = 1, Order = 0 }],
            personalizationState: pendingState.Object);
        var ttl = TimeSpan.FromMinutes(15);

        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        Assert.False(_sessionCache.TryGet(userId, "en", ttl, out _, out _));

        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        Assert.True(_sessionCache.TryGet(userId, "en", ttl, out _, out _));
    }

    [Fact]
    public async Task GetWidgetItems_KnownWidget_ReturnsResult()
    {
        const string widgetType = "known";
        var widget = MakeWidget(widgetType, totalRecordCount: 5);

        var service = BuildService(registeredWidgets: [widget], globalWidgets: []);

        var result = await service.GetWidgetItems(
            Guid.NewGuid(), widgetType, additionalData: null, sectionKey: null,
            startIndex: 0, limit: 20, CancellationToken.None);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task GetWidgetItems_UnknownWidget_ReturnsNull()
    {
        var service = BuildService(registeredWidgets: [], globalWidgets: []);

        var result = await service.GetWidgetItems(
            Guid.NewGuid(), "ghost", additionalData: null, sectionKey: null,
            startIndex: 0, limit: 20, CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task GetWidgetItems_FailedProjection_ReturnsEmptyLikeAFailedRead()
    {
        // The DTOs are built after the widget returned its page (PERF-03.a): a projection that
        // throws must not escape as an unhandled error of the section request.
        var widget = MakeWidget("projection", totalRecordCount: 1);
        Mock.Get(widget)
            .Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => WidgetResult.Defer(1, 1, () => throw new InvalidOperationException("dto")));
        var service = BuildService(registeredWidgets: [widget], globalWidgets: []);

        var result = await service.GetWidgetItems(
            Guid.NewGuid(), "projection", additionalData: null, sectionKey: null,
            startIndex: 0, limit: 20, CancellationToken.None);

        Assert.Same(WidgetResult.Empty, result);
    }

    [Fact]
    public async Task GetWidgetItems_BinaryMismatch_TellsTheAdministratorOncePerWidgetType()
    {
        // COMPAT-01.a: a 10.11 build on a Jellyfin 12 server fails every section with a
        // MissingMethodException, answered as an empty section; the dashboard activity log says why.
        var activity = new Mock<IActivityManager>();
        var logged = new List<ActivityLog>();
        activity.Setup(a => a.CreateAsync(It.IsAny<ActivityLog>()))
            .Callback<ActivityLog>(logged.Add)
            .Returns(Task.CompletedTask);
        var mismatch = MakeWidget("mismatch", totalRecordCount: 1);
        Mock.Get(mismatch)
            .Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new MissingMethodException("IDtoService", "GetBaseItemDtos"));
        var failing = MakeWidget("failing", totalRecordCount: 1);
        Mock.Get(failing)
            .Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("data"));
        var service = BuildService(registeredWidgets: [mismatch, failing], globalWidgets: [], activityManager: activity.Object);

        foreach (var widgetType in new[] { "mismatch", "mismatch", "failing" })
        {
            var result = await service.GetWidgetItems(
                Guid.NewGuid(), widgetType, additionalData: null, sectionKey: null,
                startIndex: 0, limit: 20, CancellationToken.None);
            Assert.Same(WidgetResult.Empty, result);
        }

        var entry = Assert.Single(logged);
        Assert.Contains("mismatch", entry.Name, StringComparison.Ordinal);
        Assert.Equal(Microsoft.Extensions.Logging.LogLevel.Error, entry.LogSeverity);
        Assert.Contains(nameof(MissingMethodException), entry.ShortOverview, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetWidgetItems_ActivityLogFails_AnswersEmptyAndTriesAgainAtTheNextFailure()
    {
        var activity = new Mock<IActivityManager>();
        activity.SetupSequence(a => a.CreateAsync(It.IsAny<ActivityLog>()))
            .ThrowsAsync(new InvalidOperationException("db"))
            .Returns(Task.CompletedTask);
        var mismatch = MakeWidget("mismatch", totalRecordCount: 1);
        Mock.Get(mismatch)
            .Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TypeLoadException("gone"));
        var service = BuildService(registeredWidgets: [mismatch], globalWidgets: [], activityManager: activity.Object);

        for (var read = 0; read < 3; read++)
        {
            var result = await service.GetWidgetItems(
                Guid.NewGuid(), "mismatch", additionalData: null, sectionKey: null,
                startIndex: 0, limit: 20, CancellationToken.None);
            Assert.Same(WidgetResult.Empty, result);
        }

        activity.Verify(a => a.CreateAsync(It.IsAny<ActivityLog>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetWidgetsForUser_ProbeHitsAWrappedMismatch_TellsTheAdministrator()
    {
        // A widget whose own query fails on a mismatched Jellyfin is left out of the layout: the client
        // never reads its section, so the layout probe reports it (R11 of COMPAT-01.a).
        var activity = new Mock<IActivityManager>();
        var logged = new List<ActivityLog>();
        activity.Setup(a => a.CreateAsync(It.IsAny<ActivityLog>())).Callback<ActivityLog>(logged.Add).Returns(Task.CompletedTask);
        var widget = MakeWidget("probe-mismatch", totalRecordCount: 10);
        Mock.Get(widget)
            .Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new AggregateException(new TypeInitializationException("Widget", new MissingFieldException("Video", "PrimaryVersionId"))));
        var service = BuildService(
            registeredWidgets: [widget],
            globalWidgets: [new WidgetConfig { WidgetType = "probe-mismatch", Enabled = true, MinItems = 1, Order = 0 }],
            activityManager: activity.Object);

        var sections = (await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", CancellationToken.None)).Sections;

        Assert.Empty(sections);
        var entry = Assert.Single(logged);
        Assert.Contains("probe-mismatch", entry.Name, StringComparison.Ordinal);
        Assert.Equal(nameof(MissingFieldException), entry.ShortOverview);
    }

    [Fact]
    public void FindMismatch_UnwrapsAggregatesAndInnerExceptions_IgnoresOtherFailures()
    {
        var missing = new MissingMethodException("IDtoService", "GetBaseItemDtos");
        Assert.Same(missing, BinaryMismatchReporter.FindMismatch(new System.Reflection.TargetInvocationException(new TypeInitializationException("W", missing))));
        Assert.Same(missing, BinaryMismatchReporter.FindMismatch(new AggregateException(new InvalidOperationException("a"), missing)));
        Assert.Null(BinaryMismatchReporter.FindMismatch(new AggregateException(new InvalidOperationException("a"))));
        Assert.Null(BinaryMismatchReporter.FindMismatch(new InvalidOperationException("data", new TimeoutException())));
    }

    [Fact]
    public async Task GetWidgetItems_TwoRowsSameType_ForwardsOwnInstanceExtraParams()
    {
        const string widgetType = "jux.connected.discover-movies";
        WidgetPayload? capturedPayload = null;

        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Callback<WidgetPayload, CancellationToken>((payload, _) => capturedPayload = payload)
            .ReturnsAsync(new WidgetResult([], 0));

        var service = BuildService(
            registeredWidgets: [mock.Object],
            globalWidgets:
            [
                new WidgetConfig
                {
                    WidgetType = widgetType,
                    Enabled = true,
                    Order = 0,
                    ExtraParams =
                    [
                        new WidgetExtraParam { Key = "value", Value = "instance-a" },
                        new WidgetExtraParam { Key = "sortBy", Value = "popularity.desc" }
                    ]
                },
                new WidgetConfig
                {
                    WidgetType = widgetType,
                    Enabled = true,
                    Order = 10,
                    ExtraParams =
                    [
                        new WidgetExtraParam { Key = "value", Value = "instance-b" },
                        new WidgetExtraParam { Key = "sortBy", Value = "vote_average.desc" }
                    ]
                }
            ]);

        await service.GetWidgetItems(
            Guid.NewGuid(), widgetType, additionalData: "instance-b", sectionKey: null,
            startIndex: 0, limit: 20, CancellationToken.None);

        Assert.NotNull(capturedPayload);
        Assert.Equal("vote_average.desc", capturedPayload!.ExtraParams!["sortBy"]);
    }

    // KTW-01.a: the Section endpoint reads a featured row the way the layout probe does (DEC-P11-4).
    [Theory]
    [InlineData(null, true, 8)]
    [InlineData(false, false, 0)]
    public async Task GetWidgetItems_FeaturedRowWithFeaturedMinRating_ReachesTheWidgetWhenItCanFeature(
        bool? canFeature, bool expectedFeatured, int expectedMinRating)
    {
        const string widgetType = "jux.admin.genre";
        WidgetPayload? capturedPayload = null;
        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = widgetType, CanFeature = canFeature });
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Callback<WidgetPayload, CancellationToken>((payload, _) => capturedPayload = payload)
            .ReturnsAsync(new WidgetResult([], 0));
        var service = BuildService(
            registeredWidgets: [mock.Object],
            globalWidgets: [new WidgetConfig { WidgetType = widgetType, Enabled = true, Featured = true, FeaturedMinRating = 8 }]);

        await service.GetWidgetItems(
            Guid.NewGuid(), widgetType, additionalData: null, sectionKey: null,
            startIndex: 0, limit: 20, CancellationToken.None);

        Assert.Equal((expectedFeatured, expectedMinRating), (capturedPayload?.Featured, capturedPayload?.FeaturedMinRating));
    }

    // -------------------------------------------------------------------------
    // Layout expiry (PERF-01): an expired layout is served while one rebuild runs in the background
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Sections_SessionTtlMinutes_IsHowLongALayoutIsReused()
    {
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        var probes = 0;
        var widget = new Mock<IWidget>();
        widget.Setup(w => w.WidgetType).Returns("ttl");
        widget.Setup(w => w.DefaultDisplayName).Returns("ttl");
        widget.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>()))
            .Returns(() => widget.Object);
        widget.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = "ttl" });
        widget.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Interlocked.Increment(ref probes);
                return Task.FromResult(new WidgetResult([], 10));
            });
        var service = BuildService(
            [widget.Object],
            [new WidgetConfig { WidgetType = "ttl", Enabled = true, MinItems = 1 }],
            sessionCache: sessionCache,
            cache: new CacheConfig { SessionTtlMinutes = 5 });
        var userId = Guid.NewGuid();

        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        clock.UtcNowValue += TimeSpan.FromMinutes(4);
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        Assert.Equal(1, probes);

        clock.UtcNowValue += TimeSpan.FromMinutes(2);
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        await service.WhenIdleForTesting();
        Assert.Equal(2, probes);
    }

    [Fact]
    public async Task Sections_AfterTtl_ServesPreviousLayoutAndRebuildsOnce()
    {
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        using var rebuildGate = new ManualResetEventSlim(false);
        var probes = 0;

        // The first build finds items; the rebuild finds none, so its layout is told apart by being
        // empty. The rebuild probe is held until both stale reads are done.
        var widget = new Mock<IWidget>();
        widget.Setup(w => w.WidgetType).Returns("ttl");
        widget.Setup(w => w.DefaultDisplayName).Returns("ttl");
        widget.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>()))
            .Returns(() => widget.Object);
        widget.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = "ttl" });
        widget.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                var probe = Interlocked.Increment(ref probes);
                if (probe > 1)
                {
                    rebuildGate.Wait(TimeSpan.FromSeconds(5));
                }

                return Task.FromResult(new WidgetResult([], probe == 1 ? 10 : 0));
            });
        var service = BuildService(
            [widget.Object],
            [new WidgetConfig { WidgetType = "ttl", Enabled = true, MinItems = 1 }],
            sessionCache: sessionCache);
        var userId = Guid.NewGuid();

        var first = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        Assert.Single(first.Sections);

        clock.UtcNowValue += TimeSpan.FromMinutes(16);
        try
        {
            var stale = await Task.Run(() => service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(2));
            var staleAgain = await Task.Run(() => service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Single(stale.Sections);
            Assert.Single(staleAgain.Sections);
        }
        finally
        {
            rebuildGate.Set();
        }

        await service.WhenIdleForTesting();
        var rebuilt = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);

        Assert.Empty(rebuilt.Sections);
        Assert.Equal(2, Volatile.Read(ref probes));
    }

    [Fact]
    public async Task Sections_PagesAroundAStaleRebuild_ComeFromTwoLayouts()
    {
        // R11.a, verdict kept (DEC-P07-12): page 0 of an expired layout is served stale and queues the
        // rebuild, so page 1, loaded on scroll, is cut from the new layout. Here the first section went
        // empty meanwhile: the new layout starts one section earlier and section 20 is never shown.
        // Only a layout of more than 20 sections pages at all (7 enabled by default, 16 at most).
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        var firstEmpty = false;
        var types = Enumerable.Range(0, 22).Select(i => $"w{i:D2}").ToArray();
        var widgets = types.Select(t => MakeCountingWidget(t, () => t == "w00" && Volatile.Read(ref firstEmpty) ? 0 : 10)).ToArray();
        var rows = types.Select((t, i) => new WidgetConfig { WidgetType = t, Enabled = true, MinItems = 1, Order = i }).ToArray();
        var service = BuildService(widgets, rows, sessionCache: sessionCache);
        var userId = Guid.NewGuid();
        Assert.Equal(20, (await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)).Sections.Count);

        clock.UtcNowValue += TimeSpan.FromMinutes(16);
        Volatile.Write(ref firstEmpty, true);
        var page0 = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        await service.WhenIdleForTesting();
        var page1 = await service.GetWidgetsForUser(userId, page: 1, lang: "en", CancellationToken.None);

        Assert.Equal(types[..20], page0.Sections.Select(s => s.WidgetType));
        Assert.Equal(["w21"], page1.Sections.Select(s => s.WidgetType));
    }

    [Fact]
    public async Task Sections_SimultaneousMisses_BuildOnce()
    {
        // PERF-01.b: ten requests arriving while the first build of a layout runs share that build.
        using var gate = new ManualResetEventSlim(false);
        var probes = 0;
        var widget = MakeCountingWidget("miss", () =>
        {
            Interlocked.Increment(ref probes);
            gate.Wait(TimeSpan.FromSeconds(5));
            return 10;
        });
        var service = BuildService([widget], [new WidgetConfig { WidgetType = "miss", Enabled = true, MinItems = 1 }]);
        var userId = Guid.NewGuid();

        var requests = Enumerable.Range(0, 10)
            .Select(_ => Task.Run(() => service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)))
            .ToList();
        await Task.Delay(200);
        gate.Set();
        var pages = await Task.WhenAll(requests);

        Assert.All(pages, p => Assert.Single(p.Sections));
        Assert.Equal(1, Volatile.Read(ref probes));
    }

    [Fact]
    public async Task Sections_MissAfterClear_DoesNotJoinTheBuildStartedBefore()
    {
        // R11: a build that started before a configuration change reads the old configuration, so the
        // first request after the change must start its own build instead of being served that one.
        using var sessionCache = new SessionCache(new ManualTimeProvider());
        using var firstBuildStarted = new ManualResetEventSlim(false);
        using var gate = new ManualResetEventSlim(false);
        var probes = 0;
        var widget = MakeCountingWidget("after-clear", () =>
        {
            if (Interlocked.Increment(ref probes) == 1)
            {
                firstBuildStarted.Set();
                gate.Wait(TimeSpan.FromSeconds(5));
                return 0;
            }

            return 10;
        });
        var service = BuildService([widget], [new WidgetConfig { WidgetType = "after-clear", Enabled = true, MinItems = 1 }], sessionCache: sessionCache);
        var userId = Guid.NewGuid();

        try
        {
            var before = Task.Run(() => service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None));
            Assert.True(firstBuildStarted.Wait(TimeSpan.FromSeconds(5)));
            sessionCache.Clear();

            var after = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(2));

            Assert.Single(after.Sections);
            gate.Set();
            Assert.Empty((await before).Sections);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public async Task Sections_ClearDuringRebuild_DropsTheRebuiltLayout()
    {
        // PERF-01.c: a rebuild that started before a configuration change must not store a layout
        // built from the old configuration.
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        using var rebuildStarted = new ManualResetEventSlim(false);
        using var gate = new ManualResetEventSlim(false);
        var probes = 0;
        var widget = MakeCountingWidget("clear", () =>
        {
            if (Interlocked.Increment(ref probes) > 1)
            {
                rebuildStarted.Set();
                gate.Wait(TimeSpan.FromSeconds(5));
            }

            return 10;
        });
        var service = BuildService([widget], [new WidgetConfig { WidgetType = "clear", Enabled = true, MinItems = 1 }], sessionCache: sessionCache);
        var userId = Guid.NewGuid();
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);

        clock.UtcNowValue += TimeSpan.FromMinutes(16);
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        Assert.True(rebuildStarted.Wait(TimeSpan.FromSeconds(5)));
        sessionCache.Clear();
        gate.Set();
        await service.WhenIdleForTesting();

        Assert.False(sessionCache.TryGet(userId, "en", TimeSpan.FromMinutes(15), out _, out _));
    }

    [Fact]
    public async Task Sections_PendingScoring_IsNotCachedNorServedStale()
    {
        // PERF-01.c: a background rebuild made while the user's first scoring is pending is not stored,
        // so the layout served past the TTL stays the last complete one, and the next read queues a
        // rebuild again.
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        var userId = Guid.NewGuid();
        var pendingState = new Mock<IPersonalizationState>();
        pendingState.SetupSequence(s => s.TakePendingServed(userId)).Returns(false).Returns(true).Returns(false);
        var probes = 0;
        var widget = MakeCountingWidget("pending", () => Interlocked.Increment(ref probes) == 1 ? 10 : 0);
        var service = BuildService(
            [widget],
            [new WidgetConfig { WidgetType = "pending", Enabled = true, MinItems = 1 }],
            personalizationState: pendingState.Object,
            sessionCache: sessionCache);
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);

        clock.UtcNowValue += TimeSpan.FromMinutes(16);
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        await service.WhenIdleForTesting();
        var afterPendingRebuild = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        await service.WhenIdleForTesting();

        Assert.Single(afterPendingRebuild.Sections);
        Assert.Equal(3, Volatile.Read(ref probes));
        Assert.True(sessionCache.TryGet(userId, "en", TimeSpan.FromMinutes(15), out var stored, out var expired));
        Assert.Empty(stored!);
        Assert.False(expired);
    }

    [Fact]
    public async Task Sections_RebuildQueueFull_ServesExpiredWithoutQueueing()
    {
        // PERF-01.a: at most 8 expired layouts wait for their rebuild, like the scoring queue; the
        // ninth is served expired and queues nothing.
        var clock = new ManualTimeProvider();
        using var sessionCache = new SessionCache(clock);
        using var gate = new ManualResetEventSlim(true);
        var probes = 0;
        var widget = MakeCountingWidget("queue", () =>
        {
            Interlocked.Increment(ref probes);
            gate.Wait(TimeSpan.FromSeconds(5));
            return 10;
        });
        var service = BuildService([widget], [new WidgetConfig { WidgetType = "queue", Enabled = true, MinItems = 1 }], sessionCache: sessionCache);
        var users = Enumerable.Range(0, 9).Select(_ => Guid.NewGuid()).ToList();
        foreach (var user in users)
        {
            await service.GetWidgetsForUser(user, page: 0, lang: "en", CancellationToken.None);
        }

        clock.UtcNowValue += TimeSpan.FromMinutes(16);
        gate.Reset();
        foreach (var user in users)
        {
            Assert.Single((await service.GetWidgetsForUser(user, page: 0, lang: "en", CancellationToken.None)).Sections);
        }

        gate.Set();
        await service.WhenIdleForTesting();

        Assert.Equal(9 + 8, Volatile.Read(ref probes));
        Assert.True(sessionCache.TryGet(users[8], "en", TimeSpan.FromMinutes(15), out _, out var lastExpired));
        Assert.True(lastExpired);
    }

    // -------------------------------------------------------------------------
    // Section results (PERF-03.b, PERF-06.a): the probe's page is the section's first page, and a
    // section read again within the layout TTL is not read from its widget again
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Section_AfterLayoutBuild_IsServedFromTheProbe()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService([MakeSectionWidget("probed", payloads)], [new WidgetConfig { WidgetType = "probed", Enabled = true, MinItems = 1, MaxItems = 7 }]);
        var userId = Guid.NewGuid();

        var descriptor = Assert.Single((await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)).Sections);
        var section = await service.GetWidgetItems(userId, descriptor.WidgetType, descriptor.AdditionalData, descriptor.SectionKey, 0, descriptor.MaxItems, CancellationToken.None);

        Assert.Equal(7, Assert.Single(payloads).Limit);
        Assert.Equal(7, section!.Items.Count);
        Assert.All(section.Items, item => Assert.Equal("read 1", item.Name));
    }

    [Fact]
    public async Task Section_ReadTwice_ReadsItsWidgetOnce()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService([MakeSectionWidget("twice", payloads)], [new WidgetConfig { WidgetType = "twice", Enabled = true, MaxItems = 7 }]);
        var userId = Guid.NewGuid();

        await service.GetWidgetItems(userId, "twice", null, null, 0, 7, CancellationToken.None);
        var second = await service.GetWidgetItems(userId, "twice", null, null, 0, 7, CancellationToken.None);

        Assert.Single(payloads);
        Assert.All(second!.Items, item => Assert.Equal("read 1", item.Name));
    }

    [Fact]
    public async Task Section_OtherPageOrUser_IsReadFromItsWidget()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService([MakeSectionWidget("pages", payloads)], [new WidgetConfig { WidgetType = "pages", Enabled = true, MaxItems = 7 }]);
        var userId = Guid.NewGuid();

        await service.GetWidgetItems(userId, "pages", null, null, 0, 7, CancellationToken.None);
        var otherPage = await service.GetWidgetItems(userId, "pages", null, null, 3, 4, CancellationToken.None);
        var otherUser = await service.GetWidgetItems(Guid.NewGuid(), "pages", null, null, 0, 7, CancellationToken.None);

        Assert.Equal([(0, 7), (3, 4), (0, 7)], payloads.Select(p => (p.StartIndex, p.Limit)));
        Assert.All(otherPage!.Items, item => Assert.Equal("read 2", item.Name));
        Assert.All(otherUser!.Items, item => Assert.Equal("read 3", item.Name));
    }

    [Fact]
    public async Task Section_AfterConfigurationChangeOrUserInvalidation_IsReadAgain()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService([MakeSectionWidget("fresh", payloads)], [new WidgetConfig { WidgetType = "fresh", Enabled = true, MaxItems = 7 }]);
        var userId = Guid.NewGuid();

        await service.GetWidgetItems(userId, "fresh", null, null, 0, 7, CancellationToken.None);
        _sessionCache.Clear();
        await service.GetWidgetItems(userId, "fresh", null, null, 0, 7, CancellationToken.None);
        service.InvalidateUser(userId);
        var last = await service.GetWidgetItems(userId, "fresh", null, null, 0, 7, CancellationToken.None);

        Assert.Equal(3, payloads.Count);
        Assert.All(last!.Items, item => Assert.Equal("read 3", item.Name));
    }

    // -------------------------------------------------------------------------
    // Grouped answer (PERF-09, DR-034): Sections?include=rows carries the first page of the rows already
    // kept in memory, and never reads a widget for the others
    // -------------------------------------------------------------------------

    [Fact]
    public async Task Sections_WithRows_CarriesTheFirstPageTheProbeKept()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService([MakeSectionWidget("grouped", payloads)], [new WidgetConfig { WidgetType = "grouped", Enabled = true, MinItems = 1, MaxItems = 7 }]);
        var userId = Guid.NewGuid();

        var page = await service.GetWidgetsForUser(userId, page: 0, lang: "en", includeRows: true, CancellationToken.None);
        var descriptor = Assert.Single(page.Sections);
        var section = await service.GetWidgetItems(userId, descriptor.WidgetType, descriptor.AdditionalData, descriptor.SectionKey, 0, descriptor.MaxItems, CancellationToken.None);

        var row = Assert.Single(page.Rows!);
        Assert.Equal(WidgetService.RowKeyOf(descriptor), row.Key);
        Assert.Equal(7, row.Value.Items.Count);
        Assert.Same(section, row.Value);
        Assert.Single(payloads);
    }

    [Fact]
    public async Task Sections_WithoutRows_AnswersAsBefore()
    {
        var service = BuildService([MakeSectionWidget("plain", [])], [new WidgetConfig { WidgetType = "plain", Enabled = true, MinItems = 1 }]);
        var userId = Guid.NewGuid();

        var plain = await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        var laterPage = await service.GetWidgetsForUser(userId, page: 1, lang: "en", includeRows: true, CancellationToken.None);

        Assert.Null(plain.Rows);
        Assert.Null(laterPage.Rows);
        Assert.DoesNotContain("Rows", System.Text.Json.JsonSerializer.Serialize(plain), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sections_WithRows_LeavesOutARowNotKeptOrStale_AndReadsNoWidget()
    {
        var payloads = new List<WidgetPayload>();
        var service = BuildService(
            [MakeSectionWidget("replaced", payloads), MakeSectionWidget("stale", payloads), MakeSectionWidget("kept", payloads)],
            [
                new WidgetConfig { WidgetType = "replaced", Enabled = true, MinItems = 1, MaxItems = 7, Order = 0 },
                new WidgetConfig { WidgetType = "stale", Enabled = true, MinItems = 1, MaxItems = 7, Order = 1 },
                new WidgetConfig { WidgetType = "kept", Enabled = true, MinItems = 1, MaxItems = 7, Order = 2 }
            ]);
        var userId = Guid.NewGuid();
        var sections = (await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None)).Sections;
        // Another page of the first row replaces the one the probe kept; the second row is marked stale (a playback end).
        await service.GetWidgetItems(userId, "replaced", null, sections[0].SectionKey, 3, 4, CancellationToken.None);
        _sectionResults[^1].MarkStale(userId, type => false);
        await service.GetWidgetItems(userId, "kept", null, sections[2].SectionKey, 0, 7, CancellationToken.None);
        await service.WhenIdleForTesting();
        var reads = payloads.Count;

        var page = await service.GetWidgetsForUser(userId, page: 0, lang: "en", includeRows: true, CancellationToken.None);

        Assert.Equal([WidgetService.RowKeyOf(sections[2])], page.Rows!.Keys);
        Assert.Equal(reads, payloads.Count);
    }

    [Fact]
    public async Task Sections_WithRows_LeavesOutNativelyReadRowsAndRowsPastTheFirstScreen()
    {
        var payloads = new List<WidgetPayload>();
        var widgets = Enumerable.Range(0, WidgetService.FirstScreenRows + 2)
            .Select(i => MakeSectionWidget($"row{i}", payloads, readNatively: i == 1))
            .ToArray();
        var rows = widgets.Select((w, i) => new WidgetConfig { WidgetType = w.WidgetType, Enabled = true, MinItems = 1, MaxItems = 7, Order = i }).ToArray();
        var service = BuildService(widgets, rows);
        var userId = Guid.NewGuid();
        // A natively read row keeps no probed page; one read through the Section route is kept, and still left out.
        await service.GetWidgetsForUser(userId, page: 0, lang: "en", CancellationToken.None);
        await service.GetWidgetItems(userId, "row1", null, null, 0, 7, CancellationToken.None);

        var page = await service.GetWidgetsForUser(userId, page: 0, lang: "en", includeRows: true, CancellationToken.None);

        var expected = page.Sections.Take(WidgetService.FirstScreenRows).Where(d => d.WidgetType != "row1").Select(WidgetService.RowKeyOf);
        Assert.Equal(expected, page.Rows!.Keys);
    }

    [Fact]
    public async Task Sections_WithRows_LeavesOutARowWhoseProjectionFails()
    {
        var failing = new Mock<IWidget>();
        failing.Setup(w => w.WidgetType).Returns("failing");
        failing.Setup(w => w.DefaultDisplayName).Returns("failing");
        failing.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>())).Returns(() => failing.Object);
        failing.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = "failing" });
        failing.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => WidgetResult.Defer(3, 3, () => throw new InvalidOperationException("projection")));
        var service = BuildService(
            [failing.Object, MakeSectionWidget("sound", [])],
            [
                new WidgetConfig { WidgetType = "failing", Enabled = true, MinItems = 1, MaxItems = 7, Order = 0 },
                new WidgetConfig { WidgetType = "sound", Enabled = true, MinItems = 1, MaxItems = 7, Order = 1 }
            ]);

        var page = await service.GetWidgetsForUser(Guid.NewGuid(), page: 0, lang: "en", includeRows: true, CancellationToken.None);

        Assert.Equal(2, page.Sections.Count);
        Assert.Equal([WidgetService.RowKeyOf(page.Sections[1])], page.Rows!.Keys);
    }

    /// <summary>A widget returning up to 10 items per read, each named after the read that produced it.</summary>
    private static IWidget MakeSectionWidget(string widgetType, List<WidgetPayload> payloads, bool readNatively = false)
    {
        var widget = new Mock<IWidget>();
        widget.Setup(w => w.WidgetType).Returns(widgetType);
        widget.Setup(w => w.DefaultDisplayName).Returns(widgetType);
        widget.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>()))
            .Returns(() => widget.Object);
        widget.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = widgetType, ReadNatively = readNatively });
        widget.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((WidgetPayload p, CancellationToken _) =>
            {
                int read;
                lock (payloads)
                {
                    payloads.Add(p);
                    read = payloads.Count;
                }

                var items = Enumerable.Range(0, Math.Min(p.Limit, 10)).Select(_ => new BaseItemDto { Name = $"read {read}" }).ToList();
                return new WidgetResult(items, items.Count);
            });
        return widget.Object;
    }

    private static IWidget MakeCountingWidget(string widgetType, Func<int> probe)
    {
        var widget = new Mock<IWidget>();
        widget.Setup(w => w.WidgetType).Returns(widgetType);
        widget.Setup(w => w.DefaultDisplayName).Returns(widgetType);
        widget.Setup(w => w.Resolve(It.IsAny<Guid>(), It.IsAny<WidgetInstanceConfig>(), It.IsAny<int>()))
            .Returns(() => widget.Object);
        widget.Setup(w => w.GetDescriptor()).Returns(new WidgetDescriptor { WidgetType = widgetType });
        widget.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Returns(() => Task.FromResult(new WidgetResult([], probe())));
        return widget.Object;
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------

    private WidgetService BuildService(
        IWidget[] registeredWidgets,
        WidgetConfig[] globalWidgets,
        ILocalizationService? localizationService = null,
        IPersonalizationState? personalizationState = null,
        SessionCache? sessionCache = null,
        CacheConfig? cache = null,
        IActivityManager? activityManager = null)
    {
        var registry = new WidgetRegistry();
        foreach (var w in registeredWidgets)
        {
            registry.Register(w);
        }

        _userConfigStoreMock
            .Setup(s => s.GetUserConfiguration(It.IsAny<Guid>()))
            .Returns((UserConfiguration?)null);

        var config = new PluginConfiguration { Widgets = globalWidgets, Cache = cache ?? new CacheConfig() };

        var mismatchReporter = new BinaryMismatchReporter(NullLogger<BinaryMismatchReporter>.Instance, activityManager);
        var layoutResolver = new WidgetLayoutResolver(
            registry,
            _userConfigStoreMock.Object,
            localizationService ?? new LocalizationService(new Dictionary<string, IReadOnlyDictionary<string, string>>()),
            () => config,
            NullLogger<WidgetLayoutResolver>.Instance,
            mismatchReporter);

        var sectionResults = new SectionResultCache(sessionCache ?? _sessionCache);
        _sectionResults.Add(sectionResults);

        return TestWidgetServices.Create(
            registry,
            sessionCache ?? _sessionCache,
            layoutResolver,
            () => config,
            personalizationState,
            sectionResults,
            mismatchReporter);
    }

    private static IWidget MakeWidget(string widgetType, int totalRecordCount)
    {
        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.DefaultDisplayName).Returns(widgetType);

        mock.Setup(w => w.Resolve(
                It.IsAny<Guid>(),
                It.IsAny<WidgetInstanceConfig>(),
                It.IsAny<int>()))
            .Returns(() => mock.Object);

        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new WidgetResult([], totalRecordCount));

        mock.Setup(w => w.GetDescriptor())
            .Returns(new WidgetDescriptor { WidgetType = widgetType });

        return mock.Object;
    }

    // -------------------------------------------------------------------------
    // HasMore (TODO_V4.md 2.3: the home lazy loader stops on it instead of fetching empty pages)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(14, 0, 14, false)]
    [InlineData(20, 0, 20, false)]
    [InlineData(21, 0, 20, true)]
    [InlineData(21, 1, 1, false)]
    [InlineData(14, 1, 0, false)]
    public void Paginate_ReportsWhetherALaterPageExists(int total, int page, int expectedCount, bool expectedHasMore)
    {
        var all = Enumerable.Range(0, total).Select(i => new WidgetDescriptor { WidgetType = "w" + i, Order = i }).ToList();

        var result = WidgetService.Paginate(all, page);

        Assert.Equal(expectedCount, result.Sections.Count);
        Assert.Equal(expectedHasMore, result.HasMore);
    }

    public void Dispose()
    {
        _sectionResults.ForEach(c => c.Dispose());
        _sessionCache.Dispose();
    }

    [Theory]
    [InlineData(100000, 0, 7, 0)]
    [InlineData(0, -5, 1, 0)]
    [InlineData(5, 3, 5, 3)]
    public async Task GetWidgetItems_BoundsLimitByMaxItemsAndStartIndexAtZero(int limit, int startIndex, int expectedLimit, int expectedStart)
    {
        const string widgetType = "jux.test.bounded";
        WidgetPayload? captured = null;
        var mock = new Mock<IWidget>();
        mock.Setup(w => w.WidgetType).Returns(widgetType);
        mock.Setup(w => w.GetItemsAsync(It.IsAny<WidgetPayload>(), It.IsAny<CancellationToken>()))
            .Callback<WidgetPayload, CancellationToken>((payload, _) => captured = payload)
            .ReturnsAsync(new WidgetResult([], 0));
        var service = BuildService(
            registeredWidgets: [mock.Object],
            globalWidgets: [new WidgetConfig { WidgetType = widgetType, Enabled = true, MaxItems = 7 }]);

        await service.GetWidgetItems(Guid.NewGuid(), widgetType, additionalData: null, sectionKey: null, startIndex, limit, CancellationToken.None);

        Assert.Equal(expectedLimit, captured!.Limit);
        Assert.Equal(expectedStart, captured.StartIndex);
    }
}
