using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml.Serialization;
using Jellyfin.Plugin.JuxHomepage.IO;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.JuxHomepage.Configuration;

/// <summary>How importing an archive ended.</summary>
public enum ArchiveImportOutcome
{
    /// <summary>The configuration, the lists and the user settings are now those of the archive.</summary>
    Imported,

    /// <summary>The file is not a zip archive, or holds too much.</summary>
    NotAnArchive,

    /// <summary>The archive has no manifest this version can read.</summary>
    UnknownFormat,

    /// <summary>The archive comes from a newer version of the plugin.</summary>
    NewerVersion,

    /// <summary>The configuration of the archive cannot be read or saved.</summary>
    BadConfiguration,

    /// <summary>An entry of the archive is not a file an export writes, or cannot be read as one.</summary>
    BadEntry,

    /// <summary>The copy of the current state, or the new state, could not be written.</summary>
    NotStored
}

/// <summary>
/// Everything the plugin keeps that it cannot compute again, in one zip file: its configuration, the
/// imported lists and the settings of each user. Jellyfin's own backup holds none of them (LIST-01). An
/// import is read and checked whole before anything is written, keeps a copy of the current state beside
/// the plugin data, then replaces the three together.
/// </summary>
public sealed class ConfigurationArchive
{
    /// <summary>The format written to the manifest.</summary>
    internal const int FormatVersion = 1;

    /// <summary>The largest archive an import reads.</summary>
    public const int MaxBytes = 64 * 1024 * 1024;

    /// <summary>The largest file of an archive, once unpacked.</summary>
    internal const int MaxEntryBytes = 4 * 1024 * 1024;

    /// <summary>The most an archive may hold once unpacked, all files together.</summary>
    internal const long MaxUnpackedBytes = 256L * 1024 * 1024;

    /// <summary>The largest number of files of an archive.</summary>
    internal const int MaxEntries = 4000;

    /// <summary>The number of copies of a former state kept.</summary>
    internal const int KeptCopies = 3;

    /// <summary>The folder of the copies, under the plugin's data folder.</summary>
    internal const string CopiesFolderName = "backups";

    private const string ManifestName = "manifest.json";
    private const string ConfigurationName = "configuration.xml";
    private const string ListsPrefix = "lists/";
    private const string UsersPrefix = "users/";

    private static readonly XmlSerializer Serializer = new(typeof(PluginConfiguration));

    private readonly string _dataFolder;
    private readonly ImportedListStore _lists;
    private readonly IUserConfigurationStore _users;
    private readonly IFileSystem _fileSystem;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ConfigurationArchive> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConfigurationArchive"/> class.</summary>
    /// <param name="dataFolder">The plugin's folder under <c>DataPath</c>.</param>
    /// <param name="lists">The imported lists.</param>
    /// <param name="users">The settings of the users.</param>
    /// <param name="fileSystem">File system abstraction.</param>
    /// <param name="timeProvider">Clock of the export date and of the name of a copy.</param>
    /// <param name="logger">Logger.</param>
    public ConfigurationArchive(
        string dataFolder,
        ImportedListStore lists,
        IUserConfigurationStore users,
        IFileSystem fileSystem,
        TimeProvider timeProvider,
        ILogger<ConfigurationArchive> logger)
    {
        _dataFolder = dataFolder;
        _lists = lists;
        _users = users;
        _fileSystem = fileSystem;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Writes the current state as an archive.</summary>
    /// <param name="configuration">The plugin configuration.</param>
    /// <param name="pluginVersion">The version of the plugin, written to the manifest.</param>
    /// <returns>The bytes of the zip file.</returns>
    /// <exception cref="IOException">The lists or the user settings could not be read whole: no partial archive is made.</exception>
    public byte[] Export(PluginConfiguration configuration, string pluginVersion)
    {
        var lists = _lists.ReadFiles() ?? throw new IOException("The imported lists could not be read.");
        var users = _users.ReadFiles() ?? throw new IOException("The user settings could not be read.");
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var manifest = new Manifest
            {
                Format = FormatVersion,
                PluginVersion = pluginVersion,
                ConfigurationSchema = Plugin.SchemaVersionNow,
                UserSettingsSchema = Plugin.UserSchemaVersionNow,
                ExportedAtUtc = _timeProvider.GetUtcNow().UtcDateTime
            };
            Write(zip, ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest));
            using (var xml = new MemoryStream())
            {
                Serializer.Serialize(xml, configuration);
                Write(zip, ConfigurationName, xml.ToArray());
            }

            foreach (var (path, bytes) in lists)
            {
                Write(zip, ListsPrefix + path, bytes);
            }

            foreach (var (name, json) in users)
            {
                Write(zip, UsersPrefix + name, Encoding.UTF8.GetBytes(json));
            }
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Replaces the configuration, the lists and the user settings by those of an archive. Nothing is
    /// written unless the whole archive was read and checked, and a copy of the current state was kept.
    /// </summary>
    /// <param name="archive">The bytes of the zip file.</param>
    /// <param name="current">The current plugin configuration, kept in the copy.</param>
    /// <param name="pluginVersion">The version of the plugin, written to the copy.</param>
    /// <param name="save">Saves the imported configuration (the plugin's <c>UpdateConfiguration</c>); called last.</param>
    /// <returns>How it ended.</returns>
    public ArchiveImportOutcome Import(byte[] archive, PluginConfiguration current, string pluginVersion, Action<PluginConfiguration> save)
    {
        var (outcome, content) = Read(archive);
        if (content is null)
        {
            return outcome;
        }

        if (!KeepCopy(current, pluginVersion)
            || !_lists.ReplaceAll(content.Lists)
            || !_users.ReplaceAll(content.Users))
        {
            return ArchiveImportOutcome.NotStored;
        }

        save(content.Configuration);
        _logger.LogInformation(
            "Imported a JellyUX configuration archive: {Rows} sections, {ListFiles} list files, {Users} user settings files.",
            content.Configuration.Widgets.Length,
            content.Lists.Count,
            content.Users.Count);
        return ArchiveImportOutcome.Imported;
    }

    private static void Write(ZipArchive zip, string name, byte[] bytes)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        stream.Write(bytes);
    }

