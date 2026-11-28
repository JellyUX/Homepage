using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.JuxHomepage.Widgets;

/// <summary>
/// One page of a user's home screen layout, as returned by <c>GET JuxHomepage/Sections</c>.
/// </summary>
/// <param name="Sections">The widget descriptors of this page.</param>
/// <param name="HasMore">Whether a later page holds more descriptors, so the client never requests
/// a page past the end of the layout.</param>
/// <param name="Enabled">Whether the plugin is enabled; false hands the home screen back to Jellyfin,
/// so the client needs no separate <c>meta</c> request before its first page (TODO_V4.md 5.3).</param>
public sealed record SectionsPage(IReadOnlyList<WidgetDescriptor> Sections, bool HasMore, bool Enabled = true)
{
    /// <summary>
    /// Gets the first page of the sections the server already held when it answered <c>include=rows</c>, by
    /// <see cref="WidgetService.RowKeyOf"/>, so the client asks for none of them (DR-034). Null, and not sent,
    /// when the request did not ask for rows: the answer is then the one every earlier client script reads.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, WidgetResult>? Rows { get; init; }
}
