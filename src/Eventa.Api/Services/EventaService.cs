using System.Globalization;
using System.Text;
using Eventa.Api.Auth;
using Eventa.Api.Contracts;
using Eventa.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Eventa.Api.Services;

public sealed class EventaService(EventaDbContext db)
{
    public async Task<DepartmentDto> GetDepartmentAsync(CancellationToken ct = default)
    {
        var department = await db.Departments.AsNoTracking().FirstAsync(ct);
        return MapDepartment(department);
    }

    public async Task<BootstrapDto> GetBootstrapAsync(UserContext? viewer, CancellationToken ct = default)
    {
        var department = await db.Departments.AsNoTracking().FirstAsync(ct);
        var events = await GetEventsAsync(viewer, null, false, null, ct);
        var teamRequests = await GetTeamRequestsAsync(viewer, null, null, null, ct);
        var summary = await GetSummaryAsync(department.Id, ct);

        return new BootstrapDto(
            MapDepartment(department),
            viewer is null ? null : MapCurrentUser(viewer),
            EventCategories.Values,
            events,
            teamRequests,
            summary);
    }

    public async Task<IReadOnlyList<EventDto>> GetEventsAsync(
        UserContext? viewer,
        string? category,
        bool urgentOnly,
        string? query,
        CancellationToken ct = default,
        bool onlyMine = false)
    {
        var departmentId = await GetDepartmentIdAsync(ct);
        var events = db.Events
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId)
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .AsQueryable();

        if (onlyMine)
        {
            if (viewer is null)
            {
                return Array.Empty<EventDto>();
            }

            events = events.Where(x => x.CreatedByUserId == viewer.Id);
        }

        if (viewer is null)
        {
            events = events.Where(x => x.Status == EventStatus.Published);
        }
        else if (!viewer.IsAdmin)
        {
            events = events.Where(x =>
                x.Status == EventStatus.Published ||
                x.CreatedByUserId == viewer.Id);
        }

        if (!string.IsNullOrWhiteSpace(category) &&
            !string.Equals(category, EventCategories.All, StringComparison.OrdinalIgnoreCase))
        {
            var normalized = EventCategories.Normalize(category);
            events = events.Where(x => x.Category == normalized);
        }

        if (urgentOnly)
        {
            events = events.Where(x => x.NeedTeam || x.TeamRequests.Any(t => t.Status == TeamRequestStatus.Active));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            events = events.Where(x =>
                x.Title.Contains(term) ||
                x.Location.Contains(term) ||
                x.Description.Contains(term) ||
                x.Organizer.Contains(term));
        }

        var result = await events
            .OrderBy(x => x.StartsAt)
            .Take(200)
            .ToListAsync(ct);

