using System.Text;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

public sealed class ListCsvReaderTests
{
    private const string LetterboxdList =
        "Letterboxd list export v7\r\n"
        + "Date,Name,Tags,URL,Description\r\n"
        + "2024-05-20,Award winners,\"awards, best picture\",https://boxd.it/aaaa,\r\n"
        + "\r\n"
        + "Position,Name,Year,URL,Description\r\n"
        + "1,Wings,1927,https://boxd.it/1osO,\r\n"
        + "2,The Broadway Melody,1929,https://boxd.it/4dW,\r\n";

    [Fact]
    public void Read_LetterboxdList_ReadsTheNameAndTheFilmsInOrder()
    {
        var result = ListCsvReader.Read(Bytes(LetterboxdList));

        Assert.Equal(ListReadError.None, result.Error);
        var document = result.Document!;
        Assert.Equal(ImportedListFormat.LetterboxdList, document.Format);
        Assert.Equal("Award winners", document.Name);
        Assert.Equal(
            [
                new ImportedListEntry(1, "Wings", 1927, "https://boxd.it/1osO", null, null),
                new ImportedListEntry(2, "The Broadway Melody", 1929, "https://boxd.it/4dW", null, null)
            ],
            document.Entries);
    }

    [Fact]
    public void Read_LetterboxdList_FindsTheFilmHeaderBelowAMultiLineHtmlDescription()
    {
        var csv =
            "Letterboxd list export v7\r\n"
            + "Date,Name,Tags,URL,Description\r\n"
            + "2025-05-13,Festival,,https://boxd.it/bbbb,\"<b>Selection</b>\r\n"
            + "\r\n"
            + "Position,Name,Year,URL,Description\r\n"
            + "see <a href=\"\"https://example.org\"\">the site</a>\"\r\n"
            + "\r\n"
            + "Position,Name,Year,URL,Description\r\n"
            + "1,WALL·E,2008,https://boxd.it/2a4q,\r\n"
            + "3,\"Emilia Pérez, or \"\"the trial\"\"\",2024,https://boxd.it/zzzz,\"<script>alert(1)</script>\"\r\n";

        var result = ListCsvReader.Read(Bytes(csv));

        Assert.Equal(ListReadError.None, result.Error);
        var entries = result.Document!.Entries;
        Assert.Equal(2, entries.Count);
        Assert.Equal(new ImportedListEntry(1, "WALL·E", 2008, "https://boxd.it/2a4q", null, null), entries[0]);
        Assert.Equal(3, entries[1].Position);
        Assert.Equal("Emilia Pérez, or \"the trial\"", entries[1].Title);
    }

