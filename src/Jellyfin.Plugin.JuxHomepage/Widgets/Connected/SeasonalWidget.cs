using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Querying;

namespace Jellyfin.Plugin.JuxHomepage.Widgets.Connected;

/// <summary>
/// A configurable seasonal widget that shows library items during the dates of its row (e.g. Halloween,
/// Christmas, every year), filtered by genres and/or tags. A section with neither filter is hidden
/// (TODO_V4.md 9.2, F-60), and so is one without dates (<see cref="RequiresDates"/>): the dates are those of
/// any section (<see cref="SectionDates"/>), checked when the layout is built.
/// <para>
/// Classified as <see cref="WidgetCategory.Admin"/>: the category names the data source, here the
/// local library (TODO_V4.md 6.4, F-37). The configuration page picks this widget's custom editor
/// (theme, genres, tags) by its <see cref="WidgetType"/>, not by its
/// category. The <c>jux.connected.</c> type prefix, the namespace and the documentation URL predate
/// this and are kept, since saved configuration rows reference the type.
/// </para>
/// <para>
/// Implements <see cref="IWidget"/> directly rather than subclassing <see cref="Admin.AdminWidgetBase"/>,
/// which only supports a single <c>ExtraParams["value"]</c> filter -- this widget needs several
/// independent extra parameters read straight from <see cref="WidgetPayload.ExtraParams"/>.
/// Multiple seasonal sections (one per preset, plus any admin-created custom ones) share the same
/// <see cref="WidgetType"/> and are told apart by a GUID in <c>ExtraParams["value"]</c>, the same
/// multi-instance convention <see cref="DiscoverMoviesWidget"/> uses.
/// </para>
/// </summary>
public sealed class SeasonalWidget : IWidget
{
    /// <summary>The <c>ExtraParams</c> key of the instance id of the season.</summary>
    public const string ValueParam = WidgetConfig.ValueParam;

    /// <summary>The <c>ExtraParams</c> key of a preset's translated name.</summary>
    public const string NameKeyParam = WidgetConfig.NameKeyParam;

    /// <summary>The <c>ExtraParams</c> key of the visual theme of the section.</summary>
    public const string ThemeParam = "theme";

    /// <summary>The <c>ExtraParams</c> key of the genres the section shows, separated by "|".</summary>
    public const string GenreParam = "genre";

    /// <summary>The <c>ExtraParams</c> key of the tags the section shows, separated by "|".</summary>
    public const string TagParam = "tag";

    private readonly IUserManager _userManager;
    private readonly TimeProvider _timeProvider;
    private readonly WidgetItemFetcher _itemFetcher;

    /// <summary>
    /// Initializes a new instance of the <see cref="SeasonalWidget"/> class.
    /// </summary>
    /// <param name="userManager">Jellyfin user manager.</param>
    /// <param name="libraryManager">Jellyfin library manager.</param>
    /// <param name="dtoService">Jellyfin DTO projection service.</param>
    /// <param name="timeProvider">Time source of the daily random draw. Defaults to <see cref="TimeProvider.System"/>.</param>
    /// <param name="itemFetcher">Runs the section query in its configured order; a private one when null (tests).</param>
    public SeasonalWidget(
        IUserManager userManager,
        ILibraryManager libraryManager,
        IDtoService dtoService,
        TimeProvider? timeProvider = null,
        WidgetItemFetcher? itemFetcher = null)
    {
        _userManager = userManager;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _itemFetcher = itemFetcher ?? new WidgetItemFetcher(libraryManager, dtoService, _timeProvider);
    }

    /// <inheritdoc/>
    public string WidgetType => "jux.connected.seasonal";

    /// <inheritdoc/>
    public string DefaultDisplayName => WidgetNames.English(WidgetType);

    /// <inheritdoc/>
    public WidgetCategory Category => WidgetCategory.Admin;

    /// <inheritdoc/>
    public int DefaultMinItems => 4;

    /// <inheritdoc/>
    public IReadOnlyList<WidgetExtraParam> DefaultExtraParams => [new WidgetExtraParam { Key = ValueParam, Value = string.Empty }];

    /// <inheritdoc/>
    public FreshnessLevel Freshness => FreshnessLevel.Deferred;

    /// <inheritdoc/>
    public bool RequiresDates => true;

    /// <inheritdoc/>
    public IReadOnlyList<string> Sources => SectionSources.MoviesAndSeries;

    /// <inheritdoc/>
    public IWidget? Resolve(Guid userId, WidgetInstanceConfig config, int rank) => this;

    /// <inheritdoc/>
    public Task<WidgetResult> GetItemsAsync(WidgetPayload payload, CancellationToken cancellationToken)
    {
        var extra = payload.ExtraParams;
        if (extra is null)
        {
            return Task.FromResult(WidgetResult.Empty);
        }

        var user = _userManager.GetUserById(payload.UserId);
        if (user is null)
        {
            return Task.FromResult(WidgetResult.Empty);
        }

        var dtoOptions = FeaturedItems.DtoOptionsFor(payload);
        var query = LibrarySectionQuery.Create(user, dtoOptions, [BaseItemKind.Movie, BaseItemKind.Series]);

        var genres = ParseValues(extra, GenreParam);
        var tags = ParseValues(extra, TagParam);
        if (genres.Length == 0 && tags.Length == 0)
        {
            // A season without any filter would show the whole library: hidden instead, like an Admin
            // section whose value does not resolve (TODO_V4.md 9.2, F-60).
            return Task.FromResult(WidgetResult.Empty);
        }

        if (genres.Length > 0)
        {
            query.Genres = genres;
        }

        if (tags.Length > 0)
        {
            query.Tags = tags;
        }

        return Task.FromResult(_itemFetcher.Fetch(WidgetType, user, query, payload));
    }

    /// <inheritdoc/>
    public WidgetDescriptor GetDescriptor() => new()
    {
        WidgetType = WidgetType,
        DisplayName = DefaultDisplayName,
        Category = Category,
        ViewMode = WidgetViewMode.Portrait,
        MinItems = DefaultMinItems
    };

    /// <summary>
    /// Reads the values of a filter parameter, separated by <c>|</c> as in Jellyfin's own item filters.
    /// An item matches when it has any of them; a genre and a tag must both match.
    /// </summary>
    /// <param name="extra">The section's extra parameters.</param>
    /// <param name="key">The parameter, <c>genre</c> or <c>tag</c>.</param>
    /// <returns>The trimmed, non-empty values, none when the parameter is absent.</returns>
    internal static string[] ParseValues(IReadOnlyDictionary<string, string> extra, string key) =>
        extra.TryGetValue(key, out var raw) && raw is not null
            ? raw.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            : [];
}
