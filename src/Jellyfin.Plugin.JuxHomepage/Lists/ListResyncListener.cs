using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>
/// Hosted service that matches the imported lists again when the library changes: once at the end of a
/// library scan, or after a quiet period when a movie or a series is added, removed or edited outside a
/// scan (an identifier added to a title lets an entry find it). At server start it matches the lists a
/// stopped server left unmatched. A saved configuration brings the collections of its list sections in
/// line, and a changed collection drops the pages of the list sections. At server start and every hour, the
/// files of the lists deleted a day ago are erased.
/// </summary>
public sealed class ListResyncListener : IHostedService, IDisposable
{
    /// <summary>How long a deleted list keeps its files, so a configuration restored meanwhile finds its list.</summary>
    internal static readonly TimeSpan DeletedListLifetime = TimeSpan.FromHours(24);

    /// <summary>How often the deleted lists are looked at.</summary>
    internal static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(1);

    private readonly ILibraryManager _libraryManager;
    private readonly ITaskManager _taskManager;
    private readonly ListMatchingService _matching;
    private readonly ImportedListStore _store;
    private readonly ListCollectionService _collections;
    private readonly SectionResultCache _pages;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly ILogger<ListResyncListener> _logger;
    private readonly LibraryChangeBatcher _libraryChanges;
    private readonly ConfigurationBackup _backup;
    private readonly ITimer _purgeTimer;
    private readonly ServerStartedRun _startRun = new();
    private readonly CancellationTokenSource _stopping = new();
    private EventHandler<BasePluginConfiguration>? _configurationHandler;

    /// <summary>Initializes a new instance of the <see cref="ListResyncListener"/> class.</summary>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="taskManager">Jellyfin task manager, which tells when a library scan runs.</param>
    /// <param name="matching">The matching of the lists.</param>
    /// <param name="collections">The collections of the lists.</param>
    /// <param name="pages">The section page cache.</param>
    /// <param name="lifetime">Tells when the server has started.</param>
    /// <param name="timeProvider">Time source of the quiet delay between library changes.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="store">The imported lists.</param>
    /// <param name="backup">The copy of the configuration, which tells when the configuration may be lost.</param>
    public ListResyncListener(
        ILibraryManager libraryManager,
        ITaskManager taskManager,
        ListMatchingService matching,
        ListCollectionService collections,
        SectionResultCache pages,
        IHostApplicationLifetime lifetime,
        TimeProvider timeProvider,
        ILogger<ListResyncListener> logger,
        ImportedListStore store,
        ConfigurationBackup backup)
    {
        _store = store;
        _backup = backup;
        _purgeTimer = timeProvider.CreateTimer(_ => PurgeDeletedLists(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _libraryManager = libraryManager;
        _taskManager = taskManager;
        _matching = matching;
        _collections = collections;
        _pages = pages;
        _lifetime = lifetime;
        _logger = logger;
        _libraryChanges = new LibraryChangeBatcher(_ => _matching.QueueAll(), timeProvider, logger);
    }

    /// <inheritdoc/>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded += OnLibraryChanged;
        _libraryManager.ItemUpdated += OnLibraryChanged;
        _libraryManager.ItemRemoved += OnLibraryChanged;
        _taskManager.TaskExecuting += _libraryChanges.OnTaskExecuting;
        _taskManager.TaskCompleted += OnTaskCompleted;
        _taskManager.TaskCompleted += _libraryChanges.OnTaskCompleted;
        _collections.CollectionChanged += OnCollectionChanged;
        _configurationHandler = (_, _) => OnConfigurationChanged();
        if (Plugin.Instance is not null)
        {
            Plugin.Instance.ConfigurationChanged += _configurationHandler;
        }

        _startRun.Register(_lifetime, _ =>
        {
            EventHandlerGuard.Run(_logger, nameof(ListMatchingService.QueuePending), _matching.QueuePending);
            PurgeDeletedLists();
            _purgeTimer.Change(PurgeInterval, PurgeInterval);
            return Task.CompletedTask;
        });
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        _libraryManager.ItemAdded -= OnLibraryChanged;
        _libraryManager.ItemUpdated -= OnLibraryChanged;
        _libraryManager.ItemRemoved -= OnLibraryChanged;
        _taskManager.TaskExecuting -= _libraryChanges.OnTaskExecuting;
        _taskManager.TaskCompleted -= OnTaskCompleted;
        _taskManager.TaskCompleted -= _libraryChanges.OnTaskCompleted;
        _collections.CollectionChanged -= OnCollectionChanged;
        if (Plugin.Instance is not null && _configurationHandler is not null)
        {
            Plugin.Instance.ConfigurationChanged -= _configurationHandler;
        }

        _startRun.Stop();
        _purgeTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _stopping.Cancel();
        return Task.CompletedTask;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _libraryChanges.Dispose();
        _purgeTimer.Dispose();
        _startRun.Dispose();
        _stopping.Dispose();
    }

    /// <summary>
    /// Erases the files of the lists deleted <see cref="DeletedListLifetime"/> ago. While a blank
    /// configuration waits for the administrator to restore the copy of the former one, no section shows
    /// any list: the lists are then left alone.
    /// </summary>
    internal void PurgeDeletedLists() =>
        EventHandlerGuard.Run(_logger, nameof(PurgeDeletedLists), () =>
        {
            // Asked list by list inside the purge: a section saved meanwhile is seen.
            _store.Purge(id => _collections.AttachedLists().Contains(id), DeletedListLifetime, markUnattached: !_backup.IsResetPending);
        });

    /// <summary>Brings the collection of every list a section shows in line with its matching.</summary>
    /// <returns>A task that ends when every collection was looked at.</returns>
    internal async Task SyncAttachedAsync()
    {
        foreach (var listId in _collections.AttachedLists())
        {
            try
            {
                await _collections.SyncAsync(listId, _stopping.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "The collection of list {ListId} could not be brought in line.", listId);
            }
        }
    }

    private void OnConfigurationChanged() =>
        EventHandlerGuard.Run(_logger, nameof(OnConfigurationChanged), () => _ = Task.Run(SyncAttachedAsync));

    private void OnCollectionChanged(Guid listId) =>
        EventHandlerGuard.Run(_logger, nameof(OnCollectionChanged), () => _pages.ClearSources([SectionSources.Lists]));

    private void OnLibraryChanged(object? sender, ItemChangeEventArgs e) =>
        EventHandlerGuard.Run(_logger, nameof(OnLibraryChanged), () =>
        {
            if (e.Item is Movie or Series)
            {
                _libraryChanges.Changed(SectionSources.Lists);
            }
            else if (e.Item is BoxSet { DisplayOrder: not ListCollectionService.ListDisplayOrder } collection)
            {
                _ = Task.Run(() => KeepListOrderAsync(collection.Id));
            }
        });

    // Off the thread that saved the collection: the save can come from a change this plugin is making.
    private async Task KeepListOrderAsync(Guid collectionId)
    {
        try
        {
            await _collections.KeepListOrderAsync(collectionId, _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The server is stopping.
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not put collection {CollectionId} back in list order.", collectionId);
        }
    }

    // A scan that changed no title still ends with a matching: an entry TMDb did not answer for is asked
    // again. The change is noted before the batcher, subscribed next, hears the scan end.
    private void OnTaskCompleted(object? sender, TaskCompletionEventArgs e)
    {
        if (e.Task.ScheduledTask.Key == LibraryChangeBatcher.LibraryScanTaskKey)
        {
            _libraryChanges.Changed(SectionSources.Lists);
        }
    }
}
