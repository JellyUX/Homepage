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
    /// <summary>Describes a list from the read of its stored description.</summary>
    /// <param name="id">The id of the list.</param>
    /// <param name="read">The read of its description.</param>
    /// <returns>The summary; a list that cannot be read keeps its id and says it is damaged.</returns>
    public static ImportedListSummary From(Guid id, StoredRead<StoredList> read) =>
        read.Value is { } list
            ? new(id, list.Name, list.EntryCount, list.SkippedRows, list.ImportedAtUtc, list.UpdatedAtUtc, read.PrimaryDamaged)
            : new(id, string.Empty, 0, 0, null, null, true);
}

/// <summary>Why a list request was refused.</summary>
/// <param name="Error">A stable code: a <see cref="ListReadError"/> name, or the name of the refusal.</param>
public sealed record ImportedListError(string Error);
