using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Jellyfin.Plugin.JuxHomepage.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Lists;

/// <summary>How the read of a stored file ended.</summary>
public enum StoredReadStatus
{
    /// <summary>The file, or its backup copy, was read.</summary>
    Ok,

    /// <summary>There is no such file.</summary>
    Missing,

    /// <summary>The file exists and cannot be read, and no backup copy can stand in for it.</summary>
    Damaged
}

/// <summary>How a write to the store ended.</summary>
public enum ListWriteOutcome
{
    /// <summary>The file was written.</summary>
    Written,

    /// <summary>There is no such list.</summary>
    Missing,

    /// <summary>The current file and its backup copy are both damaged: nothing was written over them.</summary>
    Damaged,

    /// <summary>The disk refused the write.</summary>
    Failed
}

/// <summary>The outcome of reading a stored file.</summary>
/// <typeparam name="T">The stored type.</typeparam>
/// <param name="Status">How the read ended.</param>
/// <param name="Value">The value, when <see cref="StoredReadStatus.Ok"/>.</param>
/// <param name="PrimaryDamaged">Whether the current file is damaged (the value then comes from the backup copy).</param>
public readonly record struct StoredRead<T>(StoredReadStatus Status, T? Value, bool PrimaryDamaged)
    where T : class;

/// <summary>What the plugin keeps about an imported list, beside its source file.</summary>
public sealed class StoredList
{
    /// <summary>Gets or sets the format of the file.</summary>
    public int Format { get; set; }

    /// <summary>Gets or sets the id of the list, drawn by the server.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the name of the list; may be empty.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the format the source file was read as.</summary>
    public ImportedListFormat SourceFormat { get; set; }

    /// <summary>Gets or sets when the list was first imported.</summary>
    public DateTime ImportedAtUtc { get; set; }

    /// <summary>Gets or sets when the source file was last sent.</summary>
    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Gets or sets the number of entries read from the source file.</summary>
    public int EntryCount { get; set; }

    /// <summary>Gets or sets the number of lines of the source file left out.</summary>
    public int SkippedRows { get; set; }

    /// <summary>Gets or sets the SHA-256 of the source file, in lower-case hexadecimal.</summary>
    public string SourceSha256 { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Jellyfin collection the plugin made for the list, or null: none yet, or the
    /// administrator chose to keep it when the list was deleted.
    /// </summary>
    public Guid? CollectionId { get; set; }
}

/// <summary>A match an administrator fixed for one entry of a list.</summary>
public sealed class ListCorrection
{
    /// <summary>Gets or sets the library item the entry is pinned to, or null.</summary>
    public Guid? ItemId { get; set; }

    /// <summary>Gets or sets a value indicating whether the entry must stay without a match.</summary>
    public bool NoMatch { get; set; }
}

/// <summary>
/// The imported lists, one folder each under <c>DataPath/Jellyfin.Plugin.JuxHomepage/lists/{id}/</c>, outside
/// the plugins tree Jellyfin scans: <c>source.csv</c> is the file as it was sent, byte for byte;
/// <c>list.json</c> and <c>corrections.json</c> cannot be computed again, so each keeps a <c>.bak</c> copy of
/// its last healthy state and a read tells a missing file from a damaged one, instead of answering an empty
/// list the way the caches do. A read never touches a damaged file; only a later write of the same file
/// replaces it, and a healthy backup copy is never replaced by a damaged file.
/// </summary>
public sealed class ImportedListStore
{
    /// <summary>The format written to <c>list.json</c> and <c>corrections.json</c>.</summary>
    internal const int FormatVersion = 1;

    /// <summary>The largest number of lists kept, lists waiting to be purged left out.</summary>
    internal const int MaxLists = 200;

    /// <summary>The source file of a list.</summary>
    internal const string SourceFileName = "source.csv";

    /// <summary>The source file a replacement took the place of.</summary>
    internal const string PreviousSourceFileName = "source.prev.csv";

    /// <summary>The description of a list.</summary>
    internal const string ListFileName = "list.json";

    /// <summary>The corrections of a list.</summary>
    internal const string CorrectionsFileName = "corrections.json";

    /// <summary>How long <see cref="HasDamagedFile"/> answers without reading the lists again.</summary>
    internal static readonly TimeSpan DamageCheckLifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The file that marks a list as deleted by the administrator; it holds the date. The other files of
    /// the list stay until they are purged, so the list can still be brought back.
    /// </summary>
    internal const string DeletedFileName = "deleted";

