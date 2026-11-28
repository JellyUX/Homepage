using System.IO.Compression;
using System.Text;
using Jellyfin.Plugin.JuxHomepage.Configuration;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.Widgets;
using Jellyfin.Plugin.JuxHomepage.Widgets.Connected;
using MediaBrowser.Common.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Configuration;

// The export holds what the plugin cannot compute again (LIST-01); an import is checked whole before
// anything is written and keeps a copy of the state it replaces.
public sealed class ConfigurationArchiveTests : IDisposable
{
    private const string Csv = "Title,Year\r\nHeat,1995\r\nRan,1985\r\n";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "jux-archive-" + Guid.NewGuid());
    private readonly ManualTimeProvider _clock = new();
    private readonly List<IDisposable> _owned = [];

    public void Dispose()
    {
        _owned.ForEach(o => o.Dispose());
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void AnExportImportedOnAnEmptyServer_BringsBackTheConfigurationTheListsAndTheUserSettings()
    {
        var source = Server("source");
        var user = Guid.NewGuid();
        var list = source.Lists.Create("Winners", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        Assert.Equal(ListWriteOutcome.Written, source.Lists.UpdateCorrections(list, c => c["t:heat|1995"] = new ListCorrection { NoMatch = true }));
        var deleted = source.Lists.Create("Gone", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        Assert.True(source.Lists.MarkDeleted(deleted));
        Assert.True(source.Users.UpdateUserConfiguration(user, settings =>
        {
            settings.HiddenSections = ["jux.admin.genre"];
            return true;
        }));
        var configuration = Configuration(list);

        var archive = source.Archive.Export(configuration, "2.21.0.12");
        var target = Server("target");
        PluginConfiguration? saved = null;
        var outcome = target.Archive.Import(archive, new PluginConfiguration(), "2.21.0.12", c => saved = c);

        Assert.Equal(ArchiveImportOutcome.Imported, outcome);
        Assert.NotNull(saved);
        Assert.Equal("the-key", saved.ApiKeys.TMDb);
        var row = Assert.Single(saved.Widgets, w => w.WidgetType == ImportedListWidget.TypeName);
        Assert.Equal(list.ToString(), row.ExtraParams.Single(p => p.Key == WidgetConfig.ValueParam).Value);
        Assert.Equal(ListFiles(source, list), ListFiles(target, list));
        Assert.Contains(ImportedListStore.SourceFileName, ListFiles(target, list).Keys);
        Assert.Contains(ImportedListStore.CorrectionsFileName, ListFiles(target, list).Keys);
        Assert.Equal(Csv, Encoding.UTF8.GetString(target.Lists.ReadSource(list)!));
        Assert.False(Directory.Exists(Path.Combine(target.Folder, "lists", deleted.ToString("N"))));
        Assert.Equal(["jux.admin.genre"], target.Users.GetUserConfiguration(user)!.HiddenSections);
    }

    [Fact]
    public void AnImport_KeepsACopyOfTheStateItReplaces_WhichBringsThatStateBack()
    {
        var server = Server("s");
        var former = server.Lists.Create("Former", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        var other = Server("other");
        var incoming = other.Archive.Export(new PluginConfiguration(), "2.21.0.12");

        Assert.Equal(ArchiveImportOutcome.Imported, server.Archive.Import(incoming, Configuration(former), "2.21.0.12", _ => { }));
        Assert.Null(server.Lists.ReadSource(former));
        var copy = Assert.Single(Directory.GetFiles(Path.Combine(server.Folder, ConfigurationArchive.CopiesFolderName)));
        PluginConfiguration? restored = null;
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(ArchiveImportOutcome.Imported, server.Archive.Import(File.ReadAllBytes(copy), new PluginConfiguration(), "2.21.0.12", c => restored = c));

        Assert.Equal(Csv, Encoding.UTF8.GetString(server.Lists.ReadSource(former)!));
        Assert.Equal("the-key", restored!.ApiKeys.TMDb);
    }

    [Fact]
    public void OnlyTheLastCopies_AreKept()
    {
        var server = Server("s");
        var archive = server.Archive.Export(new PluginConfiguration(), "2.21.0.12");

        for (var i = 0; i < ConfigurationArchive.KeptCopies + 2; i++)
        {
            Assert.Equal(ArchiveImportOutcome.Imported, server.Archive.Import(archive, new PluginConfiguration(), "2.21.0.12", _ => { }));
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Equal(ConfigurationArchive.KeptCopies, Directory.GetFiles(Path.Combine(server.Folder, ConfigurationArchive.CopiesFolderName)).Length);
    }

    [Theory]
    [InlineData("garbage", ArchiveImportOutcome.NotAnArchive)]
    [InlineData("no-manifest", ArchiveImportOutcome.UnknownFormat)]
    [InlineData("other-format", ArchiveImportOutcome.UnknownFormat)]
    [InlineData("newer", ArchiveImportOutcome.NewerVersion)]
    [InlineData("no-configuration", ArchiveImportOutcome.BadConfiguration)]
    [InlineData("broken-configuration", ArchiveImportOutcome.BadConfiguration)]
    [InlineData("stray-file", ArchiveImportOutcome.BadEntry)]
    [InlineData("path-outside", ArchiveImportOutcome.BadEntry)]
    [InlineData("list-without-source", ArchiveImportOutcome.BadEntry)]
    [InlineData("list-file-of-another-kind", ArchiveImportOutcome.BadEntry)]
    [InlineData("user-file-of-another-user", ArchiveImportOutcome.BadEntry)]
    public void AnArchiveThatIsNotAnExport_IsRefusedWithItsReason_AndNothingIsWritten(string kind, ArchiveImportOutcome expected)
    {
        var server = Server("s");
        var kept = server.Lists.Create("Kept", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        var saved = false;

        var outcome = server.Archive.Import(Tampered(kind), new PluginConfiguration(), "2.21.0.12", _ => saved = true);

        Assert.Equal(expected, outcome);
        Assert.False(saved);
        Assert.Equal(Csv, Encoding.UTF8.GetString(server.Lists.ReadSource(kept)!));
        Assert.False(Directory.Exists(Path.Combine(server.Folder, ConfigurationArchive.CopiesFolderName)));
    }

    [Fact]
    public void WhenTheCopyCannotBeWritten_NothingIsImported()
    {
        var server = Server("s");
        var kept = server.Lists.Create("Kept", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        var archive = Server("other").Archive.Export(new PluginConfiguration(), "2.21.0.12");
        var saved = false;
        server.FileSystem.FailWrites = true;

        var outcome = server.Archive.Import(archive, new PluginConfiguration(), "2.21.0.12", _ => saved = true);

        server.FileSystem.FailWrites = false;
        Assert.Equal(ArchiveImportOutcome.NotStored, outcome);
        Assert.False(saved);
        Assert.Equal(Csv, Encoding.UTF8.GetString(server.Lists.ReadSource(kept)!));
    }

    [Fact]
    public void WhenTheCurrentStateCannotBeReadWhole_NoCopyIsMade_AndNothingIsImported()
    {
        var server = Server("s");
        var kept = server.Lists.Create("Kept", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        var archive = Server("other").Archive.Export(new PluginConfiguration(), "2.21.0.12");
        server.FileSystem.FailReads = true;

        Assert.Throws<IOException>(() => server.Archive.Export(new PluginConfiguration(), "2.21.0.12"));
        var outcome = server.Archive.Import(archive, new PluginConfiguration(), "2.21.0.12", _ => { });

        server.FileSystem.FailReads = false;
        Assert.Equal(ArchiveImportOutcome.NotStored, outcome);
        Assert.Equal(Csv, Encoding.UTF8.GetString(server.Lists.ReadSource(kept)!));
        Assert.False(Directory.Exists(Path.Combine(server.Folder, ConfigurationArchive.CopiesFolderName)));
    }

    // Found in review: a list the server still reads through the copy of its description made the whole
    // export, and the copy kept before an import, impossible to import.
    [Fact]
    public void AnExport_OfAListWhoseDescriptionIsDamaged_UsesItsCopy_AndLeavesOutAFolderThatIsNoList()
    {
        var source = Server("source");
        var list = source.Lists.Create("Winners", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        Assert.Equal(ListWriteOutcome.Written, source.Lists.Update(list, stored => stored.Name = "Winners again"));
        var folder = Path.Combine(source.Folder, "lists", list.ToString("N"));
        Assert.True(File.Exists(Path.Combine(folder, ImportedListStore.ListFileName + ImportedListStore.BackupSuffix)));
        File.WriteAllText(Path.Combine(folder, ImportedListStore.ListFileName), "{");
        var stray = Path.Combine(source.Folder, "lists", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stray);
        File.WriteAllText(Path.Combine(stray, ListMatchingService.MatchesFileName), "{}");

        var archive = source.Archive.Export(new PluginConfiguration(), "2.21.0.12");
        var target = Server("target");
        var outcome = target.Archive.Import(archive, new PluginConfiguration(), "2.21.0.12", _ => { });

        Assert.Equal(ArchiveImportOutcome.Imported, outcome);
        Assert.Equal(Csv, Encoding.UTF8.GetString(target.Lists.ReadSource(list)!));
        Assert.Single(Directory.GetDirectories(Path.Combine(target.Folder, "lists")));
    }

    private static PluginConfiguration Configuration(Guid list)
    {
        var configuration = new PluginConfiguration
        {
            Widgets =
            [
                new WidgetConfig
                {
                    WidgetType = ImportedListWidget.TypeName,
                    Enabled = true,
                    ExtraParams = [new WidgetExtraParam { Key = WidgetConfig.ValueParam, Value = list.ToString() }]
                }
            ]
        };
        configuration.ApiKeys.TMDb = "the-key";
        Plugin.MigrateConfiguration(configuration);
        return configuration;
    }

    private static Dictionary<string, string> ListFiles(TestServer server, Guid list) =>
        Directory.GetFiles(Path.Combine(server.Folder, "lists", list.ToString("N")))
            .ToDictionary(path => Path.GetFileName(path), path => Convert.ToBase64String(File.ReadAllBytes(path)));

    // A real export of a server with one list and one user, then changed the way the case says.
    private byte[] Tampered(string kind)
    {
        if (kind == "garbage")
        {
            return Encoding.UTF8.GetBytes("not a zip file");
        }

        var source = Server("tampered-" + kind);
        var list = source.Lists.Create("Winners", Encoding.UTF8.GetBytes(Csv), ListCsvReader.Read(Encoding.UTF8.GetBytes(Csv)).Document!)!.Id;
        var user = Guid.NewGuid();
        Assert.True(source.Users.UpdateUserConfiguration(user, _ => true));
        var listFolder = "lists/" + list.ToString("N") + "/";
        using var buffer = new MemoryStream();
        buffer.Write(source.Archive.Export(Configuration(list), "2.21.0.12"));
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Update, leaveOpen: true))
        {
            switch (kind)
            {
                case "no-manifest":
                    zip.GetEntry("manifest.json")!.Delete();
                    break;
                case "other-format":
                    Replace(zip, "manifest.json", "{\"Format\":2}");
                    break;
                case "newer":
                    Replace(zip, "manifest.json", "{\"Format\":1,\"ConfigurationSchema\":" + (Plugin.SchemaVersionNow + 1) + ",\"UserSettingsSchema\":1}");
                    break;
                case "no-configuration":
                    zip.GetEntry("configuration.xml")!.Delete();
                    break;
                case "broken-configuration":
                    Replace(zip, "configuration.xml", "<PluginConfiguration><Widgets>");
                    break;
                case "stray-file":
                    Replace(zip, "readme.txt", "hello");
                    break;
                case "path-outside":
                    Replace(zip, "lists/../../evil.json", "{}");
                    break;
                case "list-without-source":
                    zip.GetEntry(listFolder + ImportedListStore.SourceFileName)!.Delete();
                    break;
                case "list-file-of-another-kind":
                    Replace(zip, listFolder + "run.sh", "echo");
                    break;
                case "user-file-of-another-user":
                    Replace(zip, "users/" + Guid.NewGuid() + ".json", "{\"UserId\":\"" + user + "\"}");
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind));
            }
        }

        return buffer.ToArray();
    }

    private static void Replace(ZipArchive zip, string name, string text)
    {
        zip.GetEntry(name)?.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text);
    }

    private TestServer Server(string name)
    {
        var dataPath = Path.Combine(_root, name);
        var folder = Path.Combine(dataPath, "Jellyfin.Plugin.JuxHomepage");
        var fileSystem = new FailingFileSystem();
        var lists = new ImportedListStore(folder, fileSystem, _clock, NullLogger<ImportedListStore>.Instance);
        var users = new UserConfigurationStore(Mock.Of<IApplicationPaths>(p => p.DataPath == dataPath), fileSystem, NullLogger<UserConfigurationStore>.Instance);
        _owned.Add(users);
        var archive = new ConfigurationArchive(folder, lists, users, fileSystem, _clock, NullLogger<ConfigurationArchive>.Instance);
        return new TestServer(folder, fileSystem, lists, users, archive);
    }

    private sealed record TestServer(string Folder, FailingFileSystem FileSystem, ImportedListStore Lists, UserConfigurationStore Users, ConfigurationArchive Archive);
}
