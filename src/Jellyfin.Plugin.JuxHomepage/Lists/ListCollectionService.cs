using System.Collections.Concurrent;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>How deleting the collection of a list ended.</summary>
public enum ListCollectionRemoval
{
    /// <summary>The list has no collection, or it was already gone from Jellyfin.</summary>
    None,

    /// <summary>The collection was deleted; the movies and series it held are untouched.</summary>
    Deleted,

    /// <summary>The collection is not a container Jellyfin keeps under its own data folder: left in place.</summary>
    Refused
}

/// <summary>
/// Keeps one Jellyfin collection per imported list that a section shows, holding the matched titles in the
/// order of the list. The list decides: a title added by hand is removed, a collection deleted in Jellyfin
/// is made again. Jellyfin only appends to a collection, so a title that enters the middle of the list
/// rebuilds the collection from that position on. The collection is made in display order
/// <c>Default</c>, the only one that shows the titles as they were added.
/// </summary>
public sealed class ListCollectionService : IDisposable
{
    /// <summary>The display order of a collection that keeps the order its titles were added in.</summary>
    internal const string ListDisplayOrder = "Default";

    private readonly ImportedListStore _store;
    private readonly ICollectionManager _collections;
    private readonly ILibraryManager _libraryManager;
    private readonly IApplicationPaths _paths;
    private readonly Func<PluginConfiguration?> _getConfiguration;
    private readonly ILogger<ListCollectionService> _logger;
    private readonly SemaphoreSlim _oneWriteAtATime = new(1, 1);
    private readonly ConcurrentDictionary<Guid, Guid?> _collectionOfList = new();

    /// <summary>Initializes a new instance of the <see cref="ListCollectionService"/> class.</summary>
    /// <param name="store">The imported lists.</param>
    /// <param name="collections">Jellyfin collection manager.</param>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="paths">Jellyfin paths, which tell where Jellyfin keeps its own collections.</param>
    /// <param name="getConfiguration">Accessor of the current plugin configuration.</param>
    /// <param name="logger">Logger.</param>
    public ListCollectionService(
        ImportedListStore store,
        ICollectionManager collections,
        ILibraryManager libraryManager,
        IApplicationPaths paths,
        Func<PluginConfiguration?> getConfiguration,
        ILogger<ListCollectionService> logger)
    {
        _store = store;
        _collections = collections;
        _libraryManager = libraryManager;
        _paths = paths;
        _getConfiguration = getConfiguration;
        _logger = logger;
    }

    /// <summary>Raised when the collection of a list was made, or its titles changed.</summary>
    public event Action<Guid>? CollectionChanged;

    /// <summary>Returns the lists a section of the configuration shows.</summary>
    /// <returns>The ids of the lists, without repeats.</returns>
    public IReadOnlyList<Guid> AttachedLists() =>
        [.. (_getConfiguration()?.Widgets ?? [])
            .Where(row => row.WidgetType == ImportedListWidget.TypeName)
            .Select(row => Guid.TryParse(row.ExtraParams.FirstOrDefault(param => param.Key == WidgetConfig.ValueParam)?.Value, out var id) ? id : Guid.Empty)
            .Where(id => !id.Equals(Guid.Empty))
            .Distinct()];

    /// <summary>
    /// Returns the titles of the collection of a list, in the order of the collection, whoever may see them.
    /// </summary>
    /// <param name="listId">The list.</param>
    /// <returns>The ids of the titles; none when the list has no collection.</returns>
    public IReadOnlyList<Guid> ItemIdsOf(Guid listId) =>
        AttachedLists().Contains(listId) && Find(CollectionIdOf(listId)) is { } collection ? IdsOf(collection) : [];

    /// <summary>Forgets which collection each list has, after the stored lists were replaced by an import.</summary>
    public void Forget() => _collectionOfList.Clear();

    /// <summary>
    /// Brings the collection of a list in line with its last matching. Nothing is done for a list no section
    /// shows, nor is an empty collection made.
    /// </summary>
    /// <param name="listId">The list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that ends when the collection holds the matched titles in list order.</returns>
    public async Task SyncAsync(Guid listId, CancellationToken cancellationToken)
    {
        await _oneWriteAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!AttachedLists().Contains(listId))
            {
                return;
            }

            // A section saved again for a list deleted meanwhile brings the list back.
            _store.Undelete(listId);
            if (_store.Read(listId).Value is not { } list
                || _store.ReadDerived<ListMatches>(listId, ListMatchingService.MatchesFileName) is not { } matches)
            {
                return;
            }

            var wanted = matches.Entries
                .Where(entry => entry is { Status: ListMatchStatus.Found, ItemId: not null })
                .Select(entry => entry.ItemId!.Value)
                .Distinct()
                .Where(id => _libraryManager.GetItemById(id) is not null)
                .ToList();
            var collection = Find(list.CollectionId);
            var changed = false;
            if (collection is null)
            {
                if (wanted.Count == 0)
                {
                    return;
                }

                collection = await CreateAsync(list, cancellationToken).ConfigureAwait(false);
                changed = true;
            }
            else if (collection.DisplayOrder != ListDisplayOrder)
            {
                collection.DisplayOrder = ListDisplayOrder;
                await collection.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
                changed = true;
            }

            var current = IdsOf(collection);
            var kept = 0;
            while (kept < current.Count && kept < wanted.Count && current[kept].Equals(wanted[kept]))
            {
                kept++;
            }