    /// <summary>The suffix of a backup copy.</summary>
    internal const string BackupSuffix = ".bak";

    private static readonly JsonSerializerOptions _jsonOptions = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly string _root;
    private readonly IFileSystem _fileSystem;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ImportedListStore> _logger;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _reportedDamage = new(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset? _damageCheckedAt;
    private bool _damageFound;

    /// <summary>Initializes a new instance of the <see cref="ImportedListStore"/> class.</summary>
    /// <param name="dataFolder">The plugin's folder under <c>DataPath</c>.</param>
    /// <param name="fileSystem">File system abstraction.</param>
    /// <param name="timeProvider">Clock of the import dates.</param>
    /// <param name="logger">Logger.</param>
    public ImportedListStore(string dataFolder, IFileSystem fileSystem, TimeProvider timeProvider, ILogger<ImportedListStore> logger)
    {
        _root = Path.Combine(dataFolder, "lists");
        _fileSystem = fileSystem;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Stores a new list under an id drawn here.</summary>
    /// <param name="name">The name of the list; may be empty.</param>
    /// <param name="source">The file, as sent.</param>
    /// <param name="document">The list read from <paramref name="source"/>.</param>
    /// <returns>The stored list, or null when the disk refused the write.</returns>
    public StoredList? Create(string name, byte[] source, ImportedListDocument document)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        var list = Describe(Guid.NewGuid(), name, source, document, importedAtUtc: now, updatedAtUtc: now);
        lock (_gate)
        {
            if (WriteBytes(PathOf(list.Id, SourceFileName), source) && WriteGuarded(PathOf(list.Id, ListFileName), list, l => IsWhole(l) && l.Id == list.Id))
            {
                return list;
            }

            TryDelete(PathOf(list.Id, SourceFileName));
            return null;
        }
    }

    /// <summary>
    /// Replaces the source file of a list; its id, name, import date and corrections stay. The former source
    /// file is kept beside the new one.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="source">The new file, as sent.</param>
    /// <param name="document">The list read from <paramref name="source"/>.</param>
    /// <returns>How the write ended, and the stored list when it was written.</returns>
    public (ListWriteOutcome Outcome, StoredList? List) ReplaceSource(Guid id, byte[] source, ImportedListDocument document)
    {
        lock (_gate)
        {
            var current = ReadGuarded<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id);
            if (current.Status == StoredReadStatus.Missing)
            {
                return (ListWriteOutcome.Missing, null);
            }

            // A list whose description is lost keeps its id and its corrections; its name comes from the new file.
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var list = Describe(id, current.Value?.Name ?? document.Name ?? string.Empty, source, document, current.Value?.ImportedAtUtc ?? now, now);
            list.CollectionId = current.Value?.CollectionId;
            return SwapSource(id, source) && WriteGuarded(PathOf(id, ListFileName), list, l => IsWhole(l) && l.Id == id)
                ? (ListWriteOutcome.Written, list)
                : (ListWriteOutcome.Failed, null);
        }
    }

    /// <summary>
    /// Changes the description of a list: it is read, changed and written under one lock. The file that
    /// was sent, its hash and its dates are not for this method to change.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="change">The change to apply.</param>
    /// <returns>How the write ended.</returns>
    public ListWriteOutcome Update(Guid id, Action<StoredList> change)
    {
        lock (_gate)
        {
            var path = PathOf(id, ListFileName);
            var current = ReadGuarded<StoredList>(path, l => IsWhole(l) && l.Id == id);
            if (current.Value is not { } list)
            {
                return current.Status == StoredReadStatus.Missing ? ListWriteOutcome.Missing : ListWriteOutcome.Damaged;
            }

            change(list);
            return WriteGuarded(path, list, l => IsWhole(l) && l.Id == id) ? ListWriteOutcome.Written : ListWriteOutcome.Failed;
        }
    }

    /// <summary>Reads the description of a list.</summary>
    /// <param name="id">The list.</param>
    /// <returns>The description, or why there is none.</returns>
    public StoredRead<StoredList> Read(Guid id)
    {
        lock (_gate)
        {
            return ReadGuarded<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id);
        }
    }

