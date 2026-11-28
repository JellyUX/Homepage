namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>How the matching of a list entry ended.</summary>
public enum ListMatchStatus
{
    /// <summary>One library item matches.</summary>
    Found,

    /// <summary>No library item matches.</summary>
    NotFound,

    /// <summary>Several library items match and none can be preferred.</summary>
    Ambiguous
}

/// <summary>What matched a list entry to its library item.</summary>
public enum ListMatchMethod
{
    /// <summary>Nothing matched.</summary>
    None,

    /// <summary>A TMDb or IMDb id written in the file.</summary>
    Id,

    /// <summary>The title, or the original title, and the exact year.</summary>
    Title,

    /// <summary>The title and a year one off, when a single item answers.</summary>
    YearTolerance,

    /// <summary>The id a TMDb search gave for the title and year.</summary>
    Tmdb,

    /// <summary>A correction of the administrator.</summary>
    Manual
}

/// <summary>A library item an ambiguous entry could be.</summary>
/// <param name="Id">The item id.</param>
/// <param name="Name">The item name.</param>
public sealed record ListMatchCandidate(Guid Id, string Name);

/// <summary>The match of one list entry.</summary>
public sealed class ListEntryMatch
{
    /// <summary>Gets or sets the key corrections are attached to.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>Gets or sets the rank of the entry in the list.</summary>
    public int Position { get; set; }

    /// <summary>Gets or sets the title written in the file.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets the year written in the file.</summary>
    public int? Year { get; set; }

    /// <summary>Gets or sets how the matching ended.</summary>
    public ListMatchStatus Status { get; set; }

    /// <summary>Gets or sets what matched the entry.</summary>
    public ListMatchMethod Method { get; set; }

    /// <summary>Gets or sets the matched library item.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets the name of the matched library item.</summary>
    public string? ItemName { get; set; }

    /// <summary>Gets or sets the library items an ambiguous entry could be.</summary>
    public IReadOnlyList<ListMatchCandidate> Candidates { get; set; } = [];

    /// <summary>Gets or sets a value indicating whether a correction pins the entry to an item the library no longer holds.</summary>
    public bool CorrectionTargetMissing { get; set; }

    /// <summary>Gets or sets a value indicating whether TMDb was asked about the entry and answered.</summary>
    public bool TmdbSearched { get; set; }

    /// <summary>Gets or sets the TMDb id the search gave, whether or not the library holds it.</summary>
    public int? TmdbId { get; set; }
}

/// <summary>
/// Matches a list entry to the library without leaving the server: a correction first, then the ids the
/// file carries (movie, then series), then the folded title with the exact year against display names and
/// original titles, then a year one off when a single item answers. A title alone never matches.
/// </summary>
internal static class ListMatcher
{
    /// <summary>Matches one entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="index">The library.</param>
    /// <param name="corrections">The corrections of the list, by entry key.</param>
    /// <returns>The match.</returns>
    public static ListEntryMatch MatchLocal(ImportedListEntry entry, ListLibraryIndex index, IReadOnlyDictionary<string, ListCorrection> corrections)
    {
        var match = new ListEntryMatch
        {
            Key = ListKeys.OfEntry(entry),
            Position = entry.Position,
            Title = entry.Title,
            Year = entry.Year
        };

        if (corrections.TryGetValue(match.Key, out var correction))
        {
            if (correction.NoMatch)
            {
                match.Method = ListMatchMethod.Manual;
                return match.NotFound();
            }

            if (correction.ItemId is { } pinned && index.Contains(pinned))
            {
                return match.Found(pinned, ListMatchMethod.Manual, index);
            }

            // The pinned item left the library: the correction is kept, the entry is matched again on its own.
            match.CorrectionTargetMissing = correction.ItemId is not null;
        }

        // A TMDb id of a list file names a movie: movies and shows are numbered apart, so it is never tried on
        // the series. An IMDb id names one title of either kind.
        var byId = index.FindByTmdb(entry.TmdbId, series: false)
            ?? index.FindByImdb(entry.ImdbId, series: false)
            ?? index.FindByImdb(entry.ImdbId, series: true);
        if (byId is { } id)
        {
            return match.Found(id, ListMatchMethod.Id, index);
        }

        var title = ListKeys.FoldTitle(entry.Title);
        if (title.Length == 0 || entry.Year is not { } year)
        {
            return match.NotFound();
        }

        // An id the file gives and the library lacks still rules out a title that carries another id.
        IReadOnlyList<Guid> Named(bool series, params int[] years) =>
            index.FindByTitle(title, series, years).Where(candidate => !index.NamesAnotherTitle(candidate, series, entry.TmdbId, entry.ImdbId)).ToList();

        return Resolve(match, index, ListMatchMethod.Title, Named(false, year))
            ?? Resolve(match, index, ListMatchMethod.Title, Named(true, year))
            ?? Resolve(match, index, ListMatchMethod.YearTolerance, Named(false, year - 1, year + 1))
            ?? Resolve(match, index, ListMatchMethod.YearTolerance, Named(true, year - 1, year + 1))
            ?? match.NotFound();
    }

    /// <summary>Marks an entry as matched.</summary>
    /// <param name="match">The match.</param>
    /// <param name="id">The library item.</param>
    /// <param name="method">What matched it.</param>
    /// <param name="index">The library.</param>
    /// <returns>The same match.</returns>
    public static ListEntryMatch Found(this ListEntryMatch match, Guid id, ListMatchMethod method, ListLibraryIndex index)
    {
        match.Status = ListMatchStatus.Found;
        match.Method = method;
        match.ItemId = id;
        match.ItemName = index.NameOf(id);
        match.Candidates = [];
        return match;
    }

    private static ListEntryMatch NotFound(this ListEntryMatch match)
    {
        match.Status = ListMatchStatus.NotFound;
        return match;
    }

    private static ListEntryMatch? Resolve(ListEntryMatch match, ListLibraryIndex index, ListMatchMethod method, IReadOnlyList<Guid> ids)
    {
        switch (ids.Count)
        {
            case 0:
                return null;
            case 1:
                return match.Found(ids[0], method, index);
            default:
                match.Status = ListMatchStatus.Ambiguous;
                match.Candidates = ids.Select(id => new ListMatchCandidate(id, index.NameOf(id) ?? string.Empty)).ToList();
                return match;
        }
    }
}
