using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JuxHomepage.Lists;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

public sealed class ListMatcherTests
{
    private static readonly IReadOnlyDictionary<string, ListCorrection> NoCorrections = new Dictionary<string, ListCorrection>();

    [Theory]
    [InlineData("WALL·E", "Wall-E")]
    [InlineData("Amélie", "AMELIE")]
    [InlineData("Fast & Furious", "Fast and Furious")]
    [InlineData("L’Avventura", "L'avventura")]
    [InlineData("Mission: Impossible – Fallout", "Mission Impossible - Fallout")]
    [InlineData("Cœur de pirate", "Coeur de pirate")]
    public void FoldTitle_IgnoresCaseAccentsLigaturesAndPunctuation(string listed, string inLibrary)
    {
        Assert.Equal(ListKeys.FoldTitle(inLibrary), ListKeys.FoldTitle(listed));
    }

    [Fact]
    public void MatchLocal_AnIdOfTheFile_WinsOverTheTitle_MovieBeforeSeries()
    {
        var byTitle = Movie("Heat", 1995, tmdb: "1");
        var byId = Movie("Autre titre", 1995, tmdb: "949");
        var series = Series("Heat", 1995, tmdb: "949");
        var index = new ListLibraryIndex([byTitle, byId, series]);

        var match = ListMatcher.MatchLocal(new ImportedListEntry(1, "Heat", 1995, null, "949", null), index, NoCorrections);

        Assert.Equal((ListMatchStatus.Found, ListMatchMethod.Id, byId.Id), (match.Status, match.Method, match.ItemId));
        Assert.Equal("Autre titre", match.ItemName);
    }

    [Fact]
    public void MatchLocal_FindsATranslatedLibraryTitleByItsOriginalTitle()
    {
        var film = Movie("Le Voyage de Chihiro", 2001, original: "Spirited Away");
        var index = new ListLibraryIndex([film]);

        var match = ListMatcher.MatchLocal(Entry("Spirited Away", 2001), index, NoCorrections);

        Assert.Equal((ListMatchStatus.Found, ListMatchMethod.Title, film.Id), (match.Status, match.Method, match.ItemId));
    }

    [Fact]
    public void MatchLocal_Homonyms_AreToldApartByTheirYear()
    {
        var first = Movie("All Quiet on the Western Front", 1930);
        var remake = Movie("All Quiet on the Western Front", 2022);
        var index = new ListLibraryIndex([first, remake]);

        Assert.Equal(first.Id, ListMatcher.MatchLocal(Entry("All Quiet on the Western Front", 1930), index, NoCorrections).ItemId);
        Assert.Equal(remake.Id, ListMatcher.MatchLocal(Entry("All Quiet on the Western Front", 2022), index, NoCorrections).ItemId);
    }

    [Fact]
    public void MatchLocal_ATitleWithoutAYear_NeverMatches()
    {
        var index = new ListLibraryIndex([Movie("Heat", 1995)]);

        var match = ListMatcher.MatchLocal(Entry("Heat", null), index, NoCorrections);

        Assert.Equal((ListMatchStatus.NotFound, ListMatchMethod.None), (match.Status, match.Method));
        Assert.Null(match.ItemId);
    }

    [Fact]
    public void MatchLocal_AYearOneOff_MatchesOnlyWhenOneItemAnswers()
    {
        var film = Movie("Parasite", 2019);
        var alone = new ListLibraryIndex([film]);
        var twins = new ListLibraryIndex([Movie("Parasite", 2019), Movie("Parasite", 2021)]);

        var tolerated = ListMatcher.MatchLocal(Entry("Parasite", 2020), alone, NoCorrections);
        var ambiguous = ListMatcher.MatchLocal(Entry("Parasite", 2020), twins, NoCorrections);
        var tooFar = ListMatcher.MatchLocal(Entry("Parasite", 2021), alone, NoCorrections);

        Assert.Equal((ListMatchStatus.Found, ListMatchMethod.YearTolerance, film.Id), (tolerated.Status, tolerated.Method, tolerated.ItemId));
        Assert.Equal(ListMatchStatus.Ambiguous, ambiguous.Status);
        Assert.Equal(2, ambiguous.Candidates.Count);
        Assert.Null(ambiguous.ItemId);
        Assert.Equal(ListMatchStatus.NotFound, tooFar.Status);
    }

