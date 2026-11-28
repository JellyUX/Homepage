using System.Globalization;
using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.JuxHomepage.TMDb.Models;

/// <summary>
/// A single result from TMDb's <c>/search/movie</c> or <c>/search/tv</c> endpoints, reduced to what
/// matching a title to the library needs: the id and the year.
/// </summary>
public sealed class TMDbTitleSearchResult
{
    /// <summary>Gets or sets the TMDb identifier.</summary>
    [JsonPropertyName("id")]
    public int Id { get; set; }

    /// <summary>Gets or sets the title of a movie, in the language of the request.</summary>
    [JsonPropertyName("title")]
    public string? MovieTitle { get; set; }

    /// <summary>Gets or sets the original title of a movie.</summary>
    [JsonPropertyName("original_title")]
    public string? OriginalMovieTitle { get; set; }

    /// <summary>Gets or sets the name of a show, in the language of the request.</summary>
    [JsonPropertyName("name")]
    public string? ShowName { get; set; }

    /// <summary>Gets or sets the original name of a show.</summary>
    [JsonPropertyName("original_name")]
    public string? OriginalShowName { get; set; }

    /// <summary>Gets the titles the result is known by in the search answer itself.</summary>
    [JsonIgnore]
    public IEnumerable<string> Titles =>
        new[] { MovieTitle, OriginalMovieTitle, ShowName, OriginalShowName }.Where(title => !string.IsNullOrEmpty(title)).Select(title => title!);

    /// <summary>Gets or sets the release date of a movie (<c>yyyy-MM-dd</c>, may be empty).</summary>
    [JsonPropertyName("release_date")]
    public string? ReleaseDate { get; set; }

    /// <summary>Gets or sets the first air date of a show (<c>yyyy-MM-dd</c>, may be empty).</summary>
    [JsonPropertyName("first_air_date")]
    public string? FirstAired { get; set; }

    /// <summary>Gets the year of the release or first air date, or null when TMDb has none.</summary>
    [JsonIgnore]
    public int? Year
    {
        get
        {
            var date = string.IsNullOrEmpty(ReleaseDate) ? FirstAired : ReleaseDate;
            return date is { Length: >= 4 } && int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
                ? year
                : null;
        }
    }
}
