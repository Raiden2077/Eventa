using System.Text;
using Eventa.Api.Auth;
using Eventa.Api.Contracts;
using Eventa.Api.Data;
using Eventa.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eventa.Api.Endpoints;

public static class EventaEndpoints
{
    public static void MapEventaApi(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", async (EventaService service, CancellationToken ct) =>
        {
            var department = await service.GetDepartmentAsync(ct);
            var summary = await service.GetSummaryAsync(department.Id, ct);
            return Results.Ok(new
            {
                status = "ok",
                eventsCount = summary.TotalEvents,
                activeTeamRequestsCount = summary.ActiveTeamRequests
            });
        });

        api.MapGet("/department", async (EventaService service, CancellationToken ct) =>
            Results.Ok(await service.GetDepartmentAsync(ct)));

        api.MapGet("/bootstrap", async (
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            return Results.Ok(await service.GetBootstrapAsync(viewer, ct));
        });

        api.MapGet("/events", async (
            CurrentUserService current,
            EventaService service,
            string? category,
            bool urgentOnly = false,
            string? q = null,
            bool mine = false,
            CancellationToken ct = default) =>
        {
            var viewer = await current.GetAsync();
            var events = await service.GetEventsAsync(viewer, category, urgentOnly, q, ct, mine);
            return Results.Ok(events);
        });

        api.MapGet("/events/{id:long}", async (
            long id,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            var item = await service.GetEventAsync(id, viewer, ct);
            return item is null
                ? Results.NotFound(new ApiError("Событие не найдено."))
                : Results.Ok(item);
        });

        api.MapPost("/events", async (
            CreateEventRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (ok, created, error) = await service.CreateEventAsync(viewer, request, ct);
            return ok
                ? Results.Created($"/api/events/{created!.Id}", created)
                : Results.BadRequest(new ApiError(error ?? "Не удалось создать событие."));
        });

        api.MapPatch("/events/{id:long}", async (
            long id,
            UpdateEventRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden, updated, error) = await service.UpdateEventAsync(id, viewer, request, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError(error ?? "Событие не найдено."));
            }

            if (forbidden)
            {
                return Results.Json(new ApiError(error ?? "Нет доступа."), statusCode: StatusCodes.Status403Forbidden);
            }

