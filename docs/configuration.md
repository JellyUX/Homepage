# Configuration

All settings below are found in **Administration > Plugins > JellyUX Homepage**, in three tabs:
**Settings**, **Sections** and **External sources**. The page opens on the tab last used in the
browser session, or on **External sources** when a TMDb list failed to refresh. **Save** writes every
tab at once; a dot marks each tab with unsaved changes, and the Save bar says so.

Closing or reloading the browser tab with unsaved changes asks first. Going to another Jellyfin page
cannot be stopped: the changes are kept for the browser session and shown again, with a **Discard**
button, when you come back to the page, unless the saved configuration changed in the meantime.

## Settings

### Modules

Each switch below turns one client module on or off. All are on by default. A disabled module is not
loaded at all: its script is left out of the web client, so it costs nothing on any page. Changes
apply at the next page reload. Unchecking **Enable JellyUX Homepage** leaves out every JellyUX script.

| Switch | What it adds |
|---|---|
| Home tabs | Watchlist, History (Movies and Series sub-tabs) and Statistics tabs on the home screen. |
| Card watchlist button and infinite scroll | Watchlist button on movie and series cards, and infinite scrolling on library pages. |
| Single-season series | The episodes of a single-season series shown directly on its page. |
| Collections | "Included In" section on detail pages, and sort controls on collection pages. |
| Breadcrumb | Library breadcrumb in the header of detail pages. |

### Watchlist

**Remove watched titles from the watchlist** (on by default): a movie leaves the watchlist when its
playback finishes, a series when its last unwatched episode does. Marking a title as watched by hand
never removes it. The watchlist is Jellyfin's "liked" list, which other plugins read too: Jellyfin
Enhanced, for one, syncs it to Seerr, so a removed title also leaves the Seerr watchlist. Untick the
setting to never change the list automatically.

### Cache

| Field | Default | Description |
|---|---|---|
| Session cache TTL (minutes) | 15 | How long a user's home screen is cached, counted from when it was built: the layout, the items of each section and the user's liked titles. The first visit after that still shows the previous layout while the new one is built in the background. Saving the configuration clears the layout and the section items at once. The sections a library scan changes are refreshed when the scan ends, and a finished title refreshes the user's sections in the background, so a lower value is not needed to see new content; increase it to lower server load. |
| Deferred sections freshness (hours) | 24 | How long the order of the deferred sections (personalized, admin, local, TMDb, award and seasonal) is kept on disk, under the plugin's data folder, and read again before it is computed again, 6 to 168. The scheduled task "JellyUX - Home sections refresh" (Dashboard, Scheduled Tasks; daily at 04:00 by default) computes it every night for the users active in the last 7 days, one user and one section at a time with a pause as long as the last user took, so no scoring runs while the server is used and the task never holds it more than half the time. Each read applies the user's live watched state and rights, so a title watched since leaves a section that hides watched titles at once. A new scoring after a finished title, a change of the user's access, a library scan or a refreshed list computes the order again sooner, in the background; saving the configuration computes it again at the next visit. Deleting the stored files loses nothing: they are computed again after the next server start. |

### Backup

Jellyfin's own backup does not hold everything this plugin keeps: the imported lists (their files, your
corrections) and the settings of each user live in the plugin's data folder, outside of it. **Export** in
the Settings tab downloads one zip file with:

- the plugin configuration, **API keys included**: keep the file as you would keep a password;
- every imported list, its original file byte for byte, and the corrections made to its matches;
- the settings of each user (hidden sections, their own layout).

**Import** replaces all three by the content of such a file. The file is checked whole before anything is
written: a file that is not an export, that comes from a newer version of the plugin, or that holds anything
an export never writes is refused and nothing changes. Before replacing, the server keeps a copy of the
current state in `data/Jellyfin.Plugin.JuxHomepage/backups/` (the last 3 are kept); importing that copy brings
the former state back. The Jellyfin collections of the lists are not part of the file: they are found again
or created when the imported lists are matched to the library, right after the import.

An export from another server works as long as the plugin there is not newer. The users are matched by their
Jellyfin identifier: the settings of a user who does not exist on the new server are kept and unused.

## Sections

The **Add a section** bar sits at the top of the tab; the new section opens unfolded and is brought into view.

### Common per-widget parameters

Every widget section shares this set of fields, no matter its category:

| Field | Description |
|---|---|
| Enabled | Toggles the section on or off without removing it. |
| Min items | Section is hidden if fewer items than this are available. |
| Max items | Maximum number of items fetched per section, at most 100. |
| View mode | Card shape: Landscape, Portrait, or Square. |
| Name | Custom display name shown instead of the widget's default title. Not available for Personalized widgets, whose section names are generated per user (e.g. "Because you watched ..."). |

Widget pages in this site only document parameters that are specific to that widget, on top of this
shared set.

### Dates

