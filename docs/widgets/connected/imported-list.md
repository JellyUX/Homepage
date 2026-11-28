# Imported List

**Category:** Connected (file)

Displays the titles of your library that appear in a list file you send: a Letterboxd list export, or
a CSV file in the [Letterboxd import format](https://letterboxd.com/about/importing-data/) (columns
such as `Title`, `Year`, `tmdbID`, `imdbID`). The section follows the order of the list, which suits a
ranking or a festival selection, and a new section is a banner by default.

No request is ever sent to Letterboxd: the file is read on your server, and the links it contains are
never followed.

A new section takes the name of its list (the name of a Letterboxd list, read from the file); type another
display name to change it.

## How a list is matched to your library

Each entry is looked for in this order:

1. a correction you made for this entry;
2. the TMDb or IMDb identifier of the file, when it has one;
3. the title and the year, against the name and the original title of your movies, then your series;
   a year one off is accepted only when a single title answers;
4. a TMDb search by title and year, when a [TMDb API key](../../configuration.md#api-keys) is set. A
   Letterboxd export gives English titles: this step finds the titles your library names in another
   language. The answer of TMDb is kept only when TMDb knows it by the title of the entry (its title, its
   original title or one of its alternative titles): a title that merely holds the same words is refused.

A title is never matched on its name alone. An entry that several titles of your library could be is
reported as ambiguous and left for you to correct.

## The collection

For each list a section shows, the plugin keeps a Jellyfin collection holding the matched titles in
list order. Every user who can see collections sees it. The list decides its content:

- a title added to the collection by hand is removed at the next matching;
- a collection deleted in Jellyfin is made again;
- its display order is set back to the one that keeps the order of the list.

The collection keeps the name the list had when it was made.

When you delete the section of a list, the admin page asks whether the collection goes too. Deleting it
removes the collection only: the movies and series it holds stay in your library.

## When the lists are matched again

- after each library scan, and a few seconds after a movie or a series is added, removed or edited
  outside a scan (giving a title its TMDb identifier lets an entry find it);
- when you replace the file of a list or correct an entry;
- at server start, for a list whose matching did not finish.

## Deleting a list

Removing the section of a list and saving deletes the list. Its files stay on the server for 24 hours, so a
configuration restored in the meantime finds its list again, then they are erased. A file sent for a section
that was never saved is erased the same way, a day after it was marked as unused. The collection is never
erased by this cleanup: it goes only when you choose to delete it with the list.

The lists are part of the [export](../../configuration.md#backup) of the plugin, not of Jellyfin's own backup.

## Limits

A list file holds at most 5 000 entries and 1 MiB. A server keeps at most 200 lists.
