namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>Where the matching of a list stands.</summary>
public enum ListMatchingState
{
    /// <summary>The list was never matched, or its file changed since.</summary>
    Pending,

    /// <summary>A matching is queued or running; the figures are those of the previous one.</summary>
    Running,

    /// <summary>The figures are those of the current file.</summary>
    Done
}

/// <summary>What the TMDb search did for the entries the library did not answer.</summary>
public enum ListTmdbState
{
    /// <summary>No entry needed a search.</summary>
    NotNeeded,

    /// <summary>No TMDb key is configured: nothing was searched.</summary>
    NoKey,

    /// <summary>Every entry that needed a search got an answer.</summary>
    Done,

    /// <summary>TMDb did not answer for some entries; matching the list again asks for them.</summary>
    Partial
}

/// <summary>What a matching of a list wrote; the plugin computes it again from the source file.</summary>
public sealed class ListMatches
{
    /// <summary>Gets or sets the format of the file.</summary>
    public int Format { get; set; }

    /// <summary>Gets or sets the SHA-256 of the source file that was matched.</summary>
    public string SourceSha256 { get; set; } = string.Empty;

    /// <summary>Gets or sets when the matching ended.</summary>
    public DateTime MatchedAtUtc { get; set; }

    /// <summary>Gets or sets the number of movies and series the library held.</summary>
    public int LibraryItemCount { get; set; }

    /// <summary>Gets or sets what the TMDb search did.</summary>
    public ListTmdbState TmdbState { get; set; }

    /// <summary>Gets or sets a value indicating whether the corrections could not be read and were left out.</summary>
    public bool CorrectionsDamaged { get; set; }

    /// <summary>Gets or sets the match of each entry, in list order.</summary>
    public IReadOnlyList<ListEntryMatch> Entries { get; set; } = [];
}

/// <summary>The matching report of a list, as the admin route answers it.</summary>
public sealed class ListReport
{
    /// <summary>Gets or sets the list.</summary>
    public required ImportedListSummary List { get; set; }

    /// <summary>Gets or sets where the matching stands.</summary>
    public ListMatchingState State { get; set; }

    /// <summary>Gets or sets when the figures were computed, or null.</summary>
    public DateTime? MatchedAtUtc { get; set; }

    /// <summary>Gets or sets the number of movies and series the library held.</summary>
    public int LibraryItemCount { get; set; }

    /// <summary>Gets or sets what the TMDb search did.</summary>
    public ListTmdbState TmdbState { get; set; }

    /// <summary>Gets or sets the number of entries TMDb was not asked about, or did not answer for.</summary>
    public int TmdbUnsearched { get; set; }

    /// <summary>Gets or sets a value indicating whether the corrections could not be read and were left out.</summary>
    public bool CorrectionsDamaged { get; set; }

    /// <summary>Gets or sets the number of entries.</summary>
    public int Total { get; set; }

    /// <summary>Gets or sets the number of entries matched to a library item.</summary>
    public int Found { get; set; }

    /// <summary>Gets or sets the number of entries matched by an id of the file.</summary>
    public int FoundById { get; set; }

    /// <summary>Gets or sets the number of entries matched by title and exact year.</summary>
    public int FoundByTitle { get; set; }

    /// <summary>Gets or sets the number of entries matched by a correction.</summary>
    public int FoundByCorrection { get; set; }

    /// <summary>Gets or sets the entries without a match.</summary>
    public IReadOnlyList<ListEntryMatch> NotFound { get; set; } = [];

    /// <summary>Gets or sets the entries several library items could be.</summary>
    public IReadOnlyList<ListEntryMatch> Ambiguous { get; set; } = [];

    /// <summary>Gets or sets the entries matched with a year one off.</summary>
    public IReadOnlyList<ListEntryMatch> MatchedByYearTolerance { get; set; } = [];

    /// <summary>Gets or sets the entries matched through a TMDb search.</summary>
    public IReadOnlyList<ListEntryMatch> MatchedByTmdb { get; set; } = [];

    /// <summary>Gets or sets the entries an administrator corrected: pinned to a title, or kept without a match.</summary>
    public IReadOnlyList<ListEntryMatch> Corrected { get; set; } = [];

    /// <summary>Gives the figures of the report without its entries.</summary>
    /// <returns>The summary.</returns>
    public ListMatchingSummary Summarize() =>
        new(State, Total, Found, NotFound.Count, Ambiguous.Count, MatchedByTmdb.Count, TmdbState, CorrectionsDamaged);
}

/// <summary>A correction sent by the administrator.</summary>
public sealed class ListCorrectionRequest
{
    /// <summary>Gets or sets the key of the entry, as the report gives it.</summary>
    public string? Key { get; set; }

    /// <summary>Gets or sets the library item to pin the entry to.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets a value indicating whether the entry must stay without a match. With neither, the correction is removed.</summary>
    public bool NoMatch { get; set; }
}

/// <summary>How saving a correction ended.</summary>
public enum ListCorrectionOutcome
{
    /// <summary>The correction was saved and the list is matched again.</summary>
    Saved,

    /// <summary>There is no such list.</summary>
    UnknownList,

    /// <summary>The list has no entry with this key.</summary>
    UnknownEntry,

    /// <summary>The library has no movie or series with this id.</summary>
    UnknownItem,

    /// <summary>A stored file of the list is damaged.</summary>
    Damaged,

    /// <summary>The disk refused the write.</summary>
    NotStored
}
