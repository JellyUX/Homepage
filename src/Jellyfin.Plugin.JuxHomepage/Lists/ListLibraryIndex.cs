using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>A movie or a series of the library, as the list matching sees it.</summary>
/// <param name="Id">The item id; the id of the primary version for an alternate version.</param>
/// <param name="IsSeries">Whether the item is a series.</param>
/// <param name="Name">The display name.</param>
/// <param name="OriginalTitle">The original title, or null.</param>
/// <param name="Year">The production year, or null.</param>
/// <param name="TmdbId">The TMDb id, or null.</param>
/// <param name="ImdbId">The IMDb id, or null.</param>
internal sealed record LibraryTitle(Guid Id, bool IsSeries, string Name, string? OriginalTitle, int? Year, string? TmdbId, string? ImdbId);

/// <summary>
/// The movies and series of the library by provider id and by folded title and year (display name and
/// original title), built with one library read. Movies and series are kept apart: a TMDb id names a
/// movie or a series, never both. Alternate versions of a movie count as their primary version.
/// </summary>
internal sealed class ListLibraryIndex
{
    private readonly Dictionary<Guid, LibraryTitle> _byId = [];
    private readonly Dictionary<string, Guid>[] _byTmdb = [new(StringComparer.Ordinal), new(StringComparer.Ordinal)];
    private readonly Dictionary<string, Guid>[] _byImdb = [new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, HashSet<Guid>>[] _byTitle = [new(StringComparer.Ordinal), new(StringComparer.Ordinal)];

    /// <summary>Initializes a new instance of the <see cref="ListLibraryIndex"/> class.</summary>
    /// <param name="titles">The movies and series of the library.</param>
    public ListLibraryIndex(IEnumerable<LibraryTitle> titles)
    {
        // The lowest id first, so the item kept for a provider id does not depend on the order of the read;
        // the sort is stable, so of two descriptions of one id the first given is kept.
        foreach (var title in titles.OrderBy(t => t.Id))
        {
            if (!_byId.TryAdd(title.Id, title))
            {
                continue;
            }

            var kind = title.IsSeries ? 1 : 0;
            if (!string.IsNullOrWhiteSpace(title.TmdbId))
            {
                _byTmdb[kind].TryAdd(title.TmdbId.Trim(), title.Id);
            }

            if (!string.IsNullOrWhiteSpace(title.ImdbId))
            {
                _byImdb[kind].TryAdd(title.ImdbId.Trim(), title.Id);
            }

            if (title.Year is { } year)
            {
                AddTitle(kind, title.Name, year, title.Id);
                AddTitle(kind, title.OriginalTitle, year, title.Id);
            }
        }
    }

    /// <summary>Gets the number of movies and series indexed.</summary>
    public int Count => _byId.Count;

    /// <summary>Reads the movies and series of the library once and indexes them.</summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <returns>The index.</returns>
    public static ListLibraryIndex Build(ILibraryManager libraryManager)
    {
        var items = libraryManager.GetItemList(new InternalItemsQuery
        {
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Series],
            Recursive = true,
            DtoOptions = new DtoOptions(false)
            {
                Fields = [ItemFields.ProviderIds, ItemFields.OriginalTitle],
                EnableImages = false,
                EnableUserData = false
            }
        });

        // A primary version before its alternates: the first description of an id is the one kept.
        return new ListLibraryIndex(items.OrderBy(item => PrimaryIdOf(item) == item.Id ? 0 : 1).Select(Describe));
    }

    /// <summary>The id an item is indexed under: the id of its primary version for an alternate version.</summary>
    /// <param name="item">The library item.</param>
    /// <returns>The id.</returns>
    public static Guid PrimaryIdOf(BaseItem item) =>
        item is Video { PrimaryVersionId: { } primaryId } && !primaryId.Equals(Guid.Empty) ? primaryId : item.Id;

    /// <summary>Tells whether the library holds this movie or series.</summary>
    /// <param name="id">The item id.</param>
    /// <returns>True when it does.</returns>
    public bool Contains(Guid id) => _byId.ContainsKey(id);