    // Null when the entry is larger than an export ever writes: its declared length is not trusted.
    private static byte[]? ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaxEntryBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static PluginConfiguration? ReadConfiguration(byte[] xml)
    {
        try
        {
            using var stream = new MemoryStream(xml);
            if (Serializer.Deserialize(stream) is not PluginConfiguration configuration)
            {
                return null;
            }

            Plugin.MigrateConfiguration(configuration);
            Plugin.ValidateConfiguration(configuration);
            Plugin.EnsureSavable(configuration);
            return configuration;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static bool IsUserFile(string name, byte[] bytes)
    {
        if (!name.EndsWith(".json", StringComparison.Ordinal) || !Guid.TryParseExact(name[..^5], "D", out var userId))
        {
            return false;
        }

        try
        {
            return JsonSerializer.Deserialize<UserConfiguration>(bytes) is { } settings && (settings.UserId.Equals(userId) || settings.UserId.Equals(Guid.Empty));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static (ArchiveImportOutcome Outcome, Content? Content) Read(byte[] archive)
    {
        try
        {
            using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            if (zip.Entries.Count > MaxEntries)
            {
                return (ArchiveImportOutcome.NotAnArchive, null);
            }

            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            long unpacked = 0;
            foreach (var entry in zip.Entries)
            {
                if (ReadEntry(entry) is not { } bytes || !files.TryAdd(entry.FullName, bytes))
                {
                    return (ArchiveImportOutcome.BadEntry, null);
                }

                unpacked += bytes.Length;
                if (unpacked > MaxUnpackedBytes)
                {
                    return (ArchiveImportOutcome.NotAnArchive, null);
                }
            }

            return Check(files);
        }
        catch (InvalidDataException)
        {
            return (ArchiveImportOutcome.NotAnArchive, null);
        }
    }

    private static (ArchiveImportOutcome Outcome, Content? Content) Check(Dictionary<string, byte[]> files)
    {
        Manifest? manifest = null;
        try
        {
            manifest = files.TryGetValue(ManifestName, out var json) ? JsonSerializer.Deserialize<Manifest>(json) : null;
        }
        catch (JsonException)
        {
            // Reported below as an unknown format.
        }

        if (manifest is not { Format: FormatVersion })
        {
            return (ArchiveImportOutcome.UnknownFormat, null);
        }

        if (manifest.ConfigurationSchema > Plugin.SchemaVersionNow || manifest.UserSettingsSchema > Plugin.UserSchemaVersionNow)
        {
            return (ArchiveImportOutcome.NewerVersion, null);
        }

        if (!files.TryGetValue(ConfigurationName, out var xml) || ReadConfiguration(xml) is not { } configuration)
        {
            return (ArchiveImportOutcome.BadConfiguration, null);
        }

        var lists = new List<(string Path, byte[] Bytes)>();
        var users = new List<(string Name, string Json)>();
        foreach (var (name, bytes) in files)
        {
            if (name.StartsWith(ListsPrefix, StringComparison.Ordinal))
            {
                lists.Add((name[ListsPrefix.Length..], bytes));
            }
            else if (name.StartsWith(UsersPrefix, StringComparison.Ordinal) && IsUserFile(name[UsersPrefix.Length..], bytes))
            {
                users.Add((name[UsersPrefix.Length..], Encoding.UTF8.GetString(bytes)));
            }
            else if (name is not (ManifestName or ConfigurationName))
            {
                return (ArchiveImportOutcome.BadEntry, null);
            }
        }

        return ImportedListStore.AreListFiles(lists)
            ? (ArchiveImportOutcome.Imported, new Content(configuration, lists, users))
            : (ArchiveImportOutcome.BadEntry, null);
    }

    // The copy is written before anything changes; the oldest copies beyond KeptCopies are dropped.
    private bool KeepCopy(PluginConfiguration current, string pluginVersion)
    {
        var folder = Path.Combine(_dataFolder, CopiesFolderName);
        var name = "before-import-" + _timeProvider.GetUtcNow().UtcDateTime.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture) + ".zip";
        try
        {
            var archive = Export(current, pluginVersion);
            _fileSystem.CreateDirectory(folder);
            _fileSystem.WriteAllBytes(Path.Combine(folder, name), archive);
            foreach (var old in _fileSystem.GetFiles(folder, "before-import-*.zip", SearchOption.TopDirectoryOnly).OrderDescending(StringComparer.Ordinal).Skip(KeptCopies))
            {
                _fileSystem.Delete(old);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Could not keep a copy of the current state in '{Folder}': nothing was imported.", folder);
            return false;
        }
    }

    private sealed record Content(
        PluginConfiguration Configuration,
        IReadOnlyList<(string Path, byte[] Bytes)> Lists,
        IReadOnlyList<(string Name, string Json)> Users);

    private sealed class Manifest
    {
        public int Format { get; set; }

        public string PluginVersion { get; set; } = string.Empty;

        public int ConfigurationSchema { get; set; }

        public int UserSettingsSchema { get; set; }

        public DateTime ExportedAtUtc { get; set; }
    }
}