    /// <summary>
    /// Marks a list as deleted: it leaves <see cref="ReadAll"/> at once, and its files stay on the disk
    /// until they are purged. A damaged list can be deleted too.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <returns>False when there is no such list or the disk refused the write.</returns>
    public bool MarkDeleted(Guid id)
    {
        lock (_gate)
        {
            _damageCheckedAt = null;
            return ListIds(includeDeleted: true).Contains(id)
                && WriteText(PathOf(id, DeletedFileName), _timeProvider.GetUtcNow().UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>Tells whether a list is marked as deleted.</summary>
    /// <param name="id">The list.</param>
    /// <returns>True for a list deleted and not yet purged.</returns>
    public bool IsDeleted(Guid id)
    {
        lock (_gate)
        {
            return _fileSystem.FileExists(PathOf(id, DeletedFileName));
        }
    }

    /// <summary>Brings a deleted list back, while its files are still on the disk.</summary>
    /// <param name="id">The list.</param>
    public void Undelete(Guid id)
    {
        lock (_gate)
        {
            _damageCheckedAt = null;
            TryDelete(PathOf(id, DeletedFileName));
        }
    }

    /// <summary>Reads the description of every list, damaged ones included, deleted ones left out.</summary>
    /// <returns>Each list id with the read of its description, in id order.</returns>
    public IReadOnlyList<(Guid Id, StoredRead<StoredList> Read)> ReadAll()
    {
        lock (_gate)
        {
            return ListIds()
                .Select(id => (id, ReadGuarded<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id)))
                .Where(entry => entry.Item2.Status != StoredReadStatus.Missing)
                .ToList();
        }
    }

    /// <summary>Reads the source file of a list, as it was sent.</summary>
    /// <param name="id">The list.</param>
    /// <returns>The bytes, or null when the file is missing or cannot be read.</returns>
    public byte[]? ReadSource(Guid id)
    {
        lock (_gate)
        {
            var path = PathOf(id, SourceFileName);
            try
            {
                return _fileSystem.FileExists(path) ? _fileSystem.ReadAllBytes(path) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogError(ex, "Could not read the source file of list {ListId}.", id);
                return null;
            }
        }
    }

    /// <summary>Reads the corrections of a list; a list without a corrections file has none.</summary>
    /// <param name="id">The list.</param>
    /// <returns>The corrections by entry key, or <see cref="StoredReadStatus.Damaged"/>.</returns>
    public StoredRead<IReadOnlyDictionary<string, ListCorrection>> ReadCorrections(Guid id)
    {
        lock (_gate)
        {
            var read = ReadGuarded<CorrectionsFile>(PathOf(id, CorrectionsFileName), IsWhole);
            return read.Status == StoredReadStatus.Damaged
                ? new(StoredReadStatus.Damaged, null, true)
                : new(StoredReadStatus.Ok, read.Value?.Corrections ?? [], read.PrimaryDamaged);
        }
    }

    /// <summary>
    /// Removes the corrections of a list and their backup copy, damaged or not: the way out for a list
    /// whose corrections can no longer be read.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <returns>False when there is no such list.</returns>
    public bool ResetCorrections(Guid id)
    {
        lock (_gate)
        {
            if (ReadGuarded<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id).Status == StoredReadStatus.Missing)
            {
                return false;
            }

            TryDelete(PathOf(id, CorrectionsFileName));
            TryDelete(PathOf(id, CorrectionsFileName) + BackupSuffix);
            _reportedDamage.Remove(PathOf(id, CorrectionsFileName));
            _damageCheckedAt = null;
            return true;
        }
    }

    /// <summary>
    /// Changes the corrections of a list: they are read, changed and written under one lock, so two requests
    /// at the same time never lose one another's change.
    /// </summary>
    /// <param name="id">The list.</param>
    /// <param name="change">The change to apply to the corrections, by entry key.</param>
    /// <returns>How the write ended.</returns>
    public ListWriteOutcome UpdateCorrections(Guid id, Action<Dictionary<string, ListCorrection>> change)
    {
        lock (_gate)
        {
            if (ReadGuarded<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id).Status == StoredReadStatus.Missing)
            {
                return ListWriteOutcome.Missing;
            }

            var path = PathOf(id, CorrectionsFileName);
            var current = ReadGuarded<CorrectionsFile>(path, IsWhole);
            if (current.Status == StoredReadStatus.Damaged)
            {
                return ListWriteOutcome.Damaged;
            }

            var corrections = new Dictionary<string, ListCorrection>(current.Value?.Corrections ?? [], StringComparer.Ordinal);
            change(corrections);
            var file = new CorrectionsFile { Format = FormatVersion, Corrections = corrections };
            return WriteGuarded(path, file, IsWhole) ? ListWriteOutcome.Written : ListWriteOutcome.Failed;
        }
    }

