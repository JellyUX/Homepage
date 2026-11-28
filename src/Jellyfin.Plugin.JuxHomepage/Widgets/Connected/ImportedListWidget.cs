using Jellyfin.Data.Enums;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.TMDb.Models;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Library;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Widgets.Connected;

/// <summary>
/// Shows an imported list: the titles of the Jellyfin collection the plugin keeps for it
/// (<see cref="ListCollectionService"/>), in the order of the list unless the row asks for its own sort.
/// One section per list, told apart by the id of the list in <c>ExtraParams["value"]</c>, the convention
/// <see cref="DiscoverMoviesWidget"/> uses. A new row is a banner: a list is most often a ranking or a
/// selection worth putting forward.
/// </summary>
public sealed class ImportedListWidget : ConnectedWidgetBase<ImportedListWidget.ListTitle>, IWidget
{
    /// <summary>The widget type of an imported list section.</summary>
    public const string TypeName = "jux.connected.importedlist";

    /// <summary>The <c>ExtraParams</c> key of the id of the list.</summary>
    public const string ValueParam = WidgetConfig.ValueParam;

    /// <summary>
    /// The <c>ExtraParams</c> key of the order of the titles: <see cref="SortedOrder"/> for the sort of the
    /// row, anything else for the order of the list.
    /// </summary>
    public const string OrderParam = "order";

    /// <summary>The <see cref="OrderParam"/> value that sorts the titles the way the row says.</summary>
    public const string SortedOrder = "sort";

    private static readonly IReadOnlyList<string> ListSources = [SectionSources.Movies, SectionSources.Series, SectionSources.Lists];

    private readonly ListCollectionService _collections;
    private readonly WidgetItemFetcher _itemFetcher;

    /// <summary>Initializes a new instance of the <see cref="ImportedListWidget"/> class.</summary>
    /// <param name="userManager">Jellyfin user manager.</param>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="dtoService">Jellyfin DTO projection service.</param>
    /// <param name="collections">The collections of the imported lists.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="itemFetcher">Runs the section query in its configured order; a private one when null (tests).</param>
    public ImportedListWidget(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IDtoService dtoService,
        ListCollectionService collections,
        ILogger<ImportedListWidget> logger,
        WidgetItemFetcher? itemFetcher = null)
        : base(userManager, libraryManager, dtoService, logger)
    {
        _collections = collections;
        _itemFetcher = itemFetcher ?? new WidgetItemFetcher(libraryManager, dtoService);
    }

    /// <inheritdoc/>
    public override string WidgetType => TypeName;

    /// <inheritdoc/>
    public override string DefaultViewMode => WidgetViewMode.Portrait;

    /// <inheritdoc/>
    public override IReadOnlyList<string> Sources => ListSources;

    /// <inheritdoc/>
    public bool DefaultFeatured => true;

    /// <inheritdoc/>
    public override IReadOnlyList<WidgetExtraParam> DefaultExtraParams => [new WidgetExtraParam { Key = ValueParam, Value = string.Empty }];

    /// <inheritdoc/>
    /// <remarks>
    /// In list order the base class does it all: rights, banner and page. In the sort of the row, the
    /// library sorts the titles of the collection itself.
    /// </remarks>
    public override Task<WidgetResult> GetItemsAsync(WidgetPayload payload, CancellationToken cancellationToken)
    {
        if (payload.ExtraParams is not { } extra
            || !extra.TryGetValue(OrderParam, out var order)
            || order != SortedOrder
            || UserManager.GetUserById(payload.UserId) is not { } user)
        {
            return base.GetItemsAsync(payload, cancellationToken);
        }

        var titles = GetCachedItems(payload);
        if (titles.Count == 0)
        {
            return Task.FromResult(WidgetResult.Empty);
        }

        var query = LibrarySectionQuery.Create(user, FeaturedItems.DtoOptionsFor(payload), [BaseItemKind.Movie, BaseItemKind.Series]);
        query.ItemIds = [.. titles.Select(title => title.LibraryItemId!.Value)];
        return Task.FromResult(_itemFetcher.Fetch(WidgetType, user, query, payload));
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<ListTitle> GetCachedItems(WidgetPayload payload) =>
        Guid.TryParse(payload.AdditionalData, out var listId)
            ? [.. _collections.ItemIdsOf(listId).Select((id, position) => new ListTitle(position, id))]
            : [];

    /// <summary>A title of the collection of a list.</summary>
    /// <param name="Id">The position of the title in the collection.</param>
    /// <param name="LibraryItemId">The library item.</param>
    public sealed record ListTitle(int Id, Guid? LibraryItemId) : IExternalCacheItem
    {
        /// <inheritdoc/>
        public Guid? LibraryItemId { get; set; } = LibraryItemId;
    }
}