    [Fact]
    public void MatchLocal_TwoDifferentFilmsOfOneTitleAndYear_AreAmbiguous_CopiesOfOneFilmAreNot()
    {
        var different = new ListLibraryIndex([Movie("Crash", 2004, tmdb: "1"), Movie("Crash", 2004, tmdb: "2")]);
        var copyA = Movie("Crash", 2004, tmdb: "1");
        var copyB = Movie("Crash", 2004, tmdb: "1");
        var copies = new ListLibraryIndex([copyA, copyB]);

        var ambiguous = ListMatcher.MatchLocal(Entry("Crash", 2004), different, NoCorrections);
        var found = ListMatcher.MatchLocal(Entry("Crash", 2004), copies, NoCorrections);

        Assert.Equal(ListMatchStatus.Ambiguous, ambiguous.Status);
        Assert.All(ambiguous.Candidates, candidate => Assert.Equal("Crash", candidate.Name));
        Assert.Equal(copyA.Id.CompareTo(copyB.Id) < 0 ? copyA.Id : copyB.Id, found.ItemId);
    }

    [Fact]
    public void MatchLocal_ASeries_IsFoundWhenNoMovieAnswers_AndAnExactSeriesBeforeAMovieOneYearOff()
    {
        var series = Series("Chernobyl", 2019);
        var movie = Movie("Chernobyl", 2018);
        var index = new ListLibraryIndex([series, movie]);

        var match = ListMatcher.MatchLocal(Entry("Chernobyl", 2019), index, NoCorrections);

        Assert.Equal((ListMatchMethod.Title, series.Id), (match.Method, match.ItemId));
    }

    [Fact]
    public void MatchLocal_ACorrection_PinsAnItemOrForbidsAnyMatch()
    {
        var auto = Movie("Heat", 1995);
        var pinned = Movie("Heat (version longue)", 1996);
        var index = new ListLibraryIndex([auto, pinned]);
        var entry = Entry("Heat", 1995);
        var key = ListKeys.OfEntry(entry);

        var pin = ListMatcher.MatchLocal(entry, index, new Dictionary<string, ListCorrection> { [key] = new() { ItemId = pinned.Id } });
        var none = ListMatcher.MatchLocal(entry, index, new Dictionary<string, ListCorrection> { [key] = new() { NoMatch = true } });

        Assert.Equal((ListMatchStatus.Found, ListMatchMethod.Manual, pinned.Id), (pin.Status, pin.Method, pin.ItemId));
        Assert.Equal((ListMatchStatus.NotFound, ListMatchMethod.Manual), (none.Status, none.Method));
        Assert.Null(none.ItemId);
    }

    [Fact]
    public void MatchLocal_ACorrectionWhoseItemLeftTheLibrary_IsFlaggedAndTheEntryMatchedOnItsOwn()
    {
        var auto = Movie("Heat", 1995);
        var index = new ListLibraryIndex([auto]);
        var entry = Entry("Heat", 1995);

        var match = ListMatcher.MatchLocal(entry, index, new Dictionary<string, ListCorrection> { [ListKeys.OfEntry(entry)] = new() { ItemId = Guid.NewGuid() } });

        Assert.True(match.CorrectionTargetMissing);
        Assert.Equal((ListMatchMethod.Title, auto.Id), (match.Method, match.ItemId));
    }