    /// <summary>
    /// Tells whether a file that cannot be computed again is damaged, in any list. The admin page asks on
    /// each visit: the lists are read from the disk at most once per <see cref="DamageCheckLifetime"/>,
    /// and again as soon as the store writes such a file or finds one damaged.
    /// </summary>
    /// <returns>True when a description or a corrections file is damaged, even if its backup copy is read instead.</returns>
    public bool HasDamagedFile()
    {
        lock (_gate)
        {
            var now = _timeProvider.GetUtcNow();
            if (_damageCheckedAt is { } checkedAt && now - checkedAt < DamageCheckLifetime)
            {
                return _damageFound;
            }

            var found = ListIds().Any(id =>
                Load<StoredList>(PathOf(id, ListFileName), l => IsWhole(l) && l.Id == id).Status == StoredReadStatus.Damaged
                || Load<CorrectionsFile>(PathOf(id, CorrectionsFileName), IsWhole).Status == StoredReadStatus.Damaged);
            _damageFound = found;
            _damageCheckedAt = now;
            return found;
        }
    }

    /// <summary>Reads a file the plugin can compute again; a missing or damaged one reads as null.</summary>
    /// <typeparam name="T">The stored type.</typeparam>
    /// <param name="id">The list, or null for a file shared by the lists.</param>
    /// <param name="fileName">The file name.</param>
    /// <returns>The value, or null.</returns>
    internal T? ReadDerived<T>(Guid? id, string fileName)
        where T : class
    {
        lock (_gate)
        {
            return Load<T>(id is { } listId ? PathOf(listId, fileName) : Path.Combine(_root, fileName), _ => true, derived: true).Value;
        }
    }

    /// <summary>Writes a file the plugin can compute again.</summary>
    /// <typeparam name="T">The stored type.</typeparam>
    /// <param name="id">The list, or null for a file shared by the lists.</param>
    /// <param name="fileName">The file name.</param>
    /// <param name="value">The value.</param>
    /// <returns>False when the disk refused the write.</returns>
    internal bool WriteDerived<T>(Guid? id, string fileName, T value)
        where T : class
    {
        lock (_gate)
        {
            var path = id is { } listId ? PathOf(listId, fileName) : Path.Combine(_root, fileName);
            return WriteText(path, JsonSerializer.Serialize(value, _jsonOptions));
        }
    }

    private static StoredList Describe(Guid id, string name, byte[] source, ImportedListDocument document, DateTime importedAtUtc, DateTime updatedAtUtc) =>
        new()
        {
            Format = FormatVersion,
            Id = id,
            Name = name,
            SourceFormat = document.Format,
            ImportedAtUtc = importedAtUtc,
            UpdatedAtUtc = updatedAtUtc,
            EntryCount = document.Entries.Count,
            SkippedRows = document.SkippedRows,
            SourceSha256 = Convert.ToHexStringLower(SHA256.HashData(source))
        };

    private static bool IsWhole(StoredList list) => list is { Format: FormatVersion, Name: not null, SourceSha256: not null };

    private static bool IsWhole(CorrectionsFile file) =>
        file is { Format: FormatVersion, Corrections: not null } && file.Corrections.Values.All(c => c is not null);

    private string PathOf(Guid id, string fileName) => Path.Combine(_root, id.ToString("N"), fileName);

