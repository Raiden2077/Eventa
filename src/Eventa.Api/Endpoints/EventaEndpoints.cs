using System.Text;
using Eventa.Api.Models;
using Eventa.Api.Storage;

namespace Eventa.Api.Endpoints;

public static class EventaEndpoints
{
    public static void MapEventaApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", async (JsonEventaStore store, CancellationToken ct) =>
        {
            var summary = await store.GetSummaryAsync(ct);
            return Results.Ok(new
            {
                status = "ok",
                eventsCount = summary.TotalEvents,
                activeTeamRequestsCount = summary.ActiveTeamRequestsCount
            });
        });

        api.MapGet("/bootstrap", async (HttpContext ctx, JsonEventaStore store, CancellationToken ct) =>
        {
            var (studentId, ownerToken) = ReadIdentity(ctx);
            var data = await store.GetBootstrapAsync(studentId, ownerToken, ct);
            return Results.Ok(data);
        });

        api.MapGet("/events", async (
            HttpContext ctx,
            JsonEventaStore store,
            string? category,
            bool urgentOnly = false,
            string? q = null,
            CancellationToken ct = default) =>
        {
            var (studentId, ownerToken) = ReadIdentity(ctx);
            var events = await store.GetEventsAsync(studentId, ownerToken, category, urgentOnly, q, ct);
            return Results.Ok(events);
        });

        api.MapPost("/events", async (
            HttpContext ctx,
            CreateEventRequest req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (studentId, ownerToken) = ReadIdentity(ctx);
            var studentLabel = ctx.Request.Headers["X-Student-Label"].FirstOrDefault();
            var studentTg = ctx.Request.Headers["X-Student-Tg"].FirstOrDefault();

            var (ok, created, error) = await store.CreateEventAsync(
                req,
                studentId,
                ownerToken,
                studentLabel,
                studentTg,
                ct);

            if (!ok)
            {
                return Results.BadRequest(new { error });
            }

            return Results.Created($"/api/events/{created!.Id}", created);
        });

        api.MapPatch("/events/{id:long}", async (
            long id,
            HttpContext ctx,
            UpdateEventRequest req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (studentId, ownerToken) = ReadIdentity(ctx);
            var isOrg = IsOrganizerMode(ctx);
            var (found, forbidden, updated, error) = await store.UpdateEventAsync(
                id, req, studentId, ownerToken, isOrg, ct);

            if (!found)
            {
                return Results.NotFound(new { error });
            }

            if (forbidden)
            {
                return Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (error is not null)
            {
                return Results.BadRequest(new { error });
            }

            return Results.Ok(updated);
        });

        api.MapDelete("/events/{id:long}", async (
            long id,
            HttpContext ctx,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (_, ownerToken) = ReadIdentity(ctx);
            var isOrg = IsOrganizerMode(ctx);
            var (found, forbidden) = await store.DeleteEventAsync(id, ownerToken, isOrg, ct);

            if (!found)
            {
                return Results.NotFound(new { error = "Событие не найдено." });
            }

            if (forbidden)
            {
                return Results.Json(new { error = "Удалить движ может только его создатель." }, statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.NoContent();
        });

        api.MapPost("/events/{id:long}/going", async (
            long id,
            HttpContext ctx,
            ToggleGoingRequest? req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (studentId, _) = ReadIdentity(ctx);
            var (found, result) = await store.ToggleGoingAsync(id, studentId, req, ct);
            return found ? Results.Ok(result) : Results.NotFound(new { error = "Событие не найдено." });
        });

        api.MapGet("/events/{id:long}/participants", async (
            long id,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (found, participants) = await store.GetEventParticipantsAsync(id, ct);
            return found ? Results.Ok(participants) : Results.NotFound(new { error = "Событие не найдено." });
        });

        api.MapPost("/events/{id:long}/checkin", async (
            long id,
            CheckInParticipantRequest req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.StudentId))
            {
                return Results.BadRequest(new { error = "Укажи StudentId участника." });
            }

            var (found, updated) = await store.SetParticipantCheckInAsync(id, req.StudentId, req.CheckedIn, ct);
            return found ? Results.Ok(updated) : Results.NotFound(new { error = "Участник в списке этого события не найден." });
        });

        api.MapGet("/team-requests", async (
            HttpContext ctx,
            JsonEventaStore store,
            long? eventId = null,
            string? status = null,
            string? q = null,
            CancellationToken ct = default) =>
        {
            var (_, ownerToken) = ReadIdentity(ctx);
            var list = await store.GetTeamRequestsAsync(ownerToken, eventId, status, q, ct);
            return Results.Ok(list);
        });

        api.MapPost("/team-requests", async (
            HttpContext ctx,
            CreateTeamRequest req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (_, ownerToken) = ReadIdentity(ctx);
            var (ok, created, error) = await store.CreateTeamRequestAsync(req, ownerToken, ct);
            return ok
                ? Results.Created($"/api/team-requests/{created!.Id}", created)
                : Results.BadRequest(new { error });
        });

        api.MapPatch("/team-requests/{id:long}/status", async (
            long id,
            HttpContext ctx,
            UpdateTeamStatusRequest req,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (_, ownerToken) = ReadIdentity(ctx);
            var isOrg = IsOrganizerMode(ctx);
            var (found, forbidden, updated, error) = await store.UpdateTeamRequestStatusAsync(
                id, req.Status, ownerToken, isOrg, ct);

            if (!found)
            {
                return Results.NotFound(new { error });
            }

            if (forbidden)
            {
                return Results.Json(new { error }, statusCode: StatusCodes.Status403Forbidden);
            }

            if (error is not null)
            {
                return Results.BadRequest(new { error });
            }

            return Results.Ok(updated);
        });

        api.MapDelete("/team-requests/{id:long}", async (
            long id,
            HttpContext ctx,
            JsonEventaStore store,
            CancellationToken ct) =>
        {
            var (_, ownerToken) = ReadIdentity(ctx);
            var isOrg = IsOrganizerMode(ctx);
            var (found, forbidden) = await store.DeleteTeamRequestAsync(id, ownerToken, isOrg, ct);

            if (!found)
            {
                return Results.NotFound(new { error = "Анкета не найдена." });
            }

            if (forbidden)
            {
                return Results.Json(new { error = "Удалить анкету может только её автор." }, statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.NoContent();
        });

        api.MapPost("/analytics/tg-click", async (JsonEventaStore store, CancellationToken ct) =>
        {
            var summary = await store.TrackTgClickAsync(ct);
            return Results.Ok(summary);
        });

        api.MapGet("/analytics/summary", async (JsonEventaStore store, CancellationToken ct) =>
        {
            var summary = await store.GetSummaryAsync(ct);
            return Results.Ok(summary);
        });

        api.MapGet("/organizer/report.csv", async (JsonEventaStore store, CancellationToken ct) =>
        {
            var csv = await store.BuildOrganizerCsvReportAsync(ct);
            var preamble = Encoding.UTF8.GetPreamble();
            var payload = Encoding.UTF8.GetBytes(csv);
            var combined = new byte[preamble.Length + payload.Length];
            Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
            Buffer.BlockCopy(payload, 0, combined, preamble.Length, payload.Length);

            return Results.File(combined, "text/csv; charset=utf-8", "eventa-campus-report.csv");
        });
    }

    private static (string StudentId, string OwnerToken) ReadIdentity(HttpContext ctx)
    {
        var studentId = ctx.Request.Headers["X-Student-Id"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(studentId))
        {
            studentId = "anon-" + ctx.Connection.RemoteIpAddress?.ToString();
        }

        var ownerToken = ctx.Request.Headers["X-Owner-Token"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(ownerToken))
        {
            ownerToken = studentId;
        }

        return (studentId, ownerToken);
    }

    private static bool IsOrganizerMode(HttpContext ctx) =>
        string.Equals(ctx.Request.Headers["X-Organizer-Mode"].FirstOrDefault(), "true", StringComparison.OrdinalIgnoreCase);
}
