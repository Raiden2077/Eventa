using Eventa.Api.Models;
using Eventa.Api.Storage;
using Xunit;

namespace Eventa.Tests;

public sealed class EventaStoreTests : IDisposable
{
    private readonly string _tempDir;

    public EventaStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "eventa-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task SeedInitialization_PopulatesEventsRequestsAndConsistentSummary()
    {
        var store = new JsonEventaStore(_tempDir);

        var bootstrap = await store.GetBootstrapAsync("student-1", "owner-1");

        Assert.Equal(5, bootstrap.Categories.Count);
        Assert.Equal(6, bootstrap.Events.Count);
        Assert.Equal(8, bootstrap.TeamRequests.Count);
        Assert.Equal(6, bootstrap.Summary.TotalEvents);
        Assert.Equal(6, bootstrap.Summary.ActiveTeamRequestsCount);
        Assert.Equal(2, bootstrap.Summary.FormedTeamsCount);
        Assert.True(File.Exists(Path.Combine(_tempDir, "eventa-store.json")));
    }

    [Fact]
    public async Task CreateEvent_PersistsToDiskAcrossStoreInstances()
    {
        var store1 = new JsonEventaStore(_tempDir);
        var req = new CreateEventRequest(
            "НОЧНОЙ ТУРНИР ПО FIFA",
            EventCategories.Sport,
            "ПТ, 22:00",
            "Общага №4, холл",
            "Турнир 2x2 на вылет",
            "Спортклуб",
            true);

        var (ok, created, error) = await store1.CreateEventAsync(req, "stu-42", "own-42", "Даня, 2 курс", "@danya_pi");

        Assert.True(ok, error);
        Assert.NotNull(created);
        Assert.Equal("НОЧНОЙ ТУРНИР ПО FIFA", created!.Title);
        Assert.Equal(1, created.GoingCount);
        Assert.True(created.IsGoing);
        Assert.True(created.IsMine);

        var store2 = new JsonEventaStore(_tempDir);
        var loadedEvents = await store2.GetEventsAsync("stu-42", "own-42", EventCategories.Sport, true, "FIFA");

        Assert.Contains(loadedEvents, e => e.Id == created.Id && e.Title == "НОЧНОЙ ТУРНИР ПО FIFA");
    }

    [Fact]
    public async Task CreateEvent_ValidatesRequiredFieldsAndCategory()
    {
        var store = new JsonEventaStore(_tempDir);

        var (ok, _, error) = await store.CreateEventAsync(
            new CreateEventRequest("AB", "НЕСУЩЕСТВУЮЩАЯ", "ПТ", "Корпус", null, null, false),
            "stu-1", "own-1", null, null);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));

        var (okCat, _, errorCat) = await store.CreateEventAsync(
            new CreateEventRequest("Valid Title", "UNKNOWN", "ПТ 20:00", "Корпус 1", null, null, false),
            "stu-1", "own-1", null, null);

        Assert.False(okCat);
        Assert.Contains("категор", errorCat!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ToggleGoing_IsIdempotentPerStudentAndUpdatesCounts()
    {
        var store = new JsonEventaStore(_tempDir);
        var before = (await store.GetEventsAsync("stu-a", null, null, false, null)).First(e => e.Id == 1);

        var (found1, joinA) = await store.ToggleGoingAsync(1, "stu-a", new ToggleGoingRequest("Аня, 2 курс", "@anya_dev"));
        Assert.True(found1);
        Assert.True(joinA!.IsGoing);
        Assert.Equal(before.GoingCount + 1, joinA.GoingCount);

        var (found2, joinB) = await store.ToggleGoingAsync(1, "stu-b", new ToggleGoingRequest("Борис, 3 курс", "t.me/boris_qa"));
        Assert.True(found2);
        Assert.True(joinB!.IsGoing);
        Assert.Equal(before.GoingCount + 2, joinB.GoingCount);

        var (_, leaveA) = await store.ToggleGoingAsync(1, "stu-a", null);
        Assert.False(leaveA!.IsGoing);
        Assert.Equal(before.GoingCount + 1, leaveA.GoingCount);
    }

    [Theory]
    [InlineData("@dimon_dev", true, "@dimon_dev")]
    [InlineData("dimon_dev", true, "@dimon_dev")]
    [InlineData("https://t.me/dimon_dev", true, "@dimon_dev")]
    [InlineData("t.me/Dimon_99?start=1", true, "@Dimon_99")]
    [InlineData("ab", false, "")]
    [InlineData("bad user!", false, "")]
    public void TryNormalizeTelegram_HandlesLinksAndInvalidHandles(string raw, bool expectedOk, string expectedNormalized)
    {
        var (ok, normalized, _) = InputNormalizer.TryNormalizeTelegram(raw);

        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedNormalized, normalized);
    }

    [Fact]
    public async Task TeamRequestLifecycle_CreateToggleFoundAndOwnerEnforcement()
    {
        var store = new JsonEventaStore(_tempDir);

        var (ok, created, error) = await store.CreateTeamRequestAsync(
            new CreateTeamRequest(1, "Миша, 2 курс ПИ", "Фронтендер", "Верстаю без душноты, готов к хакатону", "https://t.me/misha_ui"),
            "owner-misha");

        Assert.True(ok, error);
        Assert.Equal("@misha_ui", created!.Telegram);
        Assert.Equal(TeamRequestStatuses.Active, created.Status);

        // Another user cannot mark it found
        var (foundOther, forbiddenOther, _, _) = await store.UpdateTeamRequestStatusAsync(
            created.Id, TeamRequestStatuses.Found, "owner-intruder", isOrganizerMode: false);
        Assert.True(foundOther);
        Assert.True(forbiddenOther);

        // Owner marks team found
        var (foundOwner, forbiddenOwner, updated, errOwner) = await store.UpdateTeamRequestStatusAsync(
            created.Id, TeamRequestStatuses.Found, "owner-misha", isOrganizerMode: false);
        Assert.True(foundOwner);
        Assert.False(forbiddenOwner);
        Assert.Null(errOwner);
        Assert.Equal(TeamRequestStatuses.Found, updated!.Status);

        var summary = await store.GetSummaryAsync();
        Assert.Equal(3, summary.FormedTeamsCount); // 2 seeded + 1 created & marked found
    }

    [Fact]
    public async Task OrganizerCsvReport_ContainsEventsAndMetrics()
    {
        var store = new JsonEventaStore(_tempDir);

        var csv = await store.BuildOrganizerCsvReportAsync();

        Assert.Contains("Мероприятие;Категория;Дата;Локация", csv);
        Assert.Contains("NIGHT HACK", csv);
    }
}
