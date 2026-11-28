using System.Text;
using Jellyfin.Plugin.JuxHomepage.Controllers;
using Jellyfin.Plugin.JuxHomepage.Lists;
using Jellyfin.Plugin.JuxHomepage.TMDb;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Plugin.JuxHomepage.Tests.Controllers;

// The import boundary (LIST-03): a file is stored whole or refused with its reason, and a refusal stores nothing.
public sealed class JuxHomepageListsControllerTests : IDisposable
{
    private const string LetterboxdList =
        "Letterboxd list export v7\r\n"
        + "Date,Name,Tags,URL,Description\r\n"
        + "2024-05-20,Award winners,,https://boxd.it/aaaa,\"<b>bold</b> <script>alert(1)</script>\"\r\n"
        + "\r\n"
        + "Position,Name,Year,URL,Description\r\n"
        + "1,Wings,1927,https://boxd.it/1osO,\r\n";

    private readonly string _dataFolder = Path.Combine(Path.GetTempPath(), "jux-lists-api-" + Guid.NewGuid());
    private readonly FailingFileSystem _fileSystem = new();
    private readonly ImportedListStore _store;
    private readonly ListMatchingService _matching;

    public JuxHomepageListsControllerTests()
    {
        _store = new ImportedListStore(_dataFolder, _fileSystem, new ManualTimeProvider(), NullLogger<ImportedListStore>.Instance);
        var library = new Mock<ILibraryManager>();
        library.Setup(l => l.GetItemList(It.IsAny<InternalItemsQuery>())).Returns([]);
        _matching = new ListMatchingService(_store, library.Object, Mock.Of<ITMDbApiClient>(), () => null, new ManualTimeProvider(), NullLogger<ListMatchingService>.Instance);
    }

    public void Dispose()
    {
        _matching.WhenIdleForTesting().GetAwaiter().GetResult();
        _matching.Dispose();
        if (Directory.Exists(_dataFolder))
        {
            Directory.Delete(_dataFolder, recursive: true);
        }
    }

    [Fact]
    public async Task UploadList_StoresTheFileUnderAServerDrawnId_AndNeverKeepsTheDescriptionOutsideTheSource()
    {
        var bytes = Encoding.UTF8.GetBytes(LetterboxdList);

        var result = await Controller(bytes).UploadList(null, CancellationToken.None);

        var created = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        var summary = Assert.IsType<ImportedListSummary>(created.Value);
        Assert.Equal("Award winners", summary.Name);
        Assert.Equal(1, summary.EntryCount);
        Assert.False(summary.Damaged);
        Assert.Equal(bytes, _store.ReadSource(summary.Id));
        await _matching.WhenIdleForTesting();
        var folder = Path.Combine(_dataFolder, "lists", summary.Id.ToString("N"));
        Assert.All(
            Directory.GetFiles(folder).Where(path => Path.GetFileName(path) != ImportedListStore.SourceFileName),
            path => Assert.DoesNotContain("script", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase));
        var listed = Assert.Single(Lists());
        Assert.Equal(summary, listed with { Matching = null });
        Assert.Equal(("LetterboxdList", false), (listed.SourceFormat, listed.HasCollection));
        Assert.Equal(new ListMatchingSummary(ListMatchingState.Done, 1, 0, 1, 0, 0, ListTmdbState.NoKey, false), listed.Matching);
    }

    [Fact]
    public async Task GetListSource_SendsBackTheFileByteForByte()
    {
        var bytes = Encoding.UTF8.GetBytes(LetterboxdList);
        var created = await Controller(bytes).UploadList(null, CancellationToken.None);
        var id = Assert.IsType<ImportedListSummary>(Assert.IsType<ObjectResult>(created.Result).Value).Id;
        var controller = new JuxHomepageListsController(_store, _matching);

        var file = Assert.IsType<FileContentResult>(controller.GetListSource(id));

        Assert.Equal(bytes, file.FileContents);
        Assert.Equal("text/csv", file.ContentType);
        Assert.Equal(id.ToString("N") + ".csv", file.FileDownloadName);
        Assert.IsType<NotFoundResult>(controller.GetListSource(Guid.NewGuid()));
    }