            if (kept < current.Count)
            {
                await _collections.RemoveFromCollectionAsync(collection.Id, current.Skip(kept).ToList()).ConfigureAwait(false);
                changed = true;
            }

            if (kept < wanted.Count)
            {
                await _collections.AddToCollectionAsync(collection.Id, wanted.Skip(kept).ToList()).ConfigureAwait(false);
                changed = true;
            }

            if (changed)
            {
                _logger.LogInformation(
                    "List {ListId}: collection {CollectionId} now holds {Count} titles ({Kept} left in place).",
                    listId,
                    collection.Id,
                    wanted.Count,
                    kept);
                CollectionChanged?.Invoke(listId);
            }
        }
        finally
        {
            _oneWriteAtATime.Release();
        }
    }

    /// <summary>
    /// Puts the collection of a list a section shows back in list order when Jellyfin saved it in another
    /// one: the metadata refresh Jellyfin queues after each change of a collection can write the release
    /// date order back after the list order was set, and an administrator can change it by hand.
    /// </summary>
    /// <param name="collectionId">The collection Jellyfin just saved.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the order was put back.</returns>
    public async Task<bool> KeepListOrderAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        var listId = AttachedLists().Cast<Guid?>().FirstOrDefault(list => CollectionIdOf(list!.Value) == collectionId);
        if (listId is null)
        {
            return false;
        }

        await _oneWriteAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Find(collectionId) is not { } collection || collection.DisplayOrder == ListDisplayOrder)
            {
                return false;
            }

            collection.DisplayOrder = ListDisplayOrder;
            await collection.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("List {ListId}: collection {CollectionId} put back in list order.", listId, collectionId);
            CollectionChanged?.Invoke(listId.Value);
            return true;
        }
        finally
        {
            _oneWriteAtATime.Release();
        }
    }

    /// <summary>
    /// Deletes the collection of a list from Jellyfin: the container only, never a movie or a series it
    /// holds. A collection that is not a folder of Jellyfin's own collections is refused, since deleting
    /// another kind of folder could delete media files.
    /// </summary>
    /// <param name="listId">The list.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How it ended.</returns>
    public async Task<ListCollectionRemoval> DeleteCollectionAsync(Guid listId, CancellationToken cancellationToken)
    {
        await _oneWriteAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Find(CollectionIdOf(listId)) is not { } collection)
            {
                Detach(listId);
                return ListCollectionRemoval.None;
            }

            if (!IsJellyfinContainer(collection))
            {
                _logger.LogError(
                    "Collection {CollectionId} of list {ListId} is not kept under Jellyfin's collections folder ({Path}): it is left in place.",
                    collection.Id,
                    listId,
                    collection.Path);
                return ListCollectionRemoval.Refused;
            }

            _libraryManager.DeleteItem(collection, new DeleteOptions { DeleteFileLocation = true }, true);
            Detach(listId);
            _logger.LogInformation("List {ListId}: collection {CollectionId} deleted; its titles stay in the library.", listId, collection.Id);
            CollectionChanged?.Invoke(listId);
            return ListCollectionRemoval.Deleted;
        }
        finally
        {
            _oneWriteAtATime.Release();
        }
    }

    /// <summary>Leaves the collection of a list in Jellyfin and stops keeping it in line with the list.</summary>
    /// <param name="listId">The list.</param>
    public void Detach(Guid listId)
    {
        _store.Update(listId, list => list.CollectionId = null);
        _collectionOfList.TryRemove(listId, out _);
    }

    /// <inheritdoc/>
    public void Dispose() => _oneWriteAtATime.Dispose();

    private static List<Guid> IdsOf(BoxSet collection) =>
        [.. collection.LinkedChildren.Where(child => child.ItemId.HasValue).Select(child => child.ItemId!.Value)];

    // An id no list has is not remembered: the section route takes it from the request.
    private Guid? CollectionIdOf(Guid listId)
    {
        if (_collectionOfList.TryGetValue(listId, out var known))
        {
            return known;
        }

        var collectionId = _store.Read(listId).Value?.CollectionId;
        if (collectionId is not null)
        {
            _collectionOfList[listId] = collectionId;
        }

        return collectionId;
    }

    private BoxSet? Find(Guid? collectionId) =>
        collectionId is { } id ? _libraryManager.GetItemById(id) as BoxSet : null;

    // Jellyfin makes a collection as a folder of its own under DataPath/collections, which holds no media.
    private bool IsJellyfinContainer(BoxSet collection)
    {
        if (string.IsNullOrEmpty(collection.Path))
        {
            return false;
        }

        var root = Path.GetFullPath(Path.Combine(_paths.DataPath, "collections")) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(collection.Path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<BoxSet> CreateAsync(StoredList list, CancellationToken cancellationToken)
    {
        var name = list.Name.Length > 0 ? list.Name : WidgetNames.English(ImportedListWidget.TypeName);
        var collection = await _collections.CreateCollectionAsync(new CollectionCreationOptions { Name = name }).ConfigureAwait(false);

        // Jellyfin makes a collection in release date order.
        collection.DisplayOrder = ListDisplayOrder;
        await collection.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);
        _collectionOfList[list.Id] = collection.Id;
        if (_store.Update(list.Id, stored => stored.CollectionId = collection.Id) != ListWriteOutcome.Written)
        {
            _logger.LogError("Collection {CollectionId} was made for list {ListId} but could not be recorded: it is known until the server restarts.", collection.Id, list.Id);
        }

        return collection;
    }
}