Every section has an optional **Start date** and **End date**: the section shows from the first day to
the last, both included, in the local time of the server.

- A window of one year (a festival, a release week) may have a single date: a start date alone shows
  the section from that day on, an end date alone until that day.
- With **Every year** ticked, only the month and the day count and the section comes back each year.
  Such a window needs both dates and may run across the new year (December 26 to January 6).

A section without dates always shows, except a [Seasonal](widgets/connected/seasonal.md) one, which
stays hidden until it has both. A section appears or leaves when the home screen is next computed
after midnight, a few minutes later at most for a user who keeps the home screen open.

### Sort order

Admin, Personalized (except Because You Watched) and Seasonal sections also have a **Sort order**:
name, date added, release date or rating, in either direction, or **Random**. Sections saved before
this setting existed keep their alphabetical order.

Random is drawn once a day for each user and section, from the items that user can see, and stays the
same on every visit of that day; it changes at midnight (server time). Editing the section (its value,
filters or Max items) draws again at once. Native sections (Continue Watching, Next Up, Recently Added),
TMDb sections and Because You Watched keep their own order.

### Featured

Every section except My Media and the sections read from Jellyfin itself (Continue Watching, Next Up,
Recently Added) has a **Featured** box. A featured section shows as a wide banner instead of a row of
cards: one title at a time with its backdrop, logo, year, runtime, rating and tagline, **Play** and
**More info** buttons, and the next titles beside it. It moves on every 8 seconds while it is on screen,
and stops while the pointer or the keyboard focus is on it, in a hidden tab, or when the system asks for
reduced motion. The pause button, the arrows, the left and right arrow keys and a swipe move it by hand.

![A featured Genre section, sorted by rating](screenshots/featured.png)

The banner shows the section's titles that have a backdrop, at most 8 of them; with fewer than 3, the
section shows all its cards instead (Min items counts every title, as for a row of cards). **Minimum
rating** (None, 6, 7 or 8) keeps only the titles rated at least that much; it applies to a featured
section only, a row of cards is never filtered. On a phone the image sits above the text; Android TV and
other TV layouts keep the native home screen.

A "Top Rated" banner for one genre needs no special widget: add a **Genre** section, set its **Sort
order** to rating (highest first), and check **Featured**.

## External sources

### API Keys

| Field | Description |
|---|---|
| TMDb API Key | Required for every TMDb-backed [Connected](widgets/connected/trending-movies.md) widget. Leave empty if not needed. Accepted formats: a 32-character hexadecimal key (v3), or a v4 bearer token starting with `ey`. **Not required** for the [Rewards](widgets/connected/rewards.md) widget, which uses Wikidata's free public data instead. |

### TMDb Cache

The **TMDb Cache** section shows, per TMDb list type, the last refresh time and the number of cached
items, plus a **Refresh now** button. Each page is roughly 20 items from TMDb, so setting "Pages: 3"
fetches about 60 items for that list.

**TMDb refresh interval (hours)** (default 24): how often each TMDb list is refreshed, checked every
hour. Increase to reduce external API calls; decrease for fresher content.

| Field | Applies to | Default |
|---|---|---|
| Pages | Trending Movies, Trending Shows, On TV, Top Rated Movies, Top Rated Shows, Now Playing | 1 (1-5) |
| Min votes | Top Rated Movies and Top Rated Shows (shared field) | 200 |
| Region | Now Playing | Default (all regions) |

Note: [Discover Movies](widgets/connected/discover-movies.md) has its own `Pages` field per
configured section, independent of the global TMDb Lists pages above.

**Refresh now** also refreshes every configured [Rewards](widgets/connected/rewards.md) section --
Rewards has no separate refresh button of its own, even though it is not TMDb data. It refreshes from
the saved settings, so it is turned off while the tab has unsaved changes. Once started, the page
follows the refresh and says when every list is done; if a refresh is already running, it says so.

When a list comes back empty because a TMDb request failed, its row says why (API key refused,
rate-limited by TMDb, no answer in time, TMDb unreachable) and a warning at the top of the page
says the same. The reason is cleared by the next refresh that returns items, or as soon as the API
key is changed; it is kept in memory only, so a server restart clears it until the next refresh.

TMDb and Wikidata searches in the section editors, and the TMDb country and genre lists, answer
within 8 seconds: past that, they show no result instead of waiting for the external service.

## User settings

Each user finds a **JellyUX** block in *Settings > Home*: untick **Use JellyUX** to get Jellyfin's own
home screen, tabs and pages back for that account, or untick a section to hide it from their own home
screen. A hidden section keeps every setting chosen here; only its display is removed for that user.
While JellyUX is on, the native *Home screen section* lists of that page are hidden, since the JellyUX
sections replace them. Recently Added sections also follow the user's native *Latest media* choices
(excluded libraries, hidden watched items).