    [Fact]
    public async Task ResetListCorrections_FreesAListWhoseCorrectionsCanNoLongerBeRead()
    {
        var created = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList(null, CancellationToken.None);
        var id = Assert.IsType<ImportedListSummary>(Assert.IsType<ObjectResult>(created.Result).Value).Id;
        await _matching.WhenIdleForTesting();
        var controller = new JuxHomepageListsController(_store, _matching);
        var key = Assert.IsType<ListReport>(Assert.IsType<OkObjectResult>(controller.GetListReport(id).Result).Value).NotFound[0].Key;
        Assert.IsType<NoContentResult>(controller.SetListCorrection(id, new ListCorrectionRequest { Key = key, NoMatch = true }));
        await _matching.WhenIdleForTesting();
        var corrected = Assert.IsType<ListReport>(Assert.IsType<OkObjectResult>(controller.GetListReport(id).Result).Value);
        Assert.Equal(key, Assert.Single(corrected.Corrected).Key);
        var folder = Path.Combine(_dataFolder, "lists", id.ToString("N"));
        File.WriteAllText(Path.Combine(folder, ImportedListStore.CorrectionsFileName), "{");
        File.WriteAllText(Path.Combine(folder, ImportedListStore.CorrectionsFileName + ImportedListStore.BackupSuffix), "{");
        Assert.IsType<ConflictObjectResult>(controller.SetListCorrection(id, new ListCorrectionRequest { Key = key }));

        var reset = controller.ResetListCorrections(id);
        await _matching.WhenIdleForTesting();

        Assert.IsType<NoContentResult>(reset);
        var report = Assert.IsType<ListReport>(Assert.IsType<OkObjectResult>(controller.GetListReport(id).Result).Value);
        Assert.Empty(report.Corrected);
        Assert.False(report.CorrectionsDamaged);
        Assert.False(_store.HasDamagedFile());
        Assert.IsType<NoContentResult>(controller.SetListCorrection(id, new ListCorrectionRequest { Key = key, NoMatch = true }));
        Assert.IsType<NotFoundResult>(controller.ResetListCorrections(Guid.NewGuid()));
    }

    [Fact]
    public async Task UploadList_BeyondTheLargestNumberOfLists_IsRefused_AndADeletedListFreesItsPlace()
    {
        var bytes = Encoding.UTF8.GetBytes("Title,Year\r\nWings,1927\r\n");
        var document = ListCsvReader.Read(bytes).Document!;
        var first = _store.Create("First", bytes, document)!.Id;
        for (var i = 1; i < ImportedListStore.MaxLists; i++)
        {
            Assert.NotNull(_store.Create("List " + i, bytes, document));
        }

        var refused = await Controller(bytes).UploadList(null, CancellationToken.None);
        Assert.True(_store.MarkDeleted(first));
        var accepted = await Controller(bytes).UploadList(null, CancellationToken.None);

        Assert.Equal(new ImportedListError("TooManyLists"), Assert.IsType<ConflictObjectResult>(refused.Result).Value);
        Assert.Equal(StatusCodes.Status201Created, Assert.IsType<ObjectResult>(accepted.Result).StatusCode);
    }

    [Fact]
    public async Task UploadList_NameOfTheRequest_WinsOverTheFile_WithoutControlCharacters()
    {
        var result = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList("  My\u0007 list\r\n", CancellationToken.None);

        Assert.Equal("My list", Assert.IsType<ImportedListSummary>(Assert.IsType<ObjectResult>(result.Result).Value).Name);
    }

    [Theory]
    [InlineData("Date,Content\r\n2024-01-02,something\r\n", "UnknownHeader")]
    [InlineData("Title,Year\r\n\"Never closed,1999\r\n", "MalformedQuotes")]
    [InlineData("", "Empty")]
    public async Task UploadList_FileThatIsNotAList_Answers400WithTheReasonAndStoresNothing(string csv, string reason)
    {
        var result = await Controller(Encoding.UTF8.GetBytes(csv)).UploadList(null, CancellationToken.None);

        var refused = Assert.IsType<BadRequestObjectResult>(result.Result);
        Assert.Equal(new ImportedListError(reason), refused.Value);
        Assert.False(Directory.Exists(Path.Combine(_dataFolder, "lists")));
    }

    [Fact]
    public async Task UploadList_BinaryOrBadlyEncodedFile_Answers400()
    {
        var binary = await Controller([0x50, 0x4B, 0x03, 0x04, 0x00, 0x00]).UploadList(null, CancellationToken.None);
        var latin1 = await Controller([.. Encoding.UTF8.GetBytes("Title\r\nCaf"), 0xE9]).UploadList(null, CancellationToken.None);

        Assert.Equal(new ImportedListError("NotText"), Assert.IsType<BadRequestObjectResult>(binary.Result).Value);
        Assert.Equal(new ImportedListError("NotUtf8"), Assert.IsType<BadRequestObjectResult>(latin1.Result).Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadList_OneByteOverTheLimit_Answers413_WhetherTheLengthIsDeclaredOrNot(bool declared)
    {
        var bytes = new byte[ListCsvReader.MaxBytes + 1];
        Array.Fill(bytes, (byte)'a');
        var controller = Controller(bytes);
        controller.Request.ContentLength = declared ? bytes.Length : null;

        var result = await controller.UploadList(null, CancellationToken.None);

        var refused = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, refused.StatusCode);
        Assert.Equal(new ImportedListError("TooLarge"), refused.Value);
        Assert.Empty(Lists());
    }

    [Fact]
    public async Task UploadList_WhenTheDiskRefusesTheWrite_Answers500()
    {
        _fileSystem.FailWrites = true;

        var result = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList(null, CancellationToken.None);

        Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<ObjectResult>(result.Result).StatusCode);
    }