    [Fact]
    public void OfEntry_UsesTheAddressThenTheTitleAndYear_NeverThePosition()
    {
        var withUrl = new ImportedListEntry(3, "Wings", 1927, "https://boxd.it/1osO/", null, null);
        var moved = withUrl with { Position = 40, Title = "Wings (restored)" };
        var plain = new ImportedListEntry(1, "Café Society", 2016, null, null, null);

        Assert.Equal("u:https://boxd.it/1osO", ListKeys.OfEntry(withUrl));
        Assert.Equal(ListKeys.OfEntry(withUrl), ListKeys.OfEntry(withUrl with { Url = "HTTPS://BOXD.IT/1osO" }));
        Assert.NotEqual(ListKeys.OfEntry(withUrl), ListKeys.OfEntry(withUrl with { Url = "https://boxd.it/1oso" }));
        Assert.Equal(ListKeys.OfEntry(withUrl), ListKeys.OfEntry(moved));
        Assert.Equal("t:cafe society|2016", ListKeys.OfEntry(plain));
        Assert.Equal(ListKeys.OfEntry(plain), ListKeys.OfEntry(plain with { Position = 9, Title = "CAFE SOCIETY" }));
        Assert.Equal("i:tmdb:603", ListKeys.OfEntry(new ImportedListEntry(1, string.Empty, null, null, "603", null)));
    }

    [Fact]
    public void MatchLocal_AnIdTheLibraryLacks_RulesOutAHomonymThatCarriesAnotherId()
    {
        var other = Movie("Crash", 2004, tmdb: "2");
        var unknown = Movie("Solo", 2004);
        var index = new ListLibraryIndex([other, unknown]);

        var contradicted = ListMatcher.MatchLocal(new ImportedListEntry(1, "Crash", 2004, null, "1", null), index, NoCorrections);
        var agreed = ListMatcher.MatchLocal(new ImportedListEntry(2, "Crash", 2004, null, "2", null), index, NoCorrections);
        var withoutId = ListMatcher.MatchLocal(new ImportedListEntry(3, "Solo", 2004, null, "9", null), index, NoCorrections);

        Assert.Equal(ListMatchStatus.NotFound, contradicted.Status);
        Assert.Equal((ListMatchMethod.Id, other.Id), (agreed.Method, agreed.ItemId));
        Assert.Equal((ListMatchMethod.Title, unknown.Id), (withoutId.Method, withoutId.ItemId));
    }
    [Fact]
    public void OfEntry_TitlesWithoutALetterOrADigit_KeepTheirOwnKey()
    {
        var dollars = new ImportedListEntry(1, "$", 1971, null, null, null);
        var question = new ImportedListEntry(2, "?", 2011, null, null, null);

        Assert.NotEqual(ListKeys.OfEntry(dollars), ListKeys.OfEntry(question));
        Assert.Equal(ListKeys.OfEntry(dollars), ListKeys.OfEntry(dollars with { Position = 7 }));
    }

    [Fact]
    public void MatchLocal_ATmdbIdOfTheFile_NamesAMovie_NeverASeriesOfTheSameNumber()
    {
        var series = Series("Game of Thrones", 2011, tmdb: "1399");
        var byImdb = new LibraryTitle(Guid.NewGuid(), true, "Chernobyl", null, 2019, "87108", "tt7366338");
        var index = new ListLibraryIndex([series, byImdb]);

        var film = ListMatcher.MatchLocal(new ImportedListEntry(1, "Some film", 1990, null, "1399", null), index, NoCorrections);
        var show = ListMatcher.MatchLocal(new ImportedListEntry(2, "Other name", 1990, null, null, "tt7366338"), index, NoCorrections);

        Assert.Equal(ListMatchStatus.NotFound, film.Status);
        Assert.Equal((ListMatchMethod.Id, byImdb.Id), (show.Method, show.ItemId));
    }

