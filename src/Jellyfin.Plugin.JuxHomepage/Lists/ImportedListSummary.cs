namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>An imported list, as the admin routes answer it.</summary>
/// <param name="Id">The id of the list.</param>
/// <param name="Name">The name of the list; empty when it has none or cannot be read.</param>
/// <param name="EntryCount">The number of entries read from the source file.</param>
/// <param name="SkippedRows">The number of lines of the source file left out.</param>
/// <param name="ImportedAtUtc">When the list was first imported, or null when it cannot be read.</param>
/// <param name="UpdatedAtUtc">When the source file was last sent, or null when it cannot be read.</param>
/// <param name="Damaged">Whether a stored file of the list is damaged.</param>
public sealed record ImportedListSummary(
    Guid Id,
    string Name,
    int EntryCount,
    int SkippedRows,
    DateTime? ImportedAtUtc,
    DateTime? UpdatedAtUtc,
    bool Damaged)
{
    /// <summary>Gets the format the source file was read as; empty when the list cannot be read.</summary>
    public string SourceFormat { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the plugin keeps a Jellyfin collection for the list.</summary>
    public bool HasCollection { get; init; }

    /// <summary>Gets where the matching of the list stands, when the route gives it.</summary>
    public ListMatchingSummary? Matching { get; init; }

    /// <summary>Describes a list from the read of its stored description.</summary>
    /// <param name="id">The id of the list.</param>
    /// <param name="read">The read of its description.</param>
    /// <returns>The summary; a list that cannot be read keeps its id and says it is damaged.</returns>
    public static ImportedListSummary From(Guid id, StoredRead<StoredList> read) =>
        read.Value is { } list
            ? new(id, list.Name, list.EntryCount, list.SkippedRows, list.ImportedAtUtc, list.UpdatedAtUtc, read.PrimaryDamaged)
            {
                SourceFormat = list.SourceFormat.ToString(),
                HasCollection = list.CollectionId is not null
            }
            : new(id, string.Empty, 0, 0, null, null, true);
}

/// <summary>The figures of the matching of a list, without its entries.</summary>
/// <param name="State">Where the matching stands.</param>
/// <param name="Total">The number of entries.</param>
/// <param name="Found">The number of entries matched to a library item.</param>
/// <param name="NotFound">The number of entries without a match.</param>
/// <param name="Ambiguous">The number of entries several library items could be.</param>
/// <param name="ByTmdb">The number of entries matched through a TMDb search.</param>
/// <param name="TmdbState">What the TMDb search did.</param>
/// <param name="CorrectionsDamaged">Whether the corrections could not be read and were left out.</param>
public sealed record ListMatchingSummary(
    ListMatchingState State,
    int Total,
    int Found,
    int NotFound,
    int Ambiguous,
    int ByTmdb,
    ListTmdbState TmdbState,
    bool CorrectionsDamaged);

/// <summary>Why a list request was refused.</summary>
/// <param name="Error">A stable code: a <see cref="ListReadError"/> name, or the name of the refusal.</param>
public sealed record ImportedListError(string Error);
