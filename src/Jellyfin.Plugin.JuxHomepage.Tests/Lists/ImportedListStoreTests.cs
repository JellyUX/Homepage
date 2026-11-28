using System.Text;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Lists;

public sealed class ImportedListStoreTests : IDisposable
{
    private static readonly byte[] Source = Encoding.UTF8.GetBytes("Title,Year\r\nWings,1927\r\nCafé Society,2016\r\n");

    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-" + Guid.NewGuid());
    private readonly FailingFileSystem _fileSystem = new();
    private readonly ManualTimeProvider _clock = new();
    private readonly ImportedListStore _store;

    public ImportedListStoreTests()
    {
        _store = new ImportedListStore(_dataFolder, _fileSystem, _clock, NullLogger<ImportedListStore>.Instance);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public void Create_KeepsTheSourceByteForByte_UnderTheListsFolderOnly()
    {
        var list = _store.Create("Winners", Source, Document())!;

        Assert.Equal(Source, _store.ReadSource(list.Id));
        var read = _store.Read(list.Id);
        Assert.Equal(StoredReadStatus.Ok, read.Status);
        Assert.Equal("Winners", read.Value!.Name);
        Assert.Equal(2, read.Value.EntryCount);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, read.Value.ImportedAtUtc);
        var folder = Path.Combine(_dataFolder, "lists", list.Id.ToString("N"));
        Assert.All(Directory.GetFiles(_dataFolder, "*", SearchOption.AllDirectories), path => Assert.StartsWith(folder, path, StringComparison.Ordinal));
    }

    [Fact]
    public void Create_WhenTheDiskRefusesTheWrite_AnswersNullAndLeavesNoList()
    {
        _fileSystem.FailWrites = true;

        Assert.Null(_store.Create("Winners", Source, Document()));

        _fileSystem.FailWrites = false;
        Assert.Empty(_store.ReadAll());
    }

    [Fact]
    public void Read_DamagedDescriptionWithoutABackup_IsReportedDamagedAndLeftInPlace()
    {
        var list = _store.Create("Winners", Source, Document())!;
        var path = PathOf(list.Id, ImportedListStore.ListFileName);
        File.WriteAllText(path, "{\"Format\":1,\"Id\":");

        var read = _store.Read(list.Id);

        Assert.Equal(StoredReadStatus.Damaged, read.Status);
        Assert.Null(read.Value);
        Assert.True(_store.HasDamagedFile());
        Assert.Equal("{\"Format\":1,\"Id\":", File.ReadAllText(path));
        Assert.Equal(StoredReadStatus.Damaged, Assert.Single(_store.ReadAll()).Read.Status);
    }

    [Fact]
    public void Read_DamagedDescription_IsReadFromItsBackup_WhichADamagedFileNeverReplaces()
    {
        var list = _store.Create("Winners", Source, Document())!;
        _clock.Advance(TimeSpan.FromDays(1));
        _store.ReplaceSource(list.Id, Source, Document());
        var path = PathOf(list.Id, ImportedListStore.ListFileName);
        var backup = File.ReadAllText(path + ImportedListStore.BackupSuffix);
        File.WriteAllText(path, "not json");

        var read = _store.Read(list.Id);

        Assert.Equal(StoredReadStatus.Ok, read.Status);
        Assert.True(read.PrimaryDamaged);
        Assert.Equal(list.ImportedAtUtc, read.Value!.UpdatedAtUtc);
        Assert.True(_store.HasDamagedFile());

        Assert.Equal(ListWriteOutcome.Written, _store.ReplaceSource(list.Id, Source, Document()).Outcome);
        Assert.Equal(backup, File.ReadAllText(path + ImportedListStore.BackupSuffix));
        Assert.False(_store.HasDamagedFile());
    }

    [Fact]
    public void Read_AFileOfAnotherFormatOrOfAnotherList_IsDamaged()
    {
        var first = _store.Create("First", Source, Document())!;
        var second = _store.Create("Second", Source, Document())!;
        File.Copy(PathOf(first.Id, ImportedListStore.ListFileName), PathOf(second.Id, ImportedListStore.ListFileName), overwrite: true);

        Assert.Equal(StoredReadStatus.Damaged, _store.Read(second.Id).Status);
    }

