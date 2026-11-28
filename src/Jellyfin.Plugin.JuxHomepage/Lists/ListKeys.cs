using System.Globalization;
using System.Text;
using Jellyfin.Plugin.JuxHomepage.Watchlist;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>The keys a list entry is compared and remembered by.</summary>
internal static class ListKeys
{
    /// <summary>
    /// Folds a title for comparison: case ignored, the accents of Latin, Greek and Cyrillic letters dropped,
    /// ligatures spelled out, <c>&amp;</c> read "and", and every punctuation mark, apostrophe or dash read
    /// as one space, so "WALL·E" equals "Wall-E" and a typographic apostrophe equals a straight one. The
    /// combining marks of the other scripts stay: there they tell two titles apart (a Japanese voiced
    /// mark, a Thai vowel).
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The folded title; empty when the title holds no letter or digit.</returns>
    public static string FoldTitle(string title)
    {
        var folded = FoldLetters(title);
        var builder = new StringBuilder(folded.Length);
        foreach (var c in folded)
        {
            switch (c)
            {
                case 'œ':
                    builder.Append("oe");
                    break;
                case 'æ':
                    builder.Append("ae");
                    break;
                case 'ß':
                    builder.Append("ss");
                    break;
                case 'ø':
                    builder.Append('o');
                    break;
                case '&':
                    AppendSpace(builder).Append("and ");
                    break;
                default:
                    if (char.IsLetterOrDigit(c) || IsMark(c))
                    {
                        builder.Append(c);
                    }
                    else
                    {
                        AppendSpace(builder);
                    }

                    break;
            }
        }

        return builder.ToString().Trim().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The key of a title in a year.</summary>
    /// <param name="foldedTitle">A title from <see cref="FoldTitle"/>.</param>
    /// <param name="year">The year.</param>
    /// <returns>The key.</returns>
    public static string TitleYear(string foldedTitle, int year) =>
        foldedTitle + "|" + year.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The key a correction is attached to: the Letterboxd address of the entry when it has one, else its
    /// folded title and year, else its id, else its title as written. The position is left out, so a list sent again in another order
    /// or with entries added keeps its corrections; two identical entries share theirs.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The key.</returns>
    public static string OfEntry(ImportedListEntry entry)
    {
        // Scheme and host ignore case; the path does not (a short Letterboxd address is case-sensitive).
        if (entry.Url is not null && Uri.TryCreate(entry.Url, UriKind.Absolute, out var uri))
        {
            return "u:" + uri.Scheme + "://" + uri.Host + uri.PathAndQuery.TrimEnd('/');
        }

        var year = entry.Year?.ToString(CultureInfo.InvariantCulture);
        var title = FoldTitle(entry.Title);
        if (title.Length > 0)
        {
            return "t:" + title + "|" + year;
        }

        if (entry.TmdbId is not null || entry.ImdbId is not null)
        {
            return entry.TmdbId is not null ? "i:tmdb:" + entry.TmdbId : "i:imdb:" + entry.ImdbId;
        }

        // A title without a letter or a digit ("$", "?") folds to nothing: it is kept as written.
        return "r:" + entry.Title + "|" + year;
    }

    // Lower case, and without the marks that follow a Latin, Greek or Cyrillic letter.
    private static string FoldLetters(string title)
    {
        var decomposed = title.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        var afterAccentedScript = false;
        foreach (var c in decomposed)
        {
            if (IsMark(c))
            {
                if (!afterAccentedScript)
                {
                    builder.Append(c);
                }

                continue;
            }

            afterAccentedScript = c is (>= 'A' and <= '\u024F') or (>= '\u0370' and <= '\u052F') or (>= '\u1E00' and <= '\u1FFF');
            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    private static bool IsMark(char c) =>
        CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static StringBuilder AppendSpace(StringBuilder builder) =>
        builder.Length > 0 && builder[^1] != ' ' ? builder.Append(' ') : builder;
}
