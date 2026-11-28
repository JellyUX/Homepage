using System.IO;
using System.Xml.Serialization;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Rewards;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests;

public sealed class PluginValidationTests
{
    // Rows the V10-to-V11 tier appends to every configuration migrated from an earlier tier
    // (TODO_V4.md 9.1, F-61): the two disabled local library presets.
    private const int LocalPresets = 2;

    // Seasonal presets since TODO_V4.md 9.2 (F-60), of which 3 are new: tier 6 appends all of them to an
    // older configuration, tier 11 appends the new ones to a configuration from tier 6 to 10.
    private const int SeasonalPresets = 7;
    private const int NewSeasonalPresets = 3;

    [Fact]
    public void ValidateConfiguration_ClampsCacheValues()
    {
        var config = new PluginConfiguration
        {
            Cache = new CacheConfig { SessionTtlMinutes = 0, TMDbRefreshIntervalHours = 0 }
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(1, config.Cache.SessionTtlMinutes);
        Assert.Equal(1, config.Cache.TMDbRefreshIntervalHours);
    }

    [Theory]
    [InlineData(0, 6)]
    [InlineData(5, 6)]
    [InlineData(48, 48)]
    [InlineData(500, 168)]
    public void ValidateConfiguration_ClampsTheDeferredFreshnessToSixHoursAWeek(int hours, int expected)
    {
        var config = new PluginConfiguration { Cache = new CacheConfig { DeferredFreshnessHours = hours } };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(expected, config.Cache.DeferredFreshnessHours);
    }

    [Fact]
    public void ValidateConfiguration_ClampsWidgetItemAndInstanceRanges()
    {
        var config = new PluginConfiguration
        {
            Widgets =
            [
                new WidgetConfig
                {
                    WidgetType = "jux.admin.genre",
                    MinItems = -5,
                    MaxItems = 0,
                    MinInstances = 0,
                    MaxInstances = 0
                }
            ]
        };

        Plugin.ValidateConfiguration(config);

        var widget = config.Widgets[0];
        Assert.Equal(0, widget.MinItems);
        Assert.Equal(1, widget.MaxItems);
        Assert.True(widget.MinItems <= widget.MaxItems);
        Assert.Equal(1, widget.MinInstances);
        Assert.Equal(1, widget.MaxInstances);
        Assert.True(widget.MinInstances <= widget.MaxInstances);
    }

    [Fact]
    public void ValidateConfiguration_ClampsMinItemsAboveMaxItemsDownToMaxItems()
    {
        var config = new PluginConfiguration
        {
            Widgets = [new WidgetConfig { WidgetType = "jux.admin.genre", MinItems = 50, MaxItems = 10 }]
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(10, config.Widgets[0].MinItems);
        Assert.Equal(10, config.Widgets[0].MaxItems);
    }

    [Fact]
    public void ValidateConfiguration_TrimsApiKeyAndNullsBlankValue()
    {
        var config = new PluginConfiguration { ApiKeys = new ApiKeysConfig { TMDb = "  abc123  " } };
        Plugin.ValidateConfiguration(config);
        Assert.Equal("abc123", config.ApiKeys.TMDb);

        var blankConfig = new PluginConfiguration { ApiKeys = new ApiKeysConfig { TMDb = "   " } };
        Plugin.ValidateConfiguration(blankConfig);
        Assert.Null(blankConfig.ApiKeys.TMDb);
    }

    [Fact]
    public void ValidateConfiguration_ClampsTMDbListPageCountsAndNormalizesRegion()
    {
        var config = new PluginConfiguration
        {
            TMDbLists = new TMDbListsConfig
            {
                TrendingMoviesPages = 99,
                TrendingShowsPages = 0,
                AiringTodayPages = 99,
                TopRatedMoviesPages = 0,
                TopRatedShowsPages = 99,
                NowPlayingMoviesPages = 0,
                NowPlayingRegion = "  fr  "
            }
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(5, config.TMDbLists.TrendingMoviesPages);
        Assert.Equal(1, config.TMDbLists.TrendingShowsPages);
        Assert.Equal(5, config.TMDbLists.AiringTodayPages);
        Assert.Equal(1, config.TMDbLists.TopRatedMoviesPages);
        Assert.Equal(5, config.TMDbLists.TopRatedShowsPages);
        Assert.Equal(1, config.TMDbLists.NowPlayingMoviesPages);
        Assert.Equal("FR", config.TMDbLists.NowPlayingRegion);
    }

    [Fact]
    public void MigrateConfiguration_FromTierEight_GivesEveryRowAKnownSortAndKeepsAValidOne()
    {
        var unsorted = new WidgetConfig { WidgetType = "jux.admin.genre", SortBy = null!, SortOrder = "Sideways" };
        var sorted = new WidgetConfig { WidgetType = "jux.admin.year", SortBy = WidgetSort.DateCreated, SortOrder = WidgetSort.Descending };
        var config = new PluginConfiguration { SchemaVersion = 8, Widgets = [unsorted, sorted] };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal((WidgetSort.SortName, WidgetSort.Ascending), (unsorted.SortBy, unsorted.SortOrder));
        Assert.Equal((WidgetSort.DateCreated, WidgetSort.Descending), (sorted.SortBy, sorted.SortOrder));
    }

    [Fact]
    public void MigrateConfiguration_FromTierTen_AppendsTheDisabledLocalPresetsOnce()
    {
        var existing = new WidgetConfig { WidgetType = "jux.local.top-rated", Enabled = true, ExtraParams = [new WidgetExtraParam { Key = "itemTypes", Value = "Series" }] };
        var config = new PluginConfiguration { SchemaVersion = 10, Widgets = [existing] };

        Plugin.MigrateConfiguration(config);
        config.SchemaVersion = 10;
        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(["jux.local.top-rated", "jux.local.recently-released"], config.Widgets.Select(w => w.WidgetType).Where(t => t.StartsWith("jux.local.", StringComparison.Ordinal)));
        Assert.Same(existing, config.Widgets[0]);
        var released = config.Widgets[1];
        Assert.False(released.Enabled);
        Assert.Equal("Movie", released.ExtraParams.Single(p => p.Key == "itemTypes").Value);
    }

    [Fact]
    public void MigrateConfiguration_FromTierTen_FiltersUnfilteredSeasonalPresetsOnlyAndAddsTheNewOnes()
    {
        static WidgetConfig Seasonal(string id, bool enabled, params (string Key, string Value)[] filters) => new()
        {
            WidgetType = "jux.connected.seasonal",
            Enabled = enabled,
            ExtraParams =
            [
                new WidgetExtraParam { Key = "value", Value = id },
                new WidgetExtraParam { Key = "startDate", Value = "10-01" },
                new WidgetExtraParam { Key = "endDate", Value = "10-31" },
                .. filters.Select(f => new WidgetExtraParam { Key = f.Key, Value = f.Value })
            ]
        };
        var halloween = Seasonal(SeasonalWidgetDefaults.HalloweenId.ToString(), enabled: true);
        var christmas = Seasonal(SeasonalWidgetDefaults.ChristmasId.ToString(), enabled: false, ("genre", "Family"));
        var custom = Seasonal(Guid.NewGuid().ToString(), enabled: true);
        var valentines = Seasonal(SeasonalWidgetDefaults.ValentinesId.ToString(), enabled: false);
        var newYear = Seasonal(SeasonalWidgetDefaults.NewYearId.ToString(), enabled: false);
        var config = new PluginConfiguration { SchemaVersion = 10, Widgets = [halloween, christmas, custom, valentines, newYear] };

        Plugin.MigrateConfiguration(config);
        config.SchemaVersion = 10;
        Plugin.MigrateConfiguration(config);

        static string? Param(WidgetConfig w, string key) => w.ExtraParams.SingleOrDefault(e => e.Key == key)?.Value;
        Assert.True(halloween.Enabled);
        Assert.Equal("halloween", Param(halloween, "tag"));
        Assert.Equal(("10-01", "10-31"), (halloween.StartDate, halloween.EndDate));
        Assert.Equal(("Family", null), (Param(christmas, "genre"), Param(christmas, "tag")));
        Assert.Equal((null, null), (Param(custom, "genre"), Param(custom, "tag")));
        Assert.Equal("valentine's day", Param(valentines, "tag"));
        Assert.Equal("new year's eve", Param(newYear, "tag"));

        var added = config.Widgets.Where(w => w.WidgetType == "jux.connected.seasonal").Skip(5).ToList();
        Assert.Equal(
            [SeasonalWidgetDefaults.HalloweenHorrorId.ToString(), SeasonalWidgetDefaults.HalloweenThrillerId.ToString(), SeasonalWidgetDefaults.ValentinesRomanceId.ToString()],
            added.Select(w => Param(w, "value")));
        Assert.All(added, w => Assert.False(w.Enabled));
        Assert.Equal("Horror|Horreur", Param(added[0], "genre"));
    }

    [Fact]
    public void MigrateConfiguration_FromTierTen_NamesAPresetByItsKeyUnlessTheAdminRenamedIt()
    {
        static WidgetConfig Preset(Guid id, string name) => new()
        {
            WidgetType = "jux.connected.seasonal",
            CustomDisplayName = name,
            ExtraParams = [new WidgetExtraParam { Key = "value", Value = id.ToString() }, new WidgetExtraParam { Key = "tag", Value = "x" }]
        };
        var halloween = Preset(SeasonalWidgetDefaults.HalloweenId, "Halloween");
        var christmas = Preset(SeasonalWidgetDefaults.ChristmasId, "Our Christmas");
        var config = new PluginConfiguration { SchemaVersion = 10, Widgets = [halloween, christmas] };

        Plugin.MigrateConfiguration(config);
        config.SchemaVersion = 10;
        Plugin.MigrateConfiguration(config);

        Assert.Null(halloween.CustomDisplayName);
        Assert.Equal("jux.seasonal.halloween", Assert.Single(halloween.ExtraParams, e => e.Key == "nameKey").Value);
        Assert.Equal("Our Christmas", christmas.CustomDisplayName);
        Assert.DoesNotContain(christmas.ExtraParams, e => e.Key == "nameKey");
    }

    [Fact]
    public void MigrateConfiguration_FreshInstall_EndsWithTheLocalPresetsDisabled()
    {
        var config = new PluginConfiguration();

        Plugin.MigrateConfiguration(config);

        var local = config.Widgets.Where(w => w.WidgetType.StartsWith("jux.local.", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, local.Count);
        Assert.All(local, w => Assert.False(w.Enabled));
    }

    [Fact]
    public void MigrateConfiguration_NoOpForCurrentSchemaVersion_DoesNotThrow()
    {
        var config = new PluginConfiguration { SchemaVersion = 11 };

        var exception = Record.Exception(() => Plugin.MigrateConfiguration(config));

        Assert.Null(exception);
        Assert.Equal(12, config.SchemaVersion);
        Assert.Empty(config.Widgets);
    }

    [Fact]
    public void MigrateConfiguration_PersonalizedRowWithMaxInstancesGreaterThanOne_ExplodesIntoIndependentRows()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 1,
            Widgets =
            [
                new WidgetConfig
                {
                    WidgetType = "jux.personalized.favorite-genre",
                    CustomDisplayName = "My Genres",
                    Order = 20,
                    MaxInstances = 3,
                    ExtraParams = [new WidgetExtraParam { Key = "excludeWatched", Value = "false" }]
                }
            ]
        };

        Plugin.MigrateConfiguration(config);

        // Starting below the V1->V2 (fan-out), V2->V3 (append Watchlist widget), V5->V6 (append
        // seasonal presets), and V6->V7 (append Recently Added Episodes) thresholds, all four
        // migrations apply in order -- the fan-out first (3 rows), then the Watchlist widget row (4),
        // then the four seasonal preset rows (8), then the Recently Added Episodes row (9 total).
        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(9 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);

        Assert.Equal("jux.personalized.favorite-genre", config.Widgets[0].WidgetType);
        Assert.Equal("My Genres", config.Widgets[0].CustomDisplayName);
        Assert.Equal(20, config.Widgets[0].Order);
        Assert.Equal(1, config.Widgets[0].MaxInstances);
        Assert.Single(config.Widgets[0].ExtraParams);

        Assert.Equal("jux.personalized.favorite-genre", config.Widgets[1].WidgetType);
        Assert.Null(config.Widgets[1].CustomDisplayName);
        Assert.Equal(30, config.Widgets[1].Order);
        Assert.Equal(1, config.Widgets[1].MaxInstances);
        Assert.Empty(config.Widgets[1].ExtraParams);

        Assert.Equal("jux.personalized.favorite-genre", config.Widgets[2].WidgetType);
        Assert.Null(config.Widgets[2].CustomDisplayName);
        Assert.Equal(40, config.Widgets[2].Order);
        Assert.Equal(1, config.Widgets[2].MaxInstances);

        Assert.Equal("jux.native.watchlist", config.Widgets[3].WidgetType);

        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_NonPersonalizedRowWithMaxInstancesGreaterThanOne_LeftUnchanged()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 1,
            Widgets = [new WidgetConfig { WidgetType = "jux.admin.genre", MaxInstances = 5 }]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);

        // The original row passes through the V1->V2 fan-out untouched (not Personalized), then the
        // V2->V3 migration appends the new native Watchlist widget row, then V5->V6 appends the four
        // seasonal preset rows, then V6->V7 appends the Recently Added Episodes row.
        Assert.Equal(7 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        var widget = config.Widgets.Single(w => w.WidgetType == "jux.admin.genre");
        Assert.Equal(5, widget.MaxInstances);
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.watchlist");
        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_SchemaVersionTwo_AppendsWatchlistWidgetRow()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 2,
            Widgets = [new WidgetConfig { WidgetType = "jux.native.continue-watching", Order = 0 }]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(7 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        var watchlistWidget = config.Widgets.Single(w => w.WidgetType == "jux.native.watchlist");
        Assert.True(watchlistWidget.Enabled);
        Assert.Equal(50, watchlistWidget.Order);
        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_WatchlistWidgetRowAlreadyPresent_DoesNotDuplicateIt()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 2,
            Widgets =
            [
                new WidgetConfig { WidgetType = "jux.native.continue-watching", Order = 0 },
                new WidgetConfig { WidgetType = "jux.native.watchlist", Order = 99, Enabled = false }
            ]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(7 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        var watchlistWidget = config.Widgets.Single(w => w.WidgetType == "jux.native.watchlist");

        // Untouched -- the migration must not overwrite an existing row (e.g. one the admin has
        // already customized), only append one when the type is entirely absent.
        Assert.Equal(99, watchlistWidget.Order);
        Assert.False(watchlistWidget.Enabled);
        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_SeasonalPresetsAlreadyPresent_DoesNotDuplicateThem()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 6,
            Widgets = [.. Widgets.Connected.SeasonalWidgetDefaults.Build()]
        };

        Plugin.MigrateConfiguration(config);

        // Starting at SchemaVersion 6, the seasonal presets are already present (no duplication), but
        // the V6->V7 migration still fires and appends the new Recently Added Episodes row.
        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(5 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_SchemaVersionFive_AppendsSeasonalPresetRows()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 5,
            Widgets = [new WidgetConfig { WidgetType = "jux.native.continue-watching", Order = 0 }]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(6 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        Assert.Equal(SeasonalPresets, config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
        Assert.All(
            config.Widgets.Where(w => w.WidgetType == "jux.connected.seasonal"),
            w => Assert.False(w.Enabled));
        Assert.Contains(config.Widgets, w => w.WidgetType == "jux.native.recently-added-episodes");
    }

    [Fact]
    public void MigrateConfiguration_SchemaVersionSix_AppendsRecentlyAddedEpisodesWidgetRow()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 6,
            Widgets = [new WidgetConfig { WidgetType = "jux.native.continue-watching", Order = 0 }]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(2 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        var episodesWidget = config.Widgets.Single(w => w.WidgetType == "jux.native.recently-added-episodes");
        Assert.True(episodesWidget.Enabled);
        Assert.Equal(35, episodesWidget.Order);
    }

    [Fact]
    public void MigrateConfiguration_RecentlyAddedEpisodesWidgetRowAlreadyPresent_DoesNotDuplicateIt()
    {
        var config = new PluginConfiguration
        {
            SchemaVersion = 6,
            Widgets =
            [
                new WidgetConfig { WidgetType = "jux.native.continue-watching", Order = 0 },
                new WidgetConfig { WidgetType = "jux.native.recently-added-episodes", Order = 99, Enabled = false }
            ]
        };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(2 + LocalPresets + NewSeasonalPresets, config.Widgets.Length);
        var episodesWidget = config.Widgets.Single(w => w.WidgetType == "jux.native.recently-added-episodes");

        // Untouched -- the migration must not overwrite an existing row, only append one when the
        // type is entirely absent.
        Assert.Equal(99, episodesWidget.Order);
        Assert.False(episodesWidget.Enabled);
    }

    [Fact]
    public void LoadChain_FreshInstall_SeedsAllSevenNativeWidgetsEnabled()
    {
        // Same order as the Plugin constructor: a fresh install starts from the default instance.
        var config = new PluginConfiguration();

        Plugin.MigrateConfiguration(config);
        Plugin.ValidateConfiguration(config);

        var nativeTypes = Widgets.Native.NativeWidgetDefaults.Build().Select(w => w.WidgetType).ToArray();
        Assert.Equal(7, nativeTypes.Length);
        foreach (var type in nativeTypes)
        {
            var row = Assert.Single(config.Widgets, w => w.WidgetType == type);
            Assert.True(row.Enabled, type);
        }

        Assert.Equal(
            Widgets.Connected.SeasonalWidgetDefaults.Build().Length,
            config.Widgets.Count(w => w.WidgetType == "jux.connected.seasonal"));
    }

    [Fact]
    public void MigrateConfiguration_V7WithNilModules_EnablesEveryModule()
    {
        var config = new PluginConfiguration { SchemaVersion = 7, Modules = null! };

        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.True(config.Modules.Tabs);
        Assert.True(config.Modules.CardEnhancements);
        Assert.True(config.Modules.SeriesFlatten);
        Assert.True(config.Modules.Collections);
        Assert.True(config.Modules.Breadcrumb);
    }

    [Fact]
    public void Deserialize_V7XmlWithoutModulesElement_EnablesEveryModule()
    {
        const string Xml = "<?xml version=\"1.0\"?><PluginConfiguration><Enabled>true</Enabled><SchemaVersion>7</SchemaVersion></PluginConfiguration>";

        var config = (PluginConfiguration)new XmlSerializer(typeof(PluginConfiguration)).Deserialize(new StringReader(Xml))!;
        Plugin.MigrateConfiguration(config);

        Assert.True(config.Modules.Tabs);
        Assert.True(config.Modules.CardEnhancements);
        Assert.True(config.Modules.SeriesFlatten);
        Assert.True(config.Modules.Collections);
        Assert.True(config.Modules.Breadcrumb);
    }

    [Fact]
    public void Deserialize_PartialModulesElement_KeepsTheDefaultsOfMissingSwitches()
    {
        const string Xml = "<?xml version=\"1.0\"?><PluginConfiguration><SchemaVersion>8</SchemaVersion><Modules><Tabs>false</Tabs></Modules></PluginConfiguration>";

        var config = (PluginConfiguration)new XmlSerializer(typeof(PluginConfiguration)).Deserialize(new StringReader(Xml))!;
        Plugin.ValidateConfiguration(config);

        Assert.False(config.Modules.Tabs);
        Assert.True(config.Modules.Collections);
    }

    [Fact]
    public void EnsureSavable_RefusesARewardsRowWithoutACeremonyOrCategoryQid()
    {
        var config = new PluginConfiguration
        {
            Widgets =
            [
                RewardsRow("r1", ("ceremonyQid", "Q19020")),
                RewardsRow("r2", ("categoryQid", "Q102427"), ("year", "2020")),
                RewardsRow("r3", ("year", "2024")),
                RewardsRow("r4", ("ceremonyQid", "not-a-qid"))
            ]
        };

        Assert.Equal(["r3", "r4"], Plugin.RewardsRowsWithoutQid(config).Select(w => w.GetExtraParamsDictionary()["value"]));
        Assert.Throws<ArgumentException>(() => Plugin.EnsureSavable(config));

        config.Widgets = config.Widgets.Take(2).ToArray();
        Plugin.EnsureSavable(config);
    }

    [Fact]
    public void LoadChain_KeepsARewardsRowWithoutQid_SoADamagedFileStillLoads()
    {
        var config = new PluginConfiguration { SchemaVersion = 11, Widgets = [RewardsRow("r1", ("year", "2024"))] };

        Plugin.MigrateConfiguration(config);
        Plugin.ValidateConfiguration(config);

        Assert.Single(config.Widgets, w => w.WidgetType == RewardsWidgetTypes.Rewards);
    }

    private static WidgetConfig RewardsRow(string id, params (string Key, string Value)[] filters)
        => new()
        {
            WidgetType = RewardsWidgetTypes.Rewards,
            Enabled = true,
            ExtraParams = [new WidgetExtraParam { Key = "value", Value = id }, .. filters.Select(f => new WidgetExtraParam { Key = f.Key, Value = f.Value })]
        };

    [Fact]
    public void ValidateConfiguration_CapsMaxItemsAtTheCeiling()
    {
        var config = new PluginConfiguration
        {
            Widgets = [new WidgetConfig { WidgetType = "jux.admin.genre", MinItems = 4, MaxItems = 100000 }]
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(WidgetConfig.MaxItemsCeiling, config.Widgets[0].MaxItems);
    }

    [Fact]
    public void ValidateConfiguration_KeepsAKnownFeaturedMinRatingAndDropsAnyOther()
    {
        int[] stored = [0, 6, 7, 8, 5, 9, -1];
        var config = new PluginConfiguration
        {
            Widgets = [.. stored.Select(r => new WidgetConfig { WidgetType = "jux.admin.genre", Featured = true, FeaturedMinRating = r })]
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal([0, 6, 7, 8, 0, 0, 0], config.Widgets.Select(w => w.FeaturedMinRating));
        Assert.All(config.Widgets, w => Assert.True(w.Featured));
    }

    // DEC-P11-1: no schema tier, a row saved before the fields existed reads as not featured.
    [Fact]
    public void Deserialize_RowWithoutFeaturedOrFeaturedMinRating_ReadsNotFeaturedWithNoMinimum()
    {
        const string Xml = "<?xml version=\"1.0\"?><PluginConfiguration><SchemaVersion>11</SchemaVersion><Widgets>"
            + "<WidgetConfig><WidgetType>jux.local.top-rated</WidgetType><Enabled>true</Enabled><ViewMode>Portrait</ViewMode></WidgetConfig>"
            + "</Widgets></PluginConfiguration>";

        var config = (PluginConfiguration)new XmlSerializer(typeof(PluginConfiguration)).Deserialize(new StringReader(Xml))!;
        Plugin.MigrateConfiguration(config);
        Plugin.ValidateConfiguration(config);

        var row = Assert.Single(config.Widgets, w => w.WidgetType == "jux.local.top-rated");
        Assert.Equal((false, 0), (row.Featured, row.FeaturedMinRating));
    }

    [Fact]
    public void ValidateConfiguration_NormalizesTheViewModeOfEveryRow()
    {
        var config = new PluginConfiguration
        {
            Widgets =
            [
                new WidgetConfig { WidgetType = "jux.admin.genre", ViewMode = "Spotlight" },
                new WidgetConfig { WidgetType = "jux.admin.genre", ViewMode = null! },
                new WidgetConfig { WidgetType = "jux.admin.genre", ViewMode = "portrait" },
                new WidgetConfig { WidgetType = "jux.admin.genre", ViewMode = WidgetViewMode.Square }
            ]
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal(
            [WidgetViewMode.Landscape, WidgetViewMode.Landscape, WidgetViewMode.Portrait, WidgetViewMode.Square],
            config.Widgets.Select(w => w.ViewMode));
    }

    [Fact]
    public void MigrateConfiguration_FromTierEleven_MovesTheDatesOfASeasonalRowToTheRow_Once()
    {
        var seasonal = new WidgetConfig
        {
            WidgetType = "jux.connected.seasonal",
            Enabled = true,
            ExtraParams =
            [
                new WidgetExtraParam { Key = "value", Value = "custom-1" },
                new WidgetExtraParam { Key = "startDate", Value = "12-26" },
                new WidgetExtraParam { Key = "endDate", Value = "01-06" },
                new WidgetExtraParam { Key = "tag", Value = "new year" }
            ]
        };
        var halfDated = new WidgetConfig
        {
            WidgetType = "jux.connected.seasonal",
            ExtraParams = [new WidgetExtraParam { Key = "value", Value = "custom-2" }, new WidgetExtraParam { Key = "startDate", Value = string.Empty }]
        };
        var other = new WidgetConfig
        {
            WidgetType = "jux.admin.genre",
            ExtraParams = [new WidgetExtraParam { Key = "value", Value = "Drama" }, new WidgetExtraParam { Key = "startDate", Value = "kept as it is" }]
        };
        var config = new PluginConfiguration { SchemaVersion = 11, Widgets = [seasonal, halfDated, other] };

        Plugin.MigrateConfiguration(config);
        var afterOnce = (seasonal.StartDate, seasonal.EndDate);
        seasonal.StartDate = "10-01";
        config.SchemaVersion = 11;
        Plugin.MigrateConfiguration(config);

        Assert.Equal(12, config.SchemaVersion);
        Assert.Equal(("12-26", "01-06"), afterOnce);
        Assert.Equal(("10-01", "01-06"), (seasonal.StartDate, seasonal.EndDate));
        Assert.Equal(["value", "tag"], seasonal.ExtraParams.Select(p => p.Key));
        Assert.Equal((null, null), (halfDated.StartDate, halfDated.EndDate));
        Assert.Equal(["value"], halfDated.ExtraParams.Select(p => p.Key));
        Assert.Equal(["value", "startDate"], other.ExtraParams.Select(p => p.Key));
        Assert.Null(other.StartDate);
    }

    [Fact]
    public void MigrateConfiguration_AFreshInstall_GivesItsSeasonalPresetsTheirDatesOnTheRow()
    {
        var config = new PluginConfiguration();

        Plugin.MigrateConfiguration(config);

        var seasonal = config.Widgets.Where(w => w.WidgetType == "jux.connected.seasonal").ToList();
        Assert.Equal(7, seasonal.Count);
        Assert.All(seasonal, row => Assert.True(SectionDates.TryParse(row.StartDate, out _, out var yearly) && yearly));
        Assert.All(seasonal, row => Assert.DoesNotContain(row.ExtraParams, p => p.Key is "startDate" or "endDate"));
    }

    [Theory]
    [InlineData("13-40", "02-29", null, null)]
    [InlineData("02-30", "2026-05-24", null, "2026-05-24")]
    [InlineData("2026-05-12", "05-24", null, null)]
    [InlineData("10-01", null, null, null)]
    [InlineData(" 2026-05-12 ", "", "2026-05-12", null)]
    [InlineData("12-26", "01-06", "12-26", "01-06")]
    public void ValidateConfiguration_KeepsOnlyAStartDateAndAnEndDateThatMakeAWindow(string? start, string? end, string? keptStart, string? keptEnd)
    {
        var config = new PluginConfiguration
        {
            Widgets = [new WidgetConfig { WidgetType = "jux.admin.genre", StartDate = start, EndDate = end }]
        };

        Plugin.ValidateConfiguration(config);

        Assert.Equal((keptStart, keptEnd), (config.Widgets[0].StartDate, config.Widgets[0].EndDate));
    }
}