    [Fact]
    public async Task ReplaceListSource_KeepsTheList_AndRefusesAnUnknownIdOrABadFileWithoutTouchingIt()
    {
        var created = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList(null, CancellationToken.None);
        var id = ((ImportedListSummary)((ObjectResult)created.Result!).Value!).Id;
        var newer = Encoding.UTF8.GetBytes("Title,Year\r\nSunrise,1927\r\nWings,1927\r\n");

        var unknown = await Controller(newer).ReplaceListSource(Guid.NewGuid(), CancellationToken.None);
        var refused = await Controller(Encoding.UTF8.GetBytes("Date,Content\r\n")).ReplaceListSource(id, CancellationToken.None);

        Assert.IsType<NotFoundResult>(unknown.Result);
        Assert.IsType<BadRequestObjectResult>(refused.Result);
        Assert.Equal(Encoding.UTF8.GetBytes(LetterboxdList), _store.ReadSource(id));

        var replaced = await Controller(newer).ReplaceListSource(id, CancellationToken.None);

        var summary = Assert.IsType<ImportedListSummary>(Assert.IsType<OkObjectResult>(replaced.Result).Value);
        Assert.Equal(id, summary.Id);
        Assert.Equal("Award winners", summary.Name);
        Assert.Equal(2, summary.EntryCount);
        Assert.Equal(newer, _store.ReadSource(id));
    }

    [Fact]
    public async Task GetLists_DamagedList_IsListedAsDamaged()
    {
        var created = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList(null, CancellationToken.None);
        var id = ((ImportedListSummary)((ObjectResult)created.Result!).Value!).Id;
        await _matching.WhenIdleForTesting();
        File.WriteAllText(Path.Combine(_dataFolder, "lists", id.ToString("N"), ImportedListStore.ListFileName), "{");

        var listed = Assert.Single(Lists());

        Assert.Equal(id, listed.Id);
        Assert.True(listed.Damaged);
        Assert.Equal(new ImportedListError("Damaged"), Assert.IsType<ConflictObjectResult>(new JuxHomepageListsController(_store, _matching).MatchList(id)).Value);
        Assert.True(_store.HasDamagedFile());
    }

    [Fact]
    public async Task ReportMatchAndCorrections_AnswerTheStateOfTheList_AndRefuseWithTheReason()
    {
        var created = await Controller(Encoding.UTF8.GetBytes(LetterboxdList)).UploadList(null, CancellationToken.None);
        var id = ((ImportedListSummary)((ObjectResult)created.Result!).Value!).Id;
        await _matching.WhenIdleForTesting();
        var controller = new JuxHomepageListsController(_store, _matching);

        var report = Assert.IsType<ListReport>(Assert.IsType<OkObjectResult>(controller.GetListReport(id).Result).Value);
        var unknownEntry = controller.SetListCorrection(id, new ListCorrectionRequest { Key = "u:https://boxd.it/1oso", NoMatch = true });
        var saved = controller.SetListCorrection(id, new ListCorrectionRequest { Key = report.NotFound[0].Key, NoMatch = true });
        var matching = controller.MatchList(id);
        await _matching.WhenIdleForTesting();

        Assert.Equal((ListMatchingState.Done, 1, 0), (report.State, report.Total, report.Found));
        Assert.Equal("u:https://boxd.it/1osO", report.NotFound[0].Key);
        Assert.Equal(new ImportedListError("UnknownEntry"), Assert.IsType<BadRequestObjectResult>(unknownEntry).Value);
        Assert.IsType<NoContentResult>(saved);
        Assert.IsType<AcceptedResult>(matching);
        Assert.IsType<NotFoundResult>(controller.GetListReport(Guid.NewGuid()).Result);
        Assert.IsType<NotFoundResult>(controller.MatchList(Guid.NewGuid()));
        Assert.IsType<NotFoundResult>(controller.SetListCorrection(Guid.NewGuid(), new ListCorrectionRequest { Key = "k", NoMatch = true }));

        File.WriteAllText(Path.Combine(_dataFolder, "lists", id.ToString("N"), ImportedListStore.CorrectionsFileName), "{");
        File.WriteAllText(Path.Combine(_dataFolder, "lists", id.ToString("N"), ImportedListStore.CorrectionsFileName + ImportedListStore.BackupSuffix), "{");
        var damaged = controller.SetListCorrection(id, new ListCorrectionRequest { Key = report.NotFound[0].Key });
        Assert.Equal(new ImportedListError("Damaged"), Assert.IsType<ConflictObjectResult>(damaged).Value);
    }

    private IReadOnlyList<ImportedListSummary> Lists() =>
        Assert.IsAssignableFrom<IReadOnlyList<ImportedListSummary>>(
            Assert.IsType<OkObjectResult>(new JuxHomepageListsController(_store, _matching).GetLists().Result).Value);

    private JuxHomepageListsController Controller(byte[] body)
    {
        var context = new DefaultHttpContext();
        context.Request.Body = new MemoryStream(body);
        return new JuxHomepageListsController(_store, _matching) { ControllerContext = new ControllerContext { HttpContext = context } };
    }
}
