namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>The file formats an imported list is read from.</summary>
public enum ImportedListFormat
{
    /// <summary>A list exported by Letterboxd (<c>Letterboxd list export v7</c>).</summary>
    LetterboxdList,

    /// <summary>A CSV whose first line names its columns (the Letterboxd import format).</summary>
    GenericCsv
}

/// <summary>Why a file was refused as a list.</summary>
public enum ListReadError
{
    /// <summary>The file was read.</summary>
    None,

    /// <summary>The file is empty or holds no entry.</summary>
    Empty,

    /// <summary>The file is larger than <see cref="ListCsvReader.MaxBytes"/>.</summary>
    TooLarge,

    /// <summary>The file is not valid UTF-8.</summary>
    NotUtf8,

    /// <summary>The file is not text.</summary>
    NotText,

    /// <summary>No known header line was found.</summary>
    UnknownHeader,

    /// <summary>A quoted value is not closed, or is followed by text.</summary>
    MalformedQuotes,

    /// <summary>The file holds more than <see cref="ListCsvReader.MaxEntries"/> entries.</summary>
    TooManyEntries,

    /// <summary>The file names its entries by title only, without a year or an identifier: none could be matched.</summary>
    NoYearOrId
}

/// <summary>One line of an imported list.</summary>
/// <param name="Position">The rank of the entry in the list, from 1.</param>
/// <param name="Title">The title as written in the file, cut to <see cref="ListCsvReader.MaxTitleLength"/>; empty when the line only carries an id.</param>
/// <param name="Year">The four-digit year, or null.</param>
/// <param name="Url">The Letterboxd address of the entry, kept as an identifier and never requested, or null.</param>
/// <param name="TmdbId">The TMDb id, or null.</param>
/// <param name="ImdbId">The IMDb id, or null.</param>
public sealed record ImportedListEntry(int Position, string Title, int? Year, string? Url, string? TmdbId, string? ImdbId);

/// <summary>A list read from a file. The description of a Letterboxd list is never kept.</summary>
/// <param name="Format">The format the file was read as.</param>
/// <param name="Name">The name the file gives the list, or null.</param>
/// <param name="Entries">The entries, in file order.</param>
/// <param name="SkippedRows">The number of lines left out because they carry neither a title nor an id.</param>
public sealed record ImportedListDocument(
    ImportedListFormat Format,
    string? Name,
    IReadOnlyList<ImportedListEntry> Entries,
    int SkippedRows);

/// <summary>The outcome of reading a file as a list.</summary>
/// <param name="Error">Why the file was refused, or <see cref="ListReadError.None"/>.</param>
/// <param name="Document">The list, or null when the file was refused.</param>
public sealed record ListReadResult(ListReadError Error, ImportedListDocument? Document);