    [Fact]
    public void ReplaceSource_KeepsTheIdTheNameAndTheFormerFile()
    {
        var list = _store.Create("Winners", Source, Document())!;
        var newer = Encoding.UTF8.GetBytes("Title,Year\r\nSunrise,1927\r\n");
        _clock.Advance(TimeSpan.FromHours(2));

        var (outcome, replaced) = _store.ReplaceSource(list.Id, newer, Document(entries: 1));

        Assert.Equal(ListWriteOutcome.Written, outcome);
        Assert.Equal("Winners", replaced!.Name);
        Assert.Equal(list.ImportedAtUtc, replaced.ImportedAtUtc);
        Assert.Equal(list.ImportedAtUtc.AddHours(2), replaced.UpdatedAtUtc);
        Assert.Equal(1, replaced.EntryCount);
        Assert.Equal(newer, _store.ReadSource(list.Id));
        Assert.Equal(Source, File.ReadAllBytes(PathOf(list.Id, ImportedListStore.PreviousSourceFileName)));
        Assert.Equal(ListWriteOutcome.Missing, _store.ReplaceSource(Guid.NewGuid(), newer, Document()).Outcome);
    }

    [Fact]
    public void ReplaceSource_WhenTheDiskRefusesTheWrite_KeepsTheFormerFile()
    {
        var list = _store.Create("Winners", Source, Document())!;
        _fileSystem.FailWrites = true;

        var (outcome, _) = _store.ReplaceSource(list.Id, Encoding.UTF8.GetBytes("Title,Year\r\nSunrise,1927\r\n"), Document(entries: 1));

        _fileSystem.FailWrites = false;
        Assert.Equal(ListWriteOutcome.Failed, outcome);
        Assert.Equal(Source, _store.ReadSource(list.Id));
        Assert.Equal(2, _store.Read(list.Id).Value!.EntryCount);
    }

    [Fact]
    public void ReplaceSource_ADescriptionCopiedFromAnotherList_NeverReplacesTheBackup()
    {
        var first = _store.Create("First", Source, Document())!;
        var second = _store.Create("Second", Source, Document())!;
        _store.ReplaceSource(second.Id, Source, Document());
        File.Copy(PathOf(first.Id, ImportedListStore.ListFileName), PathOf(second.Id, ImportedListStore.ListFileName), overwrite: true);

        _store.ReplaceSource(second.Id, Source, Document());

        Assert.Contains(second.Id.ToString(), File.ReadAllText(PathOf(second.Id, ImportedListStore.ListFileName + ImportedListStore.BackupSuffix)), StringComparison.Ordinal);
        Assert.Equal("Second", _store.Read(second.Id).Value!.Name);
    }

    [Fact]
    public async Task UpdateCorrections_FromManyRequestsAtOnce_KeepsEveryOne()
    {
        var list = _store.Create("Winners", Source, Document())!;

        await Task.WhenAll(Enumerable.Range(0, 40).Select(i => Task.Run(() =>
            _store.UpdateCorrections(list.Id, corrections => corrections["t:film " + i + "|2000"] = new ListCorrection { NoMatch = true }))));

        Assert.Equal(40, _store.ReadCorrections(list.Id).Value!.Count);
    }

    [Fact]
    public void Corrections_SurviveADamagedFileThroughTheirBackup_AndAreNeverWrittenOverTwoDamagedFiles()
    {
        var list = _store.Create("Winners", Source, Document())!;
        var pinned = Guid.NewGuid();
        Assert.Empty(_store.ReadCorrections(list.Id).Value!);
        Assert.Equal(ListWriteOutcome.Written, Write(list.Id, Corrections(("t:wings|1927", pinned))));
        Assert.Equal(ListWriteOutcome.Written, Write(list.Id, Corrections(("t:wings|1927", pinned), ("t:other|2000", Guid.NewGuid()))));
        var path = PathOf(list.Id, ImportedListStore.CorrectionsFileName);

        File.WriteAllText(path, "{");
        var fromBackup = _store.ReadCorrections(list.Id);

        Assert.Equal(StoredReadStatus.Ok, fromBackup.Status);
        Assert.True(fromBackup.PrimaryDamaged);
        Assert.Equal(pinned, Assert.Single(fromBackup.Value!).Value.ItemId);

        File.WriteAllText(path + ImportedListStore.BackupSuffix, "{");

        Assert.Equal(StoredReadStatus.Damaged, _store.ReadCorrections(list.Id).Status);
        Assert.Equal(ListWriteOutcome.Damaged, Write(list.Id, Corrections()));
        Assert.Equal("{", File.ReadAllText(path));
    }