    [Fact]
    public void Read_LetterboxdList_AcceptsLineFeedsAloneAndAByteOrderMark()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Bytes(LetterboxdList.Replace("\r\n", "\n", StringComparison.Ordinal))).ToArray();

        var result = ListCsvReader.Read(bytes);

        Assert.Equal(ListReadError.None, result.Error);
        Assert.Equal(2, result.Document!.Entries.Count);
    }

    [Fact]
    public void Read_GenericCsv_ReadsIdsAndToleratesBothQuoteEscapes()
    {
        var doubled = "Title,Year,tmdbID,imdbID\r\n\"Say \"\"Yes\"\"\",2001,603,tt0133093\r\n,,27205,\r\n";
        var backslash = "imdbID,Title,Year\ntt0133093,\"Say \\\"Yes\\\"\",2001\n";

        var first = ListCsvReader.Read(Bytes(doubled));
        var second = ListCsvReader.Read(Bytes(backslash));

        Assert.Equal(ImportedListFormat.GenericCsv, first.Document!.Format);
        Assert.Equal(
            [
                new ImportedListEntry(1, "Say \"Yes\"", 2001, null, "603", "tt0133093"),
                new ImportedListEntry(2, string.Empty, null, null, "27205", null)
            ],
            first.Document.Entries);
        Assert.Equal([new ImportedListEntry(1, "Say \"Yes\"", 2001, null, null, "tt0133093")], second.Document!.Entries);
    }

    [Fact]
    public void Read_LastLineWithoutALineBreak_IsKept_EvenWhenItEndsWithAComma()
    {
        var generic = ListCsvReader.Read(Bytes("Title,Year\nA,1999\nB,"));
        var letterboxd = ListCsvReader.Read(Bytes(LetterboxdList.TrimEnd('\r', '\n')));
        var single = ListCsvReader.Read(Bytes("Title,Year\nOnly,"));

        Assert.Equal(["A", "B"], generic.Document!.Entries.Select(e => e.Title));
        Assert.Equal(2, letterboxd.Document!.Entries.Count);
        Assert.Equal("Only", Assert.Single(single.Document!.Entries).Title);
    }

    [Fact]
    public void Read_ControlCharactersInANameOrATitle_BecomeOneSpace()
    {
        var csv = "Letterboxd list export v7\r\nDate,Name,Tags,URL,Description\r\n2024-05-20,\"Two\r\nlines\",,,\r\n\r\n"
            + "Position,Name,Year,URL,Description\r\n1,\"Tab\there\u0007 and\r\n  there\",1999,,\r\n";

        var document = ListCsvReader.Read(Bytes(csv)).Document!;

        Assert.Equal("Two lines", document.Name);
        Assert.Equal("Tab here and there", document.Entries[0].Title);
    }

    [Fact]
    public void Read_GenericCsv_ReadsALetterboxdWatchlistExport()
    {
        var csv = "Date,Name,Year,Letterboxd URI\r\n2024-01-02,Wings,1927,https://boxd.it/1osO\r\n";

        var result = ListCsvReader.Read(Bytes(csv));

        Assert.Equal([new ImportedListEntry(1, "Wings", 1927, "https://boxd.it/1osO", null, null)], result.Document!.Entries);
    }

    [Fact]
    public void Read_KeepsOnlyValuesOfTheExpectedShape()
    {
        var longTitle = new string('a', 250);
        var csv = "Title,Year,tmdbID,imdbID,url\r\n"
            + longTitle + ",20x1,12ab,nm0000001,https://example.org/film\r\n"
            + "Kept,1999,,,https://letterboxd.com/film/kept/\r\n";

        var entries = ListCsvReader.Read(Bytes(csv)).Document!.Entries;

        Assert.Equal(new ImportedListEntry(1, new string('a', 200), null, null, null, null), entries[0]);
        Assert.Equal("https://letterboxd.com/film/kept/", entries[1].Url);
    }

    [Fact]
    public void Read_SkipsRowsWithNeitherATitleNorAnId_AndCountsThem()
    {
        var csv = "Title,Year,tmdbID\r\n,1999,\r\nKept,2000,\r\n";

        var document = ListCsvReader.Read(Bytes(csv)).Document!;

        Assert.Single(document.Entries);
        Assert.Equal(1, document.SkippedRows);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Letterboxd list export v7\r\nDate,Name,Tags,URL,Description\r\n2024-05-20,Empty,,https://boxd.it/aaaa,\r\n\r\nPosition,Name,Year,URL,Description\r\n")]
    public void Read_NothingToImport_IsRefusedAsEmpty(string csv)
    {
        Assert.Equal(ListReadError.Empty, ListCsvReader.Read(Bytes(csv)).Error);
    }

    [Theory]
    [InlineData("Date,Content\r\n2024-01-02,something\r\n")]
    [InlineData("Letterboxd list export v8\r\nPosition,Name,Year,URL,Description\r\n1,Wings,1927,,\r\n")]
    [InlineData("Letterboxd list export v7\r\nDate,Name,Tags,URL,Description\r\n2024-05-20,No films,,,\r\n")]
    public void Read_UnknownHeader_IsRefused(string csv)
    {
        var result = ListCsvReader.Read(Bytes(csv));

        Assert.Equal(ListReadError.UnknownHeader, result.Error);
        Assert.Null(result.Document);
    }

    [Fact]
    public void Read_OneByteOverTheLimit_IsRefusedAsTooLarge()
    {
        var atLimit = new byte[ListCsvReader.MaxBytes];
        Array.Fill(atLimit, (byte)'a');
        Bytes("Title,Year\r\n").CopyTo(atLimit, 0);

        Assert.Equal(ListReadError.None, ListCsvReader.Read(atLimit).Error);
        Assert.Equal(ListReadError.TooLarge, ListCsvReader.Read(new byte[ListCsvReader.MaxBytes + 1]).Error);
    }

    [Fact]
    public void Read_InvalidUtf8_IsRefused()
    {
        var bytes = Bytes("Title,Year\r\nCaf").Concat(new byte[] { 0xE9, 0x0D, 0x0A }).ToArray();

        Assert.Equal(ListReadError.NotUtf8, ListCsvReader.Read(bytes).Error);
    }

    [Fact]
    public void Read_BinaryContent_IsRefused()
    {
        var bytes = new byte[] { 0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x08, 0x00 };

        Assert.Equal(ListReadError.NotText, ListCsvReader.Read(bytes).Error);
    }

    [Theory]
    [InlineData("Title,Year\r\n\"Never closed,1999\r\nOther,2000\r\n")]
    [InlineData("Letterboxd list export v7\r\nDate,Name,Tags,URL,Description\r\n2024-05-20,Broken,,,\"cut\r\n\r\nPosition,Name,Year,URL,Description\r\n1,Wings,1927,,\r\n")]
    [InlineData("Letterboxd list export v7\r\nDate,Name,Tags,URL,Description\r\n2024-05-20,\"Back\\\"slash\",,,\r\n\r\nPosition,Name,Year,URL,Description\r\n1,Wings,1927,,\r\n")]
    public void Read_QuotesThatDoNotClose_RefuseTheWholeFile(string csv)
    {
        Assert.Equal(ListReadError.MalformedQuotes, ListCsvReader.Read(Bytes(csv)).Error);
    }

    [Fact]
    public void Read_OneEntryOverTheLimit_IsRefused()
    {
        static byte[] Films(int count)
        {
            var csv = new StringBuilder("Title,Year\r\n");
            for (var i = 0; i < count; i++)
            {
                csv.Append("Film ").Append(i).Append(",2000\r\n");
            }

            return Bytes(csv.ToString());
        }

        Assert.Equal(ListCsvReader.MaxEntries, ListCsvReader.Read(Films(ListCsvReader.MaxEntries)).Document!.Entries.Count);
        Assert.Equal(ListReadError.TooManyEntries, ListCsvReader.Read(Films(ListCsvReader.MaxEntries + 1)).Error);
    }

    [Theory]
    [InlineData("Title\r\nWings\r\n")]
    [InlineData("Name,Position\r\nWings,1\r\n")]
    public void Read_AGenericFileWithNeitherAYearNorAnIdColumn_IsRefused_SinceNoEntryCouldEverBeMatched(string csv)
    {
        var result = ListCsvReader.Read(Bytes(csv));

        Assert.Equal(ListReadError.NoYearOrId, result.Error);
        Assert.Null(result.Document);
    }

    [Theory]
    [InlineData("Title,tmdbID\r\nThe Matrix,603\r\n")]
    [InlineData("imdbID\r\ntt0133093\r\n")]
    [InlineData("Name,Year\r\nThe Matrix,1999\r\n")]
    public void Read_AGenericFileWithAYearOrAnIdColumn_IsRead(string csv)
    {
        var result = ListCsvReader.Read(Bytes(csv));

        Assert.Equal(ListReadError.None, result.Error);
        Assert.Single(result.Document!.Entries);
    }

    private static byte[] Bytes(string text) => new UTF8Encoding(false).GetBytes(text);
}