        return result.Select(x => MapEvent(x, viewer)).ToList();
    }

    public async Task<PagedResult<EventDto>> GetOrganizerEventsPageAsync(
        UserContext viewer,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var departmentId = await GetDepartmentIdAsync(ct);
        var events = db.Events
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId && x.CreatedByUserId == viewer.Id)
            .AsQueryable();

        if (!viewer.IsAdmin)
        {
            events = events.Where(x =>
                x.Status == EventStatus.Published ||
                x.CreatedByUserId == viewer.Id);
        }

        var total = await events.CountAsync(ct);
        var result = await events
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .OrderBy(x => x.StartsAt)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<EventDto>(
            result.Select(x => MapEvent(x, viewer)).ToList(),
            total,
            page,
            pageSize);
    }

    public async Task<EventDto?> GetEventAsync(long id, UserContext? viewer, CancellationToken ct = default)
    {
        var departmentId = await GetDepartmentIdAsync(ct);
        var item = await db.Events
            .AsNoTracking()
            .Where(x => x.Id == id && x.DepartmentId == departmentId)
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .FirstOrDefaultAsync(ct);

        if (item is null)
        {
            return null;
        }

        if (item.Status != EventStatus.Published &&
            viewer is not null &&
            !viewer.IsAdmin &&
            item.CreatedByUserId != viewer.Id)
        {
            return null;
        }

        if (item.Status != EventStatus.Published && viewer is null)
        {
            return null;
        }

        return MapEvent(item, viewer);
    }

    public async Task<(bool Ok, EventDto? Created, string? Error)> CreateEventAsync(
        UserContext viewer,
        CreateEventRequest request,
        CancellationToken ct = default)
    {
        var title = request.Title.Trim();
        var location = request.Location.Trim();
        var description = request.Description.Trim();
        var organizer = string.IsNullOrWhiteSpace(request.Organizer)
            ? viewer.User.DisplayName
            : request.Organizer.Trim();

        if (title.Length < 3)
        {
            return (false, null, "Название должно быть не короче 3 символов.");
        }

        if (!EventCategories.IsValid(request.Category))
        {
            return (false, null, "Выбери категорию события.");
        }

        if (request.StartsAt <= DateTimeOffset.UtcNow.AddMinutes(-5))
        {
            return (false, null, "Дата события уже прошла.");
        }

        if (location.Length < 2)
        {
            return (false, null, "Укажи место проведения.");
        }

        if (request.Capacity is <= 0)
        {
            return (false, null, "Количество мест должно быть больше нуля.");
        }

        var status = viewer.IsAdmin || viewer.IsOrganizer
            ? EventStatus.Published
            : EventStatus.Pending;

        var item = new Event
        {
            DepartmentId = viewer.User.DepartmentId,
            CreatedByUserId = viewer.Id,
            Title = title,
            Category = EventCategories.Normalize(request.Category),
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Location = location,
            Description = description,
            Organizer = organizer,
            Status = status,
            NeedTeam = request.NeedTeam,
            Capacity = request.Capacity,
            ThemeVariant = Random.Shared.Next(0, 3),
            Tilt = RandomTilt(),
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };

        db.Events.Add(item);
        await db.SaveChangesAsync(ct);

        return (true, await GetEventAsync(item.Id, viewer, ct), null);
    }

    public async Task<(bool Found, bool Forbidden, EventDto? Updated, string? Error)> UpdateEventAsync(
        long id,
        UserContext viewer,
        UpdateEventRequest request,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false, null, "Событие не найдено.");
        }

        if (!viewer.IsAdmin && item.CreatedByUserId != viewer.Id)
        {
            return (true, true, null, "Редактировать событие может только его автор или админ кафедры.");
        }

        if (request.Title is not null)
        {
            if (request.Title.Trim().Length < 3)
            {
                return (true, false, null, "Название должно быть не короче 3 символов.");
            }

            item.Title = request.Title.Trim();
        }

        if (request.Category is not null)
        {
            if (!EventCategories.IsValid(request.Category))
            {
                return (true, false, null, "Выбери категорию события.");
            }

            item.Category = EventCategories.Normalize(request.Category);
        }

        if (request.StartsAt is not null)
        {
            item.StartsAt = request.StartsAt.Value;
        }

        if (request.EndsAt is not null)
        {
            item.EndsAt = request.EndsAt;
        }

        if (request.Location is not null)
        {
            item.Location = request.Location.Trim();
        }

        if (request.Description is not null)
        {
            item.Description = request.Description.Trim();
        }

        if (request.Organizer is not null)
        {
            item.Organizer = request.Organizer.Trim();
        }

        if (request.Capacity is not null)
        {
            if (request.Capacity <= 0)
            {
                return (true, false, null, "Количество мест должно быть больше нуля.");
            }

            item.Capacity = request.Capacity;
        }

        if (request.NeedTeam is not null)
        {
            item.NeedTeam = request.NeedTeam.Value;
        }

        if (!viewer.IsAdmin && !viewer.IsOrganizer && item.Status == EventStatus.Rejected)
        {
            item.Status = EventStatus.Pending;
        }

        item.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);

        return (true, false, await GetEventAsync(id, viewer, ct), null);
    }

    public async Task<(bool Found, bool Forbidden)> DeleteEventAsync(
        long id,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false);
        }

        if (!viewer.IsAdmin && item.CreatedByUserId != viewer.Id)
        {
            return (true, true);
        }

        db.Events.Remove(item);
        await db.SaveChangesAsync(ct);
        return (true, false);
    }

    public async Task<(bool Found, EventDto? Result, string? Error)> ToggleGoingAsync(
        long id,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null || item.Status != EventStatus.Published)
        {
            return (false, null, "Событие не найдено.");
        }

        var registration = item.Registrations.FirstOrDefault(x => x.UserId == viewer.Id);
        if (registration is null)
        {
            var goingCount = item.Registrations.Count(x => x.Status != RegistrationStatus.Cancelled);
            if (item.Capacity is not null && goingCount >= item.Capacity)
            {
                return (true, null, "На это событие больше нет мест.");
            }

            item.Registrations.Add(new EventRegistration
            {
                EventId = item.Id,
                UserId = viewer.Id,
                Status = RegistrationStatus.Going,
                RegisteredAt = DateTimeOffset.UtcNow
            });
        }
        else if (registration.Status == RegistrationStatus.Cancelled)
        {
            registration.Status = RegistrationStatus.Going;
            registration.RegisteredAt = DateTimeOffset.UtcNow;
            registration.CheckedInAt = null;
        }
        else
        {
            registration.Status = RegistrationStatus.Cancelled;
            registration.CheckedInAt = null;
        }

        await db.SaveChangesAsync(ct);
        return (true, await GetEventAsync(id, viewer, ct), null);
    }

    public async Task<(bool Found, bool Forbidden, IReadOnlyList<ParticipantDto>? Participants)> GetParticipantsAsync(
        long id,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false, null);
        }

        if (!viewer.IsAdmin && item.CreatedByUserId != viewer.Id)
        {
            return (true, true, null);
        }

        var participants = await db.EventRegistrations
            .AsNoTracking()
            .Where(x => x.EventId == id && x.Status != RegistrationStatus.Cancelled)
            .Include(x => x.User)
            .OrderBy(x => x.RegisteredAt)
            .Select(x => new ParticipantDto(
                x.UserId,
                x.User.DisplayName,
                x.User.GroupName,
                x.User.TelegramUsername,
                x.Status.ToString(),
                x.RegisteredAt,
                x.CheckedInAt))
            .ToListAsync(ct);

        return (true, false, participants);
    }

    public async Task<(bool Found, bool Forbidden, ParticipantDto? Participant, string? Error)> SetCheckInAsync(
        long id,
        Guid userId,
        bool checkedIn,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false, null, "Событие не найдено.");
        }

        if (!viewer.IsAdmin && item.CreatedByUserId != viewer.Id)
        {
            return (true, true, null, "Отмечать участников может только организатор события.");
        }

        var registration = await db.EventRegistrations
            .Include(x => x.User)
            .FirstOrDefaultAsync(x => x.EventId == id && x.UserId == userId, ct);

        if (registration is null)
        {
            return (true, false, null, "Участник не найден.");
        }

        registration.Status = checkedIn ? RegistrationStatus.CheckedIn : RegistrationStatus.Going;
        registration.CheckedInAt = checkedIn ? DateTimeOffset.UtcNow : null;
        await db.SaveChangesAsync(ct);

        return (true, false, new ParticipantDto(
            registration.UserId,
            registration.User.DisplayName,
            registration.User.GroupName,
            registration.User.TelegramUsername,
            registration.Status.ToString(),
            registration.RegisteredAt,
            registration.CheckedInAt), null);
    }

    public async Task<IReadOnlyList<TeamRequestDto>> GetTeamRequestsAsync(
        UserContext? viewer,
        long? eventId,
        string? status,
        string? query,
        CancellationToken ct = default)
    {
        var departmentId = await GetDepartmentIdAsync(ct);
        var requests = db.TeamRequests
            .AsNoTracking()
            .Where(x => x.Event.DepartmentId == departmentId)
            .Include(x => x.Event)
            .Include(x => x.User)
            .AsQueryable();

        if (eventId is not null)
        {
            requests = requests.Where(x => x.EventId == eventId);
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            Enum.TryParse<TeamRequestStatus>(status, true, out var parsedStatus))
        {
            requests = requests.Where(x => x.Status == parsedStatus);
        }
        else if (viewer is null || (!viewer.IsAdmin && !viewer.IsOrganizer))
        {
            requests = requests.Where(x => x.Status != TeamRequestStatus.Closed);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            requests = requests.Where(x =>
                x.RoleTag.Contains(term) ||
                x.Bio.Contains(term) ||
                x.Telegram.Contains(term) ||
                x.Event.Title.Contains(term));
        }

        var result = await requests
            .OrderByDescending(x => x.CreatedAt)
            .Take(200)
            .ToListAsync(ct);

        return result.Select(x => MapTeamRequest(x, viewer)).ToList();
    }

    public async Task<(bool Ok, TeamRequestDto? Created, string? Error)> CreateTeamRequestAsync(
        UserContext viewer,
        CreateTeamRequest request,
        CancellationToken ct = default)
    {
        var eventItem = await db.Events
            .FirstOrDefaultAsync(x =>
                x.Id == request.EventId &&
                x.DepartmentId == viewer.User.DepartmentId &&
                x.Status == EventStatus.Published, ct);

        if (eventItem is null)
        {
            return (false, null, "Событие не найдено.");
        }

        var roleTag = request.RoleTag.Trim();
        var bio = request.Bio.Trim();
        var telegram = NormalizeTelegram(request.Telegram);

        if (roleTag.Length < 2)
        {
            return (false, null, "Укажи, кого ищешь.");
        }

        if (bio.Length < 10)
        {
            return (false, null, "Расскажи о себе чуть подробнее.");
        }

        if (telegram.Length < 2)
        {
            return (false, null, "Укажи Telegram для связи.");
        }

        var hasActive = await db.TeamRequests.AnyAsync(x =>
            x.EventId == request.EventId &&
            x.UserId == viewer.Id &&
            x.Status == TeamRequestStatus.Active, ct);

        if (hasActive)
        {
            return (false, null, "У тебя уже есть активная анкета на это событие.");
        }

        var item = new TeamRequest
        {
            EventId = request.EventId,
            UserId = viewer.Id,
            RoleTag = roleTag,
            Bio = bio,
            Telegram = telegram,
            Status = TeamRequestStatus.Active,
            ThemeVariant = Random.Shared.Next(0, 3),
            Tilt = RandomTilt(),
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.TeamRequests.Add(item);
        await db.SaveChangesAsync(ct);

        var created = await db.TeamRequests
            .AsNoTracking()
            .Include(x => x.Event)
            .Include(x => x.User)
            .FirstAsync(x => x.Id == item.Id, ct);

        return (true, MapTeamRequest(created, viewer), null);
    }

    public async Task<(bool Found, bool Forbidden, TeamRequestDto? Updated, string? Error)> UpdateTeamRequestStatusAsync(
        long id,
        string status,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.TeamRequests
            .Include(x => x.Event)
            .Include(x => x.User)
            .FirstOrDefaultAsync(x => x.Id == id && x.Event.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false, null, "Анкета не найдена.");
        }

        var canManage = viewer.IsAdmin || item.UserId == viewer.Id || item.Event.CreatedByUserId == viewer.Id;
        if (!canManage)
        {
            return (true, true, null, "Управлять анкетой может только её автор, организатор события или админ.");
        }

        if (!Enum.TryParse<TeamRequestStatus>(status, true, out var parsedStatus))
        {
            return (true, false, null, "Неизвестный статус анкеты.");
        }

        item.Status = parsedStatus;
        await db.SaveChangesAsync(ct);

        return (true, false, MapTeamRequest(item, viewer), null);
    }

    public async Task<(bool Found, bool Forbidden)> DeleteTeamRequestAsync(
        long id,
        UserContext viewer,
        CancellationToken ct = default)
    {
        var item = await db.TeamRequests
            .Include(x => x.Event)
            .FirstOrDefaultAsync(x => x.Id == id && x.Event.DepartmentId == viewer.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, false);
        }

        var canManage = viewer.IsAdmin || item.UserId == viewer.Id || item.Event.CreatedByUserId == viewer.Id;
        if (!canManage)
        {
            return (true, true);
        }

        db.TeamRequests.Remove(item);
        await db.SaveChangesAsync(ct);
        return (true, false);
    }

    public async Task<AnalyticsSummaryDto> GetSummaryAsync(Guid departmentId, CancellationToken ct = default)
    {
        var events = db.Events.AsNoTracking().Where(x => x.DepartmentId == departmentId);
        var registrations = db.EventRegistrations
            .AsNoTracking()
            .Where(x => x.Event.DepartmentId == departmentId);
        var teamRequests = db.TeamRequests
            .AsNoTracking()
            .Where(x => x.Event.DepartmentId == departmentId);

        var categories = await events
            .GroupBy(x => x.Category)
            .Select(x => new CategoryStatDto(x.Key, x.Count()))
            .ToListAsync(ct);

        return new AnalyticsSummaryDto(
            await events.CountAsync(ct),
            await events.CountAsync(x => x.Status == EventStatus.Published, ct),
            await registrations.CountAsync(x => x.Status != RegistrationStatus.Cancelled, ct),
            await registrations.CountAsync(x => x.Status == RegistrationStatus.CheckedIn, ct),
            await teamRequests.CountAsync(x => x.Status == TeamRequestStatus.Active, ct),
            await teamRequests.CountAsync(x => x.Status == TeamRequestStatus.Found, ct),
            await db.Users.CountAsync(x => x.DepartmentId == departmentId && x.Status != UserStatus.Blocked, ct),
            categories);
    }

    public async Task<IReadOnlyList<EventDto>> GetMyEventsAsync(UserContext viewer, CancellationToken ct = default)
    {
        var events = await db.Events
            .AsNoTracking()
            .Where(x => x.DepartmentId == viewer.User.DepartmentId &&
                        x.Registrations.Any(r => r.UserId == viewer.Id && r.Status != RegistrationStatus.Cancelled))
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

        return events.Select(x => MapEvent(x, viewer)).ToList();
    }

    public async Task<IReadOnlyList<AdminUserDto>> GetAdminUsersAsync(Guid departmentId, CancellationToken ct = default)
    {
        var users = await db.Users
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId)
            .OrderBy(x => x.DisplayName)
            .ThenBy(x => x.Id)
            .ToListAsync(ct);

        return await MapAdminUsersAsync(users, departmentId, ct);
    }

    public async Task<PagedResult<AdminUserDto>> GetAdminUsersPageAsync(
        Guid departmentId,
        int page,
        int pageSize,
        CancellationToken ct = default)
    {
        var usersQuery = db.Users
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId);

        var total = await usersQuery.CountAsync(ct);
        var users = await usersQuery
            .OrderBy(x => x.DisplayName)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return new PagedResult<AdminUserDto>(
            await MapAdminUsersAsync(users, departmentId, ct),
            total,
            page,
            pageSize);
    }

    private async Task<IReadOnlyList<AdminUserDto>> MapAdminUsersAsync(
        IReadOnlyList<AppUser> users,
        Guid departmentId,
        CancellationToken ct)
    {
        var userIds = users.Select(x => x.Id).ToArray();
        var roles = await db.UserRoles
            .Where(x => userIds.Contains(x.UserId))
            .Join(db.Roles, x => x.RoleId, x => x.Id, (link, role) => new { link.UserId, role.Name })
            .ToListAsync(ct);

        var eventCounts = await db.Events
            .Where(x => x.DepartmentId == departmentId && userIds.Contains(x.CreatedByUserId))
            .GroupBy(x => x.CreatedByUserId)
            .Select(x => new { UserId = x.Key, Count = x.Count() })
            .ToDictionaryAsync(x => x.UserId, x => x.Count, ct);

        return users.Select(user => new AdminUserDto(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.GroupName,
            user.Course,
            user.TelegramUsername,
            user.Status.ToString(),
            roles.Where(x => x.UserId == user.Id).Select(x => x.Name!).ToArray(),
            eventCounts.GetValueOrDefault(user.Id),
            user.CreatedAt)).ToList();
    }

    public async Task<(bool Found, EventDto? Updated, string? Error)> ModerateEventAsync(
        long id,
        string status,
        UserContext admin,
        CancellationToken ct = default)
    {
        var item = await db.Events
            .Include(x => x.CreatedByUser)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .FirstOrDefaultAsync(x => x.Id == id && x.DepartmentId == admin.User.DepartmentId, ct);

        if (item is null)
        {
            return (false, null, "Событие не найдено.");
        }

        if (!Enum.TryParse<EventStatus>(status, true, out var parsedStatus) ||
            parsedStatus is not (EventStatus.Published or EventStatus.Rejected or EventStatus.Archived))
        {
            return (true, null, "Неизвестный статус события.");
        }

        item.Status = parsedStatus;
        item.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(new AuditLog
        {
            DepartmentId = admin.User.DepartmentId,
            UserId = admin.Id,
            Action = "event.moderate",
            EntityType = nameof(Event),
            EntityId = item.Id.ToString(CultureInfo.InvariantCulture),
            Details = parsedStatus.ToString()
        });

        await db.SaveChangesAsync(ct);
        return (true, MapEvent(item, admin), null);
    }

    public async Task<DepartmentDto> UpdateDepartmentAsync(
        DepartmentSettingsRequest request,
        UserContext admin,
        CancellationToken ct = default)
    {
        var department = await db.Departments.FirstAsync(ct);
        department.Name = request.Name.Trim();
        department.University = request.University.Trim();
        if (!string.IsNullOrWhiteSpace(request.InviteCode))
        {
            department.InviteCode = request.InviteCode.Trim().ToUpperInvariant();
        }

        db.AuditLogs.Add(new AuditLog
        {
            DepartmentId = department.Id,
            UserId = admin.Id,
            Action = "department.update",
            EntityType = nameof(Department),
            EntityId = department.Id.ToString(),
            Details = department.Name
        });

        await db.SaveChangesAsync(ct);
        return MapDepartment(department);
    }

    public async Task<byte[]> BuildCsvAsync(Guid departmentId, CancellationToken ct = default)
    {
        var events = await db.Events
            .AsNoTracking()
            .Where(x => x.DepartmentId == departmentId)
            .Include(x => x.Registrations)
            .Include(x => x.TeamRequests)
            .OrderBy(x => x.StartsAt)
            .ToListAsync(ct);

        var csv = new StringBuilder();
        csv.AppendLine("Событие;Категория;Дата;Место;Статус;Записались;Пришли;Активные анкеты");
        foreach (var item in events)
        {
            var going = item.Registrations.Count(x => x.Status != RegistrationStatus.Cancelled);
            var checkedIn = item.Registrations.Count(x => x.Status == RegistrationStatus.CheckedIn);
            var active = item.TeamRequests.Count(x => x.Status == TeamRequestStatus.Active);
            csv.AppendLine(string.Join(';',
                Escape(item.Title),
                Escape(item.Category),
                item.StartsAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
                Escape(item.Location),
                item.Status.ToString(),
                going.ToString(CultureInfo.InvariantCulture),
                checkedIn.ToString(CultureInfo.InvariantCulture),
                active.ToString(CultureInfo.InvariantCulture)));
        }

        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    public async Task<CurrentUserDto> MapCurrentUserAsync(AppUser user, CancellationToken ct = default)
    {
        var roles = await db.UserRoles
            .Where(x => x.UserId == user.Id)
            .Join(db.Roles, x => x.RoleId, x => x.Id, (_, role) => role.Name!)
            .ToListAsync(ct);

        return new CurrentUserDto(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.GroupName,
            user.Course,
            user.TelegramUsername,
            user.TelegramId is not null,
            user.Status.ToString(),
            roles);
    }

    private async Task<Guid> GetDepartmentIdAsync(CancellationToken ct) =>
        await db.Departments.AsNoTracking().Select(x => x.Id).FirstAsync(ct);

    private static DepartmentDto MapDepartment(Department department) =>
        new(department.Id, department.Name, department.University, department.Slug);

    private static CurrentUserDto MapCurrentUser(UserContext viewer) =>
        new(
            viewer.User.Id,
            viewer.User.Email ?? string.Empty,
            viewer.User.DisplayName,
            viewer.User.GroupName,
            viewer.User.Course,
            viewer.User.TelegramUsername,
            viewer.User.TelegramId is not null,
            viewer.User.Status.ToString(),
            viewer.Roles);

    private static EventDto MapEvent(Event item, UserContext? viewer)
    {
        var going = item.Registrations.Count(x => x.Status != RegistrationStatus.Cancelled);
        var checkedIn = item.Registrations.Count(x => x.Status == RegistrationStatus.CheckedIn);
        var active = item.TeamRequests.Count(x => x.Status == TeamRequestStatus.Active);
        var isMine = viewer is not null && item.CreatedByUserId == viewer.Id;
        var canManage = viewer is not null && (viewer.IsAdmin || isMine);
        var isGoing = viewer is not null && item.Registrations.Any(x =>
            x.UserId == viewer.Id && x.Status != RegistrationStatus.Cancelled);

        return new EventDto(
            item.Id,
            item.Title,
            item.Category,
            item.StartsAt,
            item.EndsAt,
            DateLabel(item.StartsAt),
            item.Location,
            item.Description,
            item.Organizer,
            item.Status.ToString(),
            item.NeedTeam,
            going,
            checkedIn,
            active,
            isGoing,
            isMine,
            canManage,
            canManage,
            item.ThemeVariant,
            item.Tilt,
            item.CreatedByUser.DisplayName,
            item.Capacity);
    }

    private static TeamRequestDto MapTeamRequest(TeamRequest item, UserContext? viewer)
    {
        var isMine = viewer is not null && item.UserId == viewer.Id;
        var canManage = viewer is not null &&
                        (viewer.IsAdmin || isMine || item.Event.CreatedByUserId == viewer.Id);

        return new TeamRequestDto(
            item.Id,
            item.EventId,
            item.Event.Title,
            item.Event.Category,
            item.Event.StartsAt,
            item.UserId,
            item.User.DisplayName,
            item.RoleTag,
            item.Bio,
            item.Telegram,
            item.Status.ToString(),
            isMine,
            canManage,
            item.ThemeVariant,
            item.Tilt,
            item.CreatedAt);
    }

    private static string DateLabel(DateTimeOffset startsAt)
    {
        var local = startsAt.ToLocalTime();
        var today = DateTimeOffset.Now.Date;
        var day = local.Date == today
            ? "Сегодня"
            : local.Date == today.AddDays(1)
                ? "Завтра"
                : local.ToString("dd.MM", CultureInfo.InvariantCulture);
        return $"{day} · {local:HH:mm}";
    }

    private static string NormalizeTelegram(string value)
    {
        var trimmed = value.Trim().TrimStart('@');
        return trimmed.Length == 0 ? string.Empty : "@" + trimmed;
    }

    private static string RandomTilt() =>
        new[] { "-1deg", "1deg", "-0.5deg", "0.5deg" }[Random.Shared.Next(0, 4)];

    private static string Escape(string value) =>
        value.Contains(';') || value.Contains('"') || value.Contains('\n')
            ? $"\"{value.Replace("\"", "\"\"")}\""
            : value;
}