    private List<Guid> ListIds(bool includeDeleted = false)
    {
        try
        {
            if (!_fileSystem.DirectoryExists(_root))
            {
                return [];
            }

            return _fileSystem.GetFiles(_root, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetFileName(Path.GetDirectoryName(path)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => Guid.TryParseExact(name, "N", out var id) ? id : (Guid?)null)
                .OfType<Guid>()
                .Where(id => includeDeleted || !_fileSystem.FileExists(PathOf(id, DeletedFileName)))
                .Order()
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not list the imported lists under {Path}.", _root);
            return [];
        }
    }

    // The current file when it is healthy, else its backup copy; damaged only when neither can be read.
    private StoredRead<T> ReadGuarded<T>(string path, Func<T, bool> isWhole)
        where T : class
    {
        var primary = Load(path, isWhole);
        if (primary.Status == StoredReadStatus.Ok)
        {
            return primary;
        }

        var backup = Load(path + BackupSuffix, isWhole);
        if (backup.Status == StoredReadStatus.Ok)
        {
            return new(StoredReadStatus.Ok, backup.Value, primary.Status == StoredReadStatus.Damaged);
        }

        return primary.Status == StoredReadStatus.Missing && backup.Status == StoredReadStatus.Missing
            ? new(StoredReadStatus.Missing, null, false)
            : new(StoredReadStatus.Damaged, null, true);
    }

    private StoredRead<T> Load<T>(string path, Func<T, bool> isWhole, bool derived = false)
        where T : class
    {
        try
        {
            if (!_fileSystem.FileExists(path))
            {
                return new(StoredReadStatus.Missing, null, false);
            }

            var value = JsonSerializer.Deserialize<T>(_fileSystem.ReadAllText(path), _jsonOptions);
            if (value is not null && isWhole(value))
            {
                return new(StoredReadStatus.Ok, value, false);
            }

            ReportDamage(path, null, derived);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            ReportDamage(path, ex, derived);
        }

        return new(StoredReadStatus.Damaged, null, true);
    }

    private void ReportDamage(string path, Exception? exception, bool derived)
    {
        if (derived)
        {
            _logger.LogWarning(exception, "The imported list file {Path} cannot be read; it will be computed again.", path);
            return;
        }

        if (!_damageFound)
        {
            _damageCheckedAt = null;
        }

        if (_reportedDamage.Add(path))
        {
            _logger.LogError(exception, "The imported list file {Path} cannot be read; it is left in place.", path);
        }
    }

    // The new bytes are written beside the current file first; the current file then becomes the former one.
    // When the last step fails, the former file is put back, so a list never stays without its source.
    private bool SwapSource(Guid id, byte[] source)
    {
        var current = PathOf(id, SourceFileName);
        var previous = PathOf(id, PreviousSourceFileName);
        var incoming = current + ".new";
        try
        {
            _fileSystem.CreateDirectory(Path.GetDirectoryName(current)!);
            _fileSystem.WriteAllBytes(incoming, source);
            var hadSource = _fileSystem.FileExists(current);
            if (hadSource)
            {
                _fileSystem.Move(current, previous, overwrite: true);
            }

            try
            {
                _fileSystem.Move(incoming, current, overwrite: true);
            }
            catch (Exception) when (hadSource)
            {
                _fileSystem.Move(previous, current, overwrite: true);
                throw;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogError(ex, "Could not replace the source file of list {ListId}.", id);
            TryDelete(incoming);
            return false;
        }
    }

    // The healthy current file becomes the backup copy; a damaged one never replaces a healthy backup.
    private bool WriteGuarded<T>(string path, T value, Func<T, bool> isWhole)
        where T : class
    {
        var temp = path + ".tmp";
        try
        {
            _fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
            _fileSystem.WriteAllText(temp, JsonSerializer.Serialize(value, _jsonOptions));
            if (Load(path, isWhole).Status == StoredReadStatus.Ok)
            {
                _fileSystem.Move(path, path + BackupSuffix, overwrite: true);
            }

            _fileSystem.Move(temp, path, overwrite: true);
            _reportedDamage.Remove(path);
            _damageCheckedAt = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogError(ex, "Could not write the imported list file {Path}.", path);
            TryDelete(temp);
            return false;
        }
    }

    private bool WriteText(string path, string contents)
    {
        var temp = path + ".tmp";
        try
        {
            _fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
            _fileSystem.WriteAllText(temp, contents);
            _fileSystem.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Could not write the imported list file {Path}; it will be computed again.", path);
            TryDelete(temp);
            return false;
        }
    }

    private bool WriteBytes(string path, byte[] bytes)
    {
        var temp = path + ".tmp";
        try
        {
            _fileSystem.CreateDirectory(Path.GetDirectoryName(path)!);
            _fileSystem.WriteAllBytes(temp, bytes);
            _fileSystem.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _logger.LogError(ex, "Could not write the imported list file {Path}.", path);
            TryDelete(temp);
            return false;
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            if (_fileSystem.FileExists(path))
            {
                _fileSystem.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "Could not delete {Path}.", path);
        }
    }

    private sealed class CorrectionsFile
    {
        public int Format { get; set; }

        public Dictionary<string, ListCorrection> Corrections { get; set; } = [];
    }
}