    [Fact]
    public void UpdateCorrections_UnknownListOrRefusedWrite_SaysSo()
    {
        var list = _store.Create("Winners", Source, Document())!;

        Assert.Equal(ListWriteOutcome.Missing, Write(Guid.NewGuid(), Corrections()));
        _fileSystem.FailWrites = true;
        Assert.Equal(ListWriteOutcome.Failed, Write(list.Id, Corrections()));
    }

    [Fact]
    public void Update_ChangesTheDescription_WhichANewFileOfTheListKeeps()
    {
        var list = _store.Create("Winners", Source, Document())!;
        var collection = Guid.NewGuid();

        var outcome = _store.Update(list.Id, stored => stored.CollectionId = collection);
        var (_, replaced) = _store.ReplaceSource(list.Id, Encoding.UTF8.GetBytes("Title,Year\r\nSunrise,1927\r\n"), Document(entries: 1));

        Assert.Equal(ListWriteOutcome.Written, outcome);
        Assert.Equal(collection, replaced!.CollectionId);
        Assert.Equal(collection, _store.Read(list.Id).Value!.CollectionId);
        Assert.Equal(ListWriteOutcome.Missing, _store.Update(Guid.NewGuid(), _ => { }));
        _fileSystem.FailWrites = true;
        Assert.Equal(ListWriteOutcome.Failed, _store.Update(list.Id, stored => stored.CollectionId = null));
    }

    [Fact]
    public void Update_OfAListWhoseDescriptionAndCopyAreDamaged_WritesNothingOverThem()
    {
        var list = _store.Create("Winners", Source, Document())!;
        File.WriteAllText(PathOf(list.Id, ImportedListStore.ListFileName), "{");

        Assert.Equal(ListWriteOutcome.Damaged, _store.Update(list.Id, stored => stored.Name = "Other"));
        Assert.Equal("{", File.ReadAllText(PathOf(list.Id, ImportedListStore.ListFileName)));
    }

    [Fact]
    public void HasDamagedFile_ReadsTheListsFromTheDiskAtMostOnceAMinute_UnlessTheStoreSawAChange()
    {
        var list = _store.Create("Winners", Source, Document())!;
        Assert.False(_store.HasDamagedFile());
        var readsAfterTheFirstLook = _fileSystem.Reads;

        Assert.False(_store.HasDamagedFile());
        Assert.False(_store.HasDamagedFile());
        Assert.Equal(readsAfterTheFirstLook, _fileSystem.Reads);

        // Damage the store has not seen is found by the next look at the disk.
        File.WriteAllText(PathOf(list.Id, ImportedListStore.ListFileName), "{");
        File.Delete(PathOf(list.Id, ImportedListStore.ListFileName) + ImportedListStore.BackupSuffix);
        Assert.False(_store.HasDamagedFile());
        _clock.Advance(ImportedListStore.DamageCheckLifetime);
        Assert.True(_store.HasDamagedFile());

        // A write of the store is seen at once.
        var other = _store.Create("Others", Source, Document())!;
        File.WriteAllText(PathOf(list.Id, ImportedListStore.ListFileName), File.ReadAllText(PathOf(other.Id, ImportedListStore.ListFileName)).Replace(other.Id.ToString(), list.Id.ToString()));
        Assert.Equal(ListWriteOutcome.Written, _store.Update(list.Id, stored => stored.Name = "Winners"));
        Assert.False(_store.HasDamagedFile());
    }

    private static ImportedListDocument Document(int entries = 2) =>
        new(
            ImportedListFormat.GenericCsv,
            null,
            Enumerable.Range(1, entries).Select(i => new ImportedListEntry(i, "Film " + i, 2000, null, null, null)).ToList(),
            0);

    private static Dictionary<string, ListCorrection> Corrections(params (string Key, Guid ItemId)[] pins) =>
        pins.ToDictionary(p => p.Key, p => new ListCorrection { ItemId = p.ItemId });

    private ListWriteOutcome Write(Guid id, Dictionary<string, ListCorrection> all) =>
        _store.UpdateCorrections(id, corrections =>
        {
            corrections.Clear();
            foreach (var (key, correction) in all)
            {
                corrections[key] = correction;
            }
        });

    private string PathOf(Guid id, string fileName) => Path.Combine(_dataFolder, "lists", id.ToString("N"), fileName);
}