    [Fact]
    public void Build_ReadsMoviesAndSeriesOnce_AndCountsAnAlternateVersionAsItsPrimary()
    {
        var primary = new Movie { Id = Guid.NewGuid(), Name = "Heat", OriginalTitle = "Heat", ProductionYear = 1995 };
        primary.SetProviderId(MetadataProvider.Tmdb, "949");
        var alternate = new Movie { Id = Guid.NewGuid(), Name = "Heat", ProductionYear = 1995, PrimaryVersionId = primary.Id };
        var series = new Series { Id = Guid.NewGuid(), Name = "Tchernobyl", OriginalTitle = "Chernobyl", PremiereDate = new DateTime(2019, 5, 6, 0, 0, 0, DateTimeKind.Utc) };
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([primary, alternate, series]);

        var index = ListLibraryIndex.Build(library.Object);

        library.Verify(l => l.GetItemList(It.Is<InternalItemsQuery>(q => q.Recursive && q.IncludeItemTypes.SequenceEqual(new[] { BaseItemKind.Movie, BaseItemKind.Series }))), Times.Once);
        Assert.Equal(2, index.Count);
        Assert.Equal(primary.Id, index.FindByTmdb("949", series: false));
        Assert.Equal([primary.Id], index.FindByTitle("heat", series: false, 1995));
        Assert.Equal([series.Id], index.FindByTitle("chernobyl", series: true, 2019));
    }

    [Fact]
    public void Build_AnAlternateVersionReadFirst_DoesNotNameThePrimary()
    {
        var primary = new Movie { Id = Guid.NewGuid(), Name = "Heat", ProductionYear = 1995 };
        var alternate = new Movie { Id = Guid.NewGuid(), Name = "Heat - 4K", ProductionYear = 1996, PrimaryVersionId = primary.Id };
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([alternate, primary]);

        var index = ListLibraryIndex.Build(library.Object);

        Assert.Equal("Heat", index.NameOf(primary.Id));
        Assert.Equal([primary.Id], index.FindByTitle("heat", series: false, 1995));
        Assert.Empty(index.FindByTitle("heat 4k", series: false, 1996));
    }

    [Theory]
    [InlineData("\u30AC\u30E1\u30E9", "\u30AB\u30E1\u30E9")]
    [InlineData("\u0E01\u0E34\u0E19", "\u0E01\u0E19")]
    [InlineData("\u05E9\u05C1\u05DC\u05D5\u05DD", "\u05E9\u05C2\u05DC\u05D5\u05DD")]
    public void FoldTitle_KeepsTheMarksOfAScriptWhereTheyTellTwoTitlesApart(string one, string other)
    {
        Assert.NotEqual(ListKeys.FoldTitle(other), ListKeys.FoldTitle(one));
        Assert.Equal(ListKeys.FoldTitle(one), ListKeys.FoldTitle(one.Normalize(System.Text.NormalizationForm.FormD)));
        Assert.DoesNotContain(' ', ListKeys.FoldTitle(one));
    }

    [Theory]
    [InlineData("\u0395\u03BB\u03BB\u03AC\u03B4\u03B1", "\u03B5\u03BB\u03BB\u03B1\u03B4\u03B1")]
    [InlineData("\u0401\u043B\u043A\u0430", "\u0435\u043B\u043A\u0430")]
    [InlineData("Am\u00E9lie", "amelie")]
    public void FoldTitle_StillDropsTheAccentsOfLatinGreekAndCyrillicLetters(string accented, string plain)
    {
        Assert.Equal(plain, ListKeys.FoldTitle(accented));
    }

    private static ImportedListEntry Entry(string title, int? year) => new(1, title, year, null, null, null);

    private static LibraryTitle Movie(string name, int year, string? original = null, string? tmdb = null) =>
        new(Guid.NewGuid(), false, name, original, year, tmdb, null);

    private static LibraryTitle Series(string name, int year, string? tmdb = null) =>
        new(Guid.NewGuid(), true, name, null, year, tmdb, null);
}
