using System.Net;
using System.Net.Http.Json;
using System.Text;
using Eventa.Api.Models;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eventa.Tests;

public sealed class EventaApiIntegrationTests : IAsyncLifetime
{
    private string _tempDir = string.Empty;
    private Microsoft.AspNetCore.Builder.WebApplication? _app;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "eventa-api-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);

        var webRoot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "Eventa.Api", "wwwroot"));

        _app = EventaAppHost.Build(
            ["--urls", "http://127.0.0.1:0"],
            dataDirectoryOverride: _tempDir,
            webRootOverride: webRoot);

        await _app.StartAsync();

        var server = _app.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()!.Addresses;
        var baseUrl = addresses.First();

        _client = new HttpClient(new HttpClientHandler { UseProxy = false })
        {
            BaseAddress = new Uri(baseUrl)
        };
        _client.DefaultRequestHeaders.Add("X-Student-Id", "integration-student");
        _client.DefaultRequestHeaders.Add("X-Owner-Token", "integration-owner");
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task FrontendStaticAssets_AreServedSuccessfully()
    {
        var htmlRes = await _client.GetAsync("/");
        var cssRes = await _client.GetAsync("/styles.css");
        var jsRes = await _client.GetAsync("/app.js");

        Assert.Equal(HttpStatusCode.OK, htmlRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cssRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, jsRes.StatusCode);

        var html = await htmlRes.Content.ReadAsStringAsync();
        Assert.Contains("EVENTA", html);
        Assert.Contains("АФИША УНИВЕРА", html);
        Assert.Contains("НАПАРНИКОВ", html);
    }

    [Fact]
    public async Task HealthAndBootstrap_ReturnSeededState()
    {
        var healthRes = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, healthRes.StatusCode);

        var bootstrap = await _client.GetFromJsonAsync<BootstrapDto>("/api/bootstrap");
        Assert.NotNull(bootstrap);
        Assert.Equal(6, bootstrap!.Events.Count);
        Assert.Equal(8, bootstrap.TeamRequests.Count);
    }

    [Fact]
    public async Task FullUserFlow_CreateEventToggleGoingPostTeamRequestAndCheckIn()
    {
        // 1. Create event
        var createEventRes = await _client.PostAsJsonAsync("/api/events", new CreateEventRequest(
            "КАМПУС-ХАКАТОН AI",
            EventCategories.Hackathons,
            "СБ, 11:00",
            "Главный корпус, 405",
            "Делаем MVP за день",
            "СНО ПИ",
            true));

        Assert.Equal(HttpStatusCode.Created, createEventRes.StatusCode);
        var createdEvent = await createEventRes.Content.ReadFromJsonAsync<EventDto>();
        Assert.NotNull(createdEvent);
        Assert.Equal(1, createdEvent!.GoingCount);
        Assert.True(createdEvent.IsGoing);

        // 2. Filter events by query
        var searched = await _client.GetFromJsonAsync<List<EventDto>>("/api/events?q=405");
        Assert.Contains(searched!, e => e.Id == createdEvent.Id);

        // 3. Create teammate sticker linked to new event
        var createStickerRes = await _client.PostAsJsonAsync("/api/team-requests", new CreateTeamRequest(
            createdEvent.Id,
            "Мелания, 2 курс ПИ",
            "UX/UI Дизайнер",
            "Нарисую интерфейс и презентацию, ищу бэк и фронт",
            "@melania_design"));

        Assert.Equal(HttpStatusCode.Created, createStickerRes.StatusCode);
        var createdSticker = await createStickerRes.Content.ReadFromJsonAsync<TeamRequestDto>();
        Assert.NotNull(createdSticker);
        Assert.Equal(createdEvent.Id, createdSticker!.EventId);

        // 4. Mark team formed + track Telegram click
        var statusRes = await _client.PatchAsJsonAsync(
            $"/api/team-requests/{createdSticker.Id}/status",
            new UpdateTeamStatusRequest(TeamRequestStatuses.Found));
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);

        var clickRes = await _client.PostAsJsonAsync("/api/analytics/tg-click", new { });
        Assert.Equal(HttpStatusCode.OK, clickRes.StatusCode);

        // 5. Organizer checks in participant
        var checkInRes = await _client.PostAsJsonAsync(
            $"/api/events/{createdEvent.Id}/checkin",
            new CheckInParticipantRequest("integration-student", true));
        Assert.Equal(HttpStatusCode.OK, checkInRes.StatusCode);

        // 6. Unauthorized user cannot delete someone else's event
        using var otherReq = new HttpRequestMessage(HttpMethod.Delete, $"/api/events/{createdEvent.Id}");
        otherReq.Headers.Add("X-Student-Id", "other-user");
        otherReq.Headers.Add("X-Owner-Token", "other-owner");
        var forbiddenRes = await _client.SendAsync(otherReq);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenRes.StatusCode);

        // 7. Export CSV report includes new event
        var csvRes = await _client.GetAsync("/api/organizer/report.csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        var csvBytes = await csvRes.Content.ReadAsByteArrayAsync();
        var csvText = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("КАМПУС-ХАКАТОН AI", csvText);

        // 8. Owner can delete event cleanly
        var deleteRes = await _client.DeleteAsync($"/api/events/{createdEvent.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
    }
}
