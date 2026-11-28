using System.Text.Json.Serialization;

namespace Jellyfin.Plugin.JuxHomepage.TMDb.Models;

/// <summary>
/// The answer of <c>movie/{id}/alternative_titles</c> (under <c>titles</c>) and of
/// <c>tv/{id}/alternative_titles</c> (under <c>results</c>).
/// </summary>
public sealed class TMDbAlternativeTitles
{
    /// <summary>Gets or sets the alternative titles of a movie.</summary>
    [JsonPropertyName("titles")]
    public IReadOnlyList<TMDbAlternativeTitle>? MovieTitles { get; set; }

    /// <summary>Gets or sets the alternative titles of a show.</summary>
    [JsonPropertyName("results")]
    public IReadOnlyList<TMDbAlternativeTitle>? ShowTitles { get; set; }
}

/// <summary>One alternative title.</summary>
public sealed class TMDbAlternativeTitle
{
    /// <summary>Gets or sets the title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; set; }
}