    /// <summary>The display name of an indexed item.</summary>
    /// <param name="id">The item id.</param>
    /// <returns>The name, or null.</returns>
    public string? NameOf(Guid id) => _byId.TryGetValue(id, out var title) ? title.Name : null;

    /// <summary>Finds the item carrying a TMDb id.</summary>
    /// <param name="tmdbId">The TMDb id.</param>
    /// <param name="series">Whether the id names a series.</param>
    /// <returns>The item id, or null.</returns>
    public Guid? FindByTmdb(string? tmdbId, bool series) =>
        tmdbId is not null && _byTmdb[series ? 1 : 0].TryGetValue(tmdbId, out var id) ? id : null;

    /// <summary>Finds the item carrying an IMDb id.</summary>
    /// <param name="imdbId">The IMDb id.</param>
    /// <param name="series">Whether to look among the series.</param>
    /// <returns>The item id, or null.</returns>
    public Guid? FindByImdb(string? imdbId, bool series) =>
        imdbId is not null && _byImdb[series ? 1 : 0].TryGetValue(imdbId, out var id) ? id : null;

    /// <summary>
    /// Tells whether an indexed item carries an id that contradicts the ids a list entry gives: another IMDb
    /// id, or for a movie another TMDb id (the TMDb id of an entry names a movie).
    /// </summary>
    /// <param name="id">The item id.</param>
    /// <param name="series">Whether the item is a series.</param>
    /// <param name="tmdbId">The TMDb id of the entry, or null.</param>
    /// <param name="imdbId">The IMDb id of the entry, or null.</param>
    /// <returns>True when the item is known to be another title.</returns>
    public bool NamesAnotherTitle(Guid id, bool series, string? tmdbId, string? imdbId)
    {
        if (!_byId.TryGetValue(id, out var title))
        {
            return false;
        }

        return (imdbId is not null && !string.IsNullOrWhiteSpace(title.ImdbId) && !string.Equals(title.ImdbId.Trim(), imdbId, StringComparison.OrdinalIgnoreCase))
            || (!series && tmdbId is not null && !string.IsNullOrWhiteSpace(title.TmdbId) && !string.Equals(title.TmdbId.Trim(), tmdbId, StringComparison.Ordinal));
    }

    /// <summary>
    /// Finds the items whose display name or original title folds to this title, in one of these years.
    /// Several copies of one title (same TMDb id) count as one, the lowest id.
    /// </summary>
    /// <param name="foldedTitle">A title from <see cref="ListKeys.FoldTitle"/>.</param>
    /// <param name="series">Whether to look among the series.</param>
    /// <param name="years">The years to look in.</param>
    /// <returns>The distinct items, in id order.</returns>
    public IReadOnlyList<Guid> FindByTitle(string foldedTitle, bool series, params int[] years)
    {
        var found = new SortedSet<Guid>();
        foreach (var year in years)
        {
            if (_byTitle[series ? 1 : 0].TryGetValue(ListKeys.TitleYear(foldedTitle, year), out var ids))
            {
                found.UnionWith(ids);
            }
        }

        if (found.Count > 1)
        {
            var tmdbIds = found.Select(id => _byId[id].TmdbId).Distinct(StringComparer.Ordinal).ToList();
            if (tmdbIds.Count == 1 && !string.IsNullOrWhiteSpace(tmdbIds[0]))
            {
                return [found.Min];
            }
        }

        return [.. found];
    }

    private static LibraryTitle Describe(BaseItem item) =>
        new(
            PrimaryIdOf(item),
            item is MediaBrowser.Controller.Entities.TV.Series,
            item.Name ?? string.Empty,
            item.OriginalTitle,
            item.ProductionYear ?? item.PremiereDate?.Year,
            item.GetProviderId(MetadataProvider.Tmdb),
            item.GetProviderId(MetadataProvider.Imdb));

    private void AddTitle(int kind, string? title, int year, Guid id)
    {
        var folded = ListKeys.FoldTitle(title ?? string.Empty);
        if (folded.Length == 0)
        {
            return;
        }

        var key = ListKeys.TitleYear(folded, year);
        if (!_byTitle[kind].TryGetValue(key, out var ids))
        {
            ids = [];
            _byTitle[kind][key] = ids;
        }

        ids.Add(id);
    }
}
