using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Eventa.Api.Contracts;
using Eventa.Api.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Eventa.Tests;

public sealed class EventaApiIntegrationTests : IAsyncLifetime
{
    private string _tempDir = string.Empty;
    private WebApplication? _app;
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
        _client = CreateClient(addresses.First());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        if (_app is not null)
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();

        if (!Directory.Exists(_tempDir))
        {
            return;
        }

        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
                return;
            }
            catch (IOException) when (attempt < 4)
            {
                await Task.Delay(100);
            }
        }
    }

    [Fact]
    public async Task FrontendStaticAssets_AreServedSuccessfully()
    {
        var htmlRes = await _client.GetAsync("/");
        var cssRes = await _client.GetAsync("/styles.css");
        var jsRes = await _client.GetAsync("/app.js");
        var loginRes = await _client.GetAsync("/login.html");
        var cabinetRes = await _client.GetAsync("/cabinet.html");
        var apiJsRes = await _client.GetAsync("/api.js");
        var cabinetJsRes = await _client.GetAsync("/cabinet.js");

        Assert.Equal(HttpStatusCode.OK, htmlRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cssRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, jsRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, loginRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cabinetRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, apiJsRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, cabinetJsRes.StatusCode);

        var html = await htmlRes.Content.ReadAsStringAsync();
        Assert.Contains("EVENTA", html);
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
        Assert.Null(bootstrap.CurrentUser);
    }

    [Fact]
    public async Task FullUserFlow_LoginCreateEventJoinTeamAndCheckIn()
    {
        await LoginAsync(EventaSeed.DefaultOrganizerEmail, EventaSeed.DefaultOrganizerPassword);
        var organizerCsrf = await GetCsrfAsync();

        var createEventRes = await SendJsonAsync(
            HttpMethod.Post,
            "/api/events",
            new CreateEventRequest(
                "КАМПУС-ХАКАТОН AI",
                EventCategories.Hackathons,
                DateTimeOffset.Now.AddDays(10),
                null,
                "Главный корпус, 405",
                "Делаем MVP за день",
                "СНО ПИ",
                50,
                true),
            organizerCsrf);

        Assert.Equal(HttpStatusCode.Created, createEventRes.StatusCode);
        var createdEvent = await createEventRes.Content.ReadFromJsonAsync<EventDto>();
        Assert.NotNull(createdEvent);
        Assert.Equal("Published", createdEvent!.Status);
        Assert.Equal(0, createdEvent.GoingCount);

        var searched = await _client.GetFromJsonAsync<List<EventDto>>("/api/events?q=405");
        Assert.Contains(searched!, e => e.Id == createdEvent.Id);

        var createStickerRes = await SendJsonAsync(
            HttpMethod.Post,
            "/api/team-requests",
            new CreateTeamRequest(
                createdEvent.Id,
                "UX/UI Дизайнер",
                "Нарисую интерфейс и презентацию, ищу бэк и фронт",
                "@melania_design"),
            organizerCsrf);

        Assert.Equal(HttpStatusCode.Created, createStickerRes.StatusCode);
        var createdSticker = await createStickerRes.Content.ReadFromJsonAsync<TeamRequestDto>();
        Assert.NotNull(createdSticker);
        Assert.Equal(createdEvent.Id, createdSticker!.EventId);

        var statusRes = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/team-requests/{createdSticker.Id}/status",
            new UpdateTeamStatusRequest("Found"),
            organizerCsrf);
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);

        using var studentClient = CreateClient(_client.BaseAddress!.ToString());
        var studentCsrf = await LoginAsync(studentClient, EventaSeed.DefaultStudentEmail, EventaSeed.DefaultStudentPassword);
        var student = await studentClient.GetFromJsonAsync<CurrentUserDto>("/api/auth/me");
        Assert.NotNull(student);

        var goingRes = await SendJsonAsync(
            HttpMethod.Post,
            $"/api/events/{createdEvent.Id}/going",
            new { },
            studentCsrf,
            studentClient);
        Assert.Equal(HttpStatusCode.OK, goingRes.StatusCode);
        var joined = await goingRes.Content.ReadFromJsonAsync<EventDto>();
        Assert.NotNull(joined);
        Assert.True(joined!.IsGoing);
        Assert.Equal(1, joined.GoingCount);

        var checkInRes = await SendJsonAsync(
            HttpMethod.Post,
            $"/api/events/{createdEvent.Id}/checkin",
            new CheckInParticipantRequest(student.Id, true),
            organizerCsrf);
        Assert.Equal(HttpStatusCode.OK, checkInRes.StatusCode);

        var participants = await _client.GetFromJsonAsync<List<ParticipantDto>>(
            $"/api/events/{createdEvent.Id}/participants");
        Assert.NotNull(participants);
        Assert.Contains(participants!, p => p.UserId == student.Id && p.Status == "CheckedIn");

        var forbiddenDelete = await SendJsonAsync(
            HttpMethod.Delete,
            $"/api/events/{createdEvent.Id}",
            null,
            studentCsrf,
            studentClient);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenDelete.StatusCode);

        var csvRes = await _client.GetAsync("/api/organizer/report.csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        var csvBytes = await csvRes.Content.ReadAsByteArrayAsync();
        var csvText = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("КАМПУС-ХАКАТОН AI", csvText);

        var deleteRes = await SendJsonAsync(
            HttpMethod.Delete,
            $"/api/events/{createdEvent.Id}",
            null,
            organizerCsrf);
        Assert.Equal(HttpStatusCode.NoContent, deleteRes.StatusCode);
    }

    [Fact]
    public async Task Registration_WithInviteSignsInAsStudent()
    {
        var email = $"new-{Guid.NewGuid():N}@eventa.local";
        var register = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(
                email,
                "Test12345",
                "Новый Студент",
                "ПИ-11",
                1,
                "EVENTA2026"));

        Assert.Equal(HttpStatusCode.OK, register.StatusCode);
        var user = await register.Content.ReadFromJsonAsync<CurrentUserDto>();
        Assert.NotNull(user);
        Assert.Contains(EventaRoles.Student, user!.Roles);

        var me = await _client.GetFromJsonAsync<CurrentUserDto>("/api/auth/me");
        Assert.NotNull(me);
        Assert.Equal(email, me!.Email);
    }

    [Fact]
    public async Task Admin_CanReadAndUpdateDepartmentSettings()
    {
        await LoginAsync(EventaSeed.DefaultAdminEmail, EventaSeed.DefaultAdminPassword);
        var csrf = await GetCsrfAsync();

        var before = await _client.GetFromJsonAsync<AdminDepartmentDto>("/api/admin/department");
        Assert.NotNull(before);
        Assert.False(string.IsNullOrWhiteSpace(before!.InviteCode));

        var update = await SendJsonAsync(
            HttpMethod.Patch,
            "/api/admin/department",
            new DepartmentSettingsRequest("Кафедра ИТ", "БГТУ «ВОЕНМЕХ»", null),
            csrf);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var after = await _client.GetFromJsonAsync<AdminDepartmentDto>("/api/admin/department");
        Assert.NotNull(after);
        Assert.Equal("Кафедра ИТ", after!.Name);
        Assert.Equal(before.InviteCode, after.InviteCode);
    }

    [Fact]
    public async Task Mutations_RequireAuthenticationAndCsrf()
    {
        var anonymous = await _client.PostAsJsonAsync(
            "/api/events",
            new CreateEventRequest(
                "БЕЗ ВХОДА",
                EventCategories.Hackathons,
                DateTimeOffset.Now.AddDays(3),
                null,
                "Корпус",
                "Проверка доступа",
                "Тест",
                null,
                false));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        await LoginAsync(EventaSeed.DefaultOrganizerEmail, EventaSeed.DefaultOrganizerPassword);

        var withoutCsrf = await _client.PostAsJsonAsync(
            "/api/events",
            new CreateEventRequest(
                "БЕЗ CSRF",
                EventCategories.Hackathons,
                DateTimeOffset.Now.AddDays(3),
                null,
                "Корпус",
                "Проверка CSRF",
                "Тест",
                null,
                false));
        Assert.Equal(HttpStatusCode.BadRequest, withoutCsrf.StatusCode);
    }

    [Fact]
    public async Task Admin_CanModerateEventAndManageRoles()
    {
        await LoginAsync(EventaSeed.DefaultAdminEmail, EventaSeed.DefaultAdminPassword);
        var adminCsrf = await GetCsrfAsync();

        using var studentClient = CreateClient(_client.BaseAddress!.ToString());
        var studentCsrf = await LoginAsync(studentClient, EventaSeed.DefaultStudentEmail, EventaSeed.DefaultStudentPassword);
        var student = await studentClient.GetFromJsonAsync<CurrentUserDto>("/api/auth/me");
        Assert.NotNull(student);

        var createRes = await SendJsonAsync(
            HttpMethod.Post,
            "/api/events",
            new CreateEventRequest(
                "СТУДЕНЧЕСКАЯ ИНИЦИАТИВА",
                EventCategories.Lectures,
                DateTimeOffset.Now.AddDays(5),
                null,
                "Ауд. 101",
                "Событие на модерацию",
                "Студент",
                null,
                false),
            studentCsrf,
            studentClient);

        Assert.Equal(HttpStatusCode.Created, createRes.StatusCode);
        var pending = await createRes.Content.ReadFromJsonAsync<EventDto>();
        Assert.NotNull(pending);
        Assert.Equal("Pending", pending!.Status);

        var moderateRes = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/admin/events/{pending.Id}/moderate",
            new ModerateEventRequest("Published"),
            adminCsrf);
        Assert.Equal(HttpStatusCode.OK, moderateRes.StatusCode);

        var users = await _client.GetFromJsonAsync<List<AdminUserDto>>("/api/admin/users");
        Assert.NotNull(users);
        Assert.Contains(users!, u => u.Id == student.Id && u.Roles.Contains(EventaRoles.Student));

        var roleRes = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/admin/users/{student.Id}/role",
            new UpdateUserRoleRequest(EventaRoles.Organizer),
            adminCsrf);
        Assert.Equal(HttpStatusCode.OK, roleRes.StatusCode);

        var statusRes = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/admin/users/{student.Id}/status",
            new UpdateUserStatusRequest("Blocked"),
            adminCsrf);
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);

        using var blockedClient = CreateClient(_client.BaseAddress!.ToString());
        var blockedLogin = await blockedClient.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(EventaSeed.DefaultStudentEmail, EventaSeed.DefaultStudentPassword));
        Assert.Equal(HttpStatusCode.Forbidden, blockedLogin.StatusCode);
    }

    private HttpClient CreateClient(string baseUrl)
    {
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            UseCookies = true,
            CookieContainer = new CookieContainer()
        };

        return new HttpClient(handler)
        {
            BaseAddress = new Uri(baseUrl)
        };
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, password, true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await GetCsrfAsync();
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, password, true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        return csrf.GetProperty("token").GetString()!;
    }

    private async Task<string> GetCsrfAsync()
    {
        var csrf = await _client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        return csrf.GetProperty("token").GetString()!;
    }

    private static async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string url,
        object? body,
        string csrf,
        HttpClient? client = null)
    {
        var target = client ?? throw new InvalidOperationException("Client is required.");
        return await SendJsonCoreAsync(target, method, url, body, csrf);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(
        HttpMethod method,
        string url,
        object? body,
        string csrf)
    {
        return await SendJsonCoreAsync(_client, method, url, body, csrf);
    }

    private static async Task<HttpResponseMessage> SendJsonCoreAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string csrf)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        request.Headers.Add("X-CSRF-TOKEN", csrf);
        return await client.SendAsync(request);
    }
}