            return error is null
                ? Results.Ok(updated)
                : Results.BadRequest(new ApiError(error));
        });

        api.MapDelete("/events/{id:long}", async (
            long id,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden) = await service.DeleteEventAsync(id, viewer, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError("Событие не найдено."));
            }

            return forbidden
                ? Results.Json(new ApiError("Удалить событие может только его автор или админ."), statusCode: StatusCodes.Status403Forbidden)
                : Results.NoContent();
        });

        api.MapPost("/events/{id:long}/going", async (
            long id,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, result, error) = await service.ToggleGoingAsync(id, viewer, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError(error ?? "Событие не найдено."));
            }

            return error is null
                ? Results.Ok(result)
                : Results.BadRequest(new ApiError(error));
        });

        api.MapGet("/events/{id:long}/participants", async (
            long id,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden, participants) = await service.GetParticipantsAsync(id, viewer, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError("Событие не найдено."));
            }

            return forbidden
                ? Results.Json(new ApiError("Список участников видит только организатор."), statusCode: StatusCodes.Status403Forbidden)
                : Results.Ok(participants);
        });

        api.MapPost("/events/{id:long}/checkin", async (
            long id,
            CheckInParticipantRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden, participant, error) = await service.SetCheckInAsync(
                id, request.UserId, request.CheckedIn, viewer, ct);

            if (!found)
            {
                return Results.NotFound(new ApiError(error ?? "Событие не найдено."));
            }

            if (forbidden)
            {
                return Results.Json(new ApiError(error ?? "Нет доступа."), statusCode: StatusCodes.Status403Forbidden);
            }

            return error is null
                ? Results.Ok(participant)
                : Results.BadRequest(new ApiError(error));
        });

        api.MapGet("/team-requests", async (
            CurrentUserService current,
            EventaService service,
            long? eventId = null,
            string? status = null,
            string? q = null,
            CancellationToken ct = default) =>
        {
            var viewer = await current.GetAsync();
            return Results.Ok(await service.GetTeamRequestsAsync(viewer, eventId, status, q, ct));
        });

        api.MapPost("/team-requests", async (
            CreateTeamRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (ok, created, error) = await service.CreateTeamRequestAsync(viewer, request, ct);
            return ok
                ? Results.Created($"/api/team-requests/{created!.Id}", created)
                : Results.BadRequest(new ApiError(error ?? "Не удалось создать анкету."));
        });

        api.MapPatch("/team-requests/{id:long}/status", async (
            long id,
            UpdateTeamStatusRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden, updated, error) = await service.UpdateTeamRequestStatusAsync(
                id, request.Status, viewer, ct);

            if (!found)
            {
                return Results.NotFound(new ApiError(error ?? "Анкета не найдена."));
            }

            if (forbidden)
            {
                return Results.Json(new ApiError(error ?? "Нет доступа."), statusCode: StatusCodes.Status403Forbidden);
            }

            return error is null
                ? Results.Ok(updated)
                : Results.BadRequest(new ApiError(error));
        });

        api.MapDelete("/team-requests/{id:long}", async (
            long id,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var (found, forbidden) = await service.DeleteTeamRequestAsync(id, viewer, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError("Анкета не найдена."));
            }

            return forbidden
                ? Results.Json(new ApiError("Удалить анкету может только её автор или организатор."), statusCode: StatusCodes.Status403Forbidden)
                : Results.NoContent();
        });

        api.MapPost("/analytics/tg-click", async (EventaService service, CancellationToken ct) =>
        {
            var department = await service.GetDepartmentAsync(ct);
            return Results.Ok(await service.GetSummaryAsync(department.Id, ct));
        });

        api.MapGet("/analytics/summary", async (EventaService service, CancellationToken ct) =>
        {
            var department = await service.GetDepartmentAsync(ct);
            return Results.Ok(await service.GetSummaryAsync(department.Id, ct));
        });

        api.MapGet("/me/events", async (
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            return viewer is null
                ? Results.Unauthorized()
                : Results.Ok(await service.GetMyEventsAsync(viewer, ct));
        });

        api.MapGet("/organizer/events", async (
            int? page,
            int? pageSize,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || (!viewer.IsAdmin && !viewer.IsOrganizer))
            {
                return Results.Json(new ApiError("Раздел доступен организаторам."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (page is null && pageSize is null)
            {
                return Results.Ok(await service.GetEventsAsync(viewer, null, false, null, ct, onlyMine: true));
            }

            var currentPage = page ?? 1;
            var size = pageSize ?? 20;
            if (currentPage < 1)
            {
                return Results.BadRequest(new ApiError("Страница должна быть не меньше 1."));
            }

            if (size is < 10 or > 50)
            {
                return Results.BadRequest(new ApiError("Размер страницы должен быть от 10 до 50."));
            }

            return Results.Ok(await service.GetOrganizerEventsPageAsync(viewer, currentPage, size, ct));
        });

        api.MapGet("/organizer/report.csv", async (
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || (!viewer.IsAdmin && !viewer.IsOrganizer))
            {
                return Results.Json(new ApiError("Отчёт доступен организаторам."), statusCode: StatusCodes.Status403Forbidden);
            }

            var csv = await service.BuildCsvAsync(viewer.User.DepartmentId, ct);
            var preamble = Encoding.UTF8.GetPreamble();
            var combined = new byte[preamble.Length + csv.Length];
            Buffer.BlockCopy(preamble, 0, combined, 0, preamble.Length);
            Buffer.BlockCopy(csv, 0, combined, preamble.Length, csv.Length);
            return Results.File(combined, "text/csv; charset=utf-8", "eventa-campus-report.csv");
        });

        api.MapGet("/admin/users", async (
            int? page,
            int? pageSize,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (page is null && pageSize is null)
            {
                return Results.Ok(await service.GetAdminUsersAsync(viewer.User.DepartmentId, ct));
            }

            var currentPage = page ?? 1;
            var size = pageSize ?? 20;
            if (currentPage < 1)
            {
                return Results.BadRequest(new ApiError("Страница должна быть не меньше 1."));
            }

            if (size is < 10 or > 50)
            {
                return Results.BadRequest(new ApiError("Размер страницы должен быть от 10 до 50."));
            }

            return Results.Ok(await service.GetAdminUsersPageAsync(viewer.User.DepartmentId, currentPage, size, ct));
        });

        api.MapPatch("/admin/users/{id:guid}/role", async (
            Guid id,
            UpdateUserRoleRequest request,
            CurrentUserService current,
            UserManager<AppUser> users,
            EventaDbContext db,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (!EventaRoles.All.Contains(request.Role))
            {
                return Results.BadRequest(new ApiError("Неизвестная роль."));
            }

            var user = await users.FindByIdAsync(id.ToString());
            if (user is null || user.DepartmentId != viewer.User.DepartmentId)
            {
                return Results.NotFound(new ApiError("Пользователь не найден."));
            }

            if (id == viewer.Id)
            {
                return Results.BadRequest(new ApiError("Нельзя менять свою роль."));
            }

            var currentRoles = await users.GetRolesAsync(user);
            if (currentRoles.Contains(EventaRoles.DepartmentAdmin) && request.Role != EventaRoles.DepartmentAdmin)
            {
                var admins = await users.GetUsersInRoleAsync(EventaRoles.DepartmentAdmin);
                if (admins.Count(x => x.DepartmentId == viewer.User.DepartmentId) <= 1)
                {
                    return Results.BadRequest(new ApiError("В кафедре должен остаться хотя бы один админ."));
                }
            }

            if (currentRoles.Count > 0)
            {
                await users.RemoveFromRolesAsync(user, currentRoles);
            }

            await users.AddToRoleAsync(user, request.Role);
            db.AuditLogs.Add(new AuditLog
            {
                DepartmentId = viewer.User.DepartmentId,
                UserId = viewer.Id,
                Action = "user.role",
                EntityType = nameof(AppUser),
                EntityId = user.Id.ToString(),
                Details = request.Role
            });
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { ok = true });
        });

        api.MapPatch("/admin/users/{id:guid}/status", async (
            Guid id,
            UpdateUserStatusRequest request,
            CurrentUserService current,
            UserManager<AppUser> users,
            EventaDbContext db,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            if (id == viewer.Id)
            {
                return Results.BadRequest(new ApiError("Нельзя заблокировать себя."));
            }

            if (!Enum.TryParse<UserStatus>(request.Status, true, out var status) || status == UserStatus.Pending)
            {
                return Results.BadRequest(new ApiError("Неизвестный статус."));
            }

            var user = await users.FindByIdAsync(id.ToString());
            if (user is null || user.DepartmentId != viewer.User.DepartmentId)
            {
                return Results.NotFound(new ApiError("Пользователь не найден."));
            }

            user.Status = status;
            await users.UpdateAsync(user);
            db.AuditLogs.Add(new AuditLog
            {
                DepartmentId = viewer.User.DepartmentId,
                UserId = viewer.Id,
                Action = "user.status",
                EntityType = nameof(AppUser),
                EntityId = user.Id.ToString(),
                Details = status.ToString()
            });
            await db.SaveChangesAsync(ct);

            return Results.Ok(new { ok = true });
        });

        api.MapPatch("/admin/events/{id:long}/moderate", async (
            long id,
            ModerateEventRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            var (found, updated, error) = await service.ModerateEventAsync(id, request.Status, viewer, ct);
            if (!found)
            {
                return Results.NotFound(new ApiError(error ?? "Событие не найдено."));
            }

            return error is null
                ? Results.Ok(updated)
                : Results.BadRequest(new ApiError(error));
        });

        api.MapGet("/admin/department", async (
            CurrentUserService current,
            EventaDbContext db,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            var department = await db.Departments
                .AsNoTracking()
                .Where(x => x.Id == viewer.User.DepartmentId)
                .Select(x => new AdminDepartmentDto(x.Name, x.University, x.InviteCode))
                .FirstAsync(ct);

            return Results.Ok(department);
        });

        api.MapPatch("/admin/department", async (
            DepartmentSettingsRequest request,
            CurrentUserService current,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null || !viewer.IsAdmin)
            {
                return Results.Json(new ApiError("Раздел доступен админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.Ok(await service.UpdateDepartmentAsync(request, viewer, ct));
        });
    }
}
