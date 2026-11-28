using System.Globalization;
using System.Text;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>
/// Reads an uploaded file as a list, driven by its header: a Letterboxd list export (first line
/// <c>Letterboxd list export v7</c>, a block describing the list, then the films under
/// <c>Position,Name,Year,URL,Description</c>, wherever a multi-line description pushes that line), or a CSV
/// whose first line names its columns (<c>Title</c> or <c>Name</c>, <c>Year</c>, <c>tmdbID</c>,
/// <c>imdbID</c>, <c>LetterboxdURI</c>). A file is read whole or refused: nothing is guessed from a file
/// that is too large, not UTF-8, not text, without a known header or with a quote left open.
/// </summary>
public static class ListCsvReader
{
    /// <summary>The largest file read, in bytes.</summary>
    public const int MaxBytes = 1_048_576;

    /// <summary>The largest number of entries a list holds.</summary>
    public const int MaxEntries = 5000;

    /// <summary>The longest title or list name kept; longer text is cut.</summary>
    public const int MaxTitleLength = 200;

    private const string LetterboxdFirstLine = "Letterboxd list export v7";

    private static readonly string[] _letterboxdFilmHeader = ["Position", "Name", "Year", "URL", "Description"];
    private static readonly string[] _letterboxdListHeader = ["Date", "Name", "Tags", "URL", "Description"];
    private static readonly string[] _titleColumns = ["Title", "Name"];
    private static readonly string[] _urlColumns = ["LetterboxdURI", "Letterboxd URI", "URL"];
    private static readonly string[] _letterboxdHosts = ["boxd.it", "letterboxd.com", "www.letterboxd.com"];
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads the bytes of an uploaded file.</summary>
    /// <param name="bytes">The file, as sent.</param>
    /// <returns>The list, or why the file was refused.</returns>
    public static ListReadResult Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaxBytes)
        {
            return Refused(ListReadError.TooLarge);
        }

        if (bytes.StartsWith(Encoding.UTF8.Preamble))
        {
            bytes = bytes[Encoding.UTF8.Preamble.Length..];
        }

        if (bytes.Contains((byte)0))
        {
            return Refused(ListReadError.NotText);
        }

        string text;
        try
        {
            text = _strictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Refused(ListReadError.NotUtf8);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return Refused(ListReadError.Empty);
        }

        var isLetterboxd = FirstLine(text).Equals(LetterboxdFirstLine, StringComparison.Ordinal);

        // The Letterboxd export doubles its quotes; the import format it documents escapes them with a
        // backslash, so a generic file is read that way when the doubled reading fails.
        if (!TryParse(text, backslashEscapes: false, out var records)
            && (isLetterboxd || !TryParse(text, backslashEscapes: true, out records)))
        {
            return Refused(ListReadError.MalformedQuotes);
        }

        return isLetterboxd ? ReadLetterboxdList(records) : ReadGenericCsv(records);
    }

    private static ListReadResult Refused(ListReadError error) => new(error, null);

    private static string FirstLine(string text)
    {
        var end = text.AsSpan().IndexOfAny('\r', '\n');
        return end < 0 ? text : text[..end];
    }

    private static ListReadResult ReadLetterboxdList(List<string[]> records)
    {
        var header = records.FindIndex(r => r.AsSpan().SequenceEqual(_letterboxdFilmHeader));
        if (header < 0)
        {
            return Refused(ListReadError.UnknownHeader);
        }

        var name = records.Count > 2 && records[1].AsSpan().SequenceEqual(_letterboxdListHeader) && records[2].Length > 1
            ? Cut(records[2][1])
            : null;
        var entries = new List<ImportedListEntry>();
        var skipped = 0;
        foreach (var record in records.Skip(header + 1).Where(r => !IsBlank(r)))
        {
            var title = Cut(Field(record, 1));
            if (title.Length == 0)
            {
                skipped++;
                continue;
            }

            if (entries.Count == MaxEntries)
            {
                return Refused(ListReadError.TooManyEntries);
            }

            entries.Add(new ImportedListEntry(
                PositionOf(Field(record, 0), entries.Count + 1),
                title,
                YearOf(Field(record, 2)),
                LetterboxdUrlOf(Field(record, 3)),
                null,
                null));
        }

        return Finish(ImportedListFormat.LetterboxdList, string.IsNullOrEmpty(name) ? null : name, entries, skipped);
    }

    private static ListReadResult ReadGenericCsv(List<string[]> records)
    {
        var header = records[0];
        var title = ColumnOf(header, _titleColumns);
        var tmdb = ColumnOf(header, "tmdbID");
        var imdb = ColumnOf(header, "imdbID");
        if (title < 0 && tmdb < 0 && imdb < 0)
        {
            return Refused(ListReadError.UnknownHeader);
        }

        var year = ColumnOf(header, "Year");
        if (year < 0 && tmdb < 0 && imdb < 0)
        {
            // A title is never matched on its name alone: such a list would stay empty for good.
            return Refused(ListReadError.NoYearOrId);
        }

        var url = ColumnOf(header, _urlColumns);
        var position = ColumnOf(header, "Position");
        var entries = new List<ImportedListEntry>();
        var skipped = 0;
        foreach (var record in records.Skip(1).Where(r => !IsBlank(r)))
        {
            var entryTitle = Cut(Field(record, title));
            var tmdbId = TmdbIdOf(Field(record, tmdb));
            var imdbId = ImdbIdOf(Field(record, imdb));
            if (entryTitle.Length == 0 && tmdbId is null && imdbId is null)
            {
                skipped++;
                continue;
            }

            if (entries.Count == MaxEntries)
            {
                return Refused(ListReadError.TooManyEntries);
            }

            entries.Add(new ImportedListEntry(
                PositionOf(Field(record, position), entries.Count + 1),
                entryTitle,
                YearOf(Field(record, year)),
                LetterboxdUrlOf(Field(record, url)),
                tmdbId,
                imdbId));
        }

        return Finish(ImportedListFormat.GenericCsv, null, entries, skipped);
    }

    private static ListReadResult Finish(ImportedListFormat format, string? name, List<ImportedListEntry> entries, int skipped) =>
        entries.Count == 0
            ? Refused(ListReadError.Empty)
            : new ListReadResult(ListReadError.None, new ImportedListDocument(format, name, entries, skipped));

    private static int ColumnOf(string[] header, params string[] names) =>
        Array.FindIndex(header, h => names.Contains(h.Trim(), StringComparer.OrdinalIgnoreCase));

    private static string Field(string[] record, int index) =>
        index >= 0 && index < record.Length ? record[index].Trim() : string.Empty;

    private static bool IsBlank(string[] record) => record.All(string.IsNullOrWhiteSpace);

    /// <summary>
    /// Cleans a name or a title: control characters and runs of white space become one space, and the text
    /// is cut to <see cref="MaxTitleLength"/>.
    /// </summary>
    /// <param name="value">The text as written.</param>
    /// <returns>The cleaned text; may be empty.</returns>
    internal static string Cut(string value)
    {
        value = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string(word.Where(c => !char.IsControl(c)).ToArray()))
            .Where(word => word.Length > 0));
        if (value.Length <= MaxTitleLength)
        {
            return value;
        }

        // Never leave half of a surrogate pair at the end.
        var length = char.IsHighSurrogate(value[MaxTitleLength - 1]) ? MaxTitleLength - 1 : MaxTitleLength;
        return value[..length].TrimEnd();
    }

    private static int PositionOf(string value, int fallback) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var position) && position > 0 ? position : fallback;

    private static int? YearOf(string value) =>
        value.Length == 4 && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var year) ? year : null;

    private static string? TmdbIdOf(string value) =>
        value.Length is > 0 and <= 10 && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            ? id.ToString(CultureInfo.InvariantCulture)
            : null;

    private static string? ImdbIdOf(string value) =>
        value.Length is >= 9 and <= 11 && value.StartsWith("tt", StringComparison.Ordinal) && value.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0
            ? value
            : null;

    // The address is an identifier of the entry: it is kept only when it names Letterboxd, and never requested.
    private static string? LetterboxdUrlOf(string value) =>
        value.Length is > 0 and <= MaxTitleLength
        && Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
        && _letterboxdHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase)
            ? value
            : null;

    /// <summary>
    /// Splits the text into records of fields (RFC 4180: a quoted field may hold commas, line breaks and
    /// doubled quotes). A quote opens a field only at its start; a closed quoted field must be followed
    /// by a comma or a line break.
    /// </summary>
    private static bool TryParse(string text, bool backslashEscapes, out List<string[]> records)
    {
        records = [];
        var fields = new List<string>();
        var field = new StringBuilder();
        var index = 0;
        while (index < text.Length)
        {
            if (text[index] == '"')
            {
                if (!TryReadQuoted(text, ref index, backslashEscapes, field))
                {
                    return false;
                }
            }
            else
            {
                while (index < text.Length && text[index] is not (',' or '\r' or '\n'))
                {
                    field.Append(text[index++]);
                }
            }

            fields.Add(field.ToString());
            field.Clear();
            if (index < text.Length && text[index] == ',')
            {
                index++;
                if (index == text.Length)
                {
                    fields.Add(string.Empty);
                }

                continue;
            }

            records.Add([.. fields]);
            fields.Clear();
            if (index < text.Length)
            {
                index += text[index] == '\r' && index + 1 < text.Length && text[index + 1] == '\n' ? 2 : 1;
            }
        }

        // A last line that ends with a comma and no line break is still a record.
        if (fields.Count > 0)
        {
            records.Add([.. fields]);
        }

        return true;
    }

    private static bool TryReadQuoted(string text, ref int index, bool backslashEscapes, StringBuilder field)
    {
        index++;
        while (index < text.Length)
        {
            var c = text[index];
            var next = index + 1 < text.Length ? text[index + 1] : '\0';
            if ((c == '"' && next == '"') || (backslashEscapes && c == '\\' && next == '"'))
            {
                field.Append('"');
                index += 2;
            }
            else if (c == '"')
            {
                index++;
                return index == text.Length || text[index] is ',' or '\r' or '\n';
            }
            else
            {
                field.Append(c);
                index++;
            }
        }

        return false;
    }
}
