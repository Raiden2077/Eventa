using System.Text;
using System.Text.Json;
using Eventa.Api.Models;

namespace Eventa.Api.Storage;

public sealed class JsonEventaStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _filePath;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private EventaDatabase? _cache;

    public JsonEventaStore(string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        _filePath = Path.Combine(dataDirectory, "eventa-store.json");
    }

    public async Task<BootstrapDto> GetBootstrapAsync(string? studentId, string? ownerToken, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            return new BootstrapDto(
                EventCategories.AllFilterable,
                ProjectEvents(db, studentId, ownerToken, null, false, null),
                ProjectTeamRequests(db, ownerToken, null, null, null),
                BuildSummary(db));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<EventDto>> GetEventsAsync(
        string? studentId,
        string? ownerToken,
        string? category,
        bool urgentOnly,
        string? query,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            return ProjectEvents(db, studentId, ownerToken, category, urgentOnly, query);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, EventDto? Event, string? Error)> CreateEventAsync(
        CreateEventRequest req,
        string studentId,
        string ownerToken,
        string? studentLabel,
        string? studentTelegram,
        CancellationToken ct = default)
    {
        var title = InputNormalizer.TrimToMax(req.Title, 110).ToUpperInvariant();
        var dateLabel = InputNormalizer.TrimToMax(req.DateLabel, 50).ToUpperInvariant();
        var location = InputNormalizer.TrimToMax(req.Location, 100);
        var description = InputNormalizer.TrimToMax(req.Description, 220);
        var organizer = InputNormalizer.TrimToMax(req.Organizer, 60);

        if (title.Length < 3)
        {
            return (false, null, "Название движа должно быть не короче 3 символов.");
        }

        if (!EventCategories.IsValid(req.Category))
        {
            return (false, null, "Выбери одну из доступных категорий афиши.");
        }

        if (dateLabel.Length < 2)
        {
            return (false, null, "Укажи дату и время (например: ПТ, 20:00).");
        }

        if (location.Length < 2)
        {
            return (false, null, "Укажи корпус или локацию мероприятия.");
        }

        var category = EventCategories.Normalize(req.Category!);

        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var id = db.NextEventId++;
            var idx = db.Events.Count;

            var newEvent = new CampusEvent
            {
                Id = id,
                Title = title,
                Category = category,
                DateLabel = dateLabel,
                Location = location,
                Description = description,
                Organizer = string.IsNullOrWhiteSpace(organizer) ? "Студенческая инициатива" : organizer,
                BaseGoingCount = 0,
                UrgentTeam = req.UrgentTeam,
                ThemeVariant = idx % 3,
                Tilt = idx % 2 == 0 ? "-1deg" : "1deg",
                OwnerToken = ownerToken,
                CreatedAt = DateTimeOffset.UtcNow
            };

            db.Events.Insert(0, newEvent);

            // Creator automatically goes in the event list.
            if (!string.IsNullOrWhiteSpace(studentId))
            {
                db.Participations.Add(new EventParticipation
                {
                    EventId = id,
                    StudentId = studentId,
                    StudentLabel = InputNormalizer.TrimToMax(studentLabel, 60),
                    Telegram = studentTelegram ?? string.Empty,
                    CheckedIn = false,
                    JoinedAt = DateTimeOffset.UtcNow
                });
            }

            await SaveUnsafeAsync(db, ct);
            var dto = ProjectSingleEvent(db, newEvent, studentId, ownerToken);
            return (true, dto, null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, bool Forbidden, EventDto? Event, string? Error)> UpdateEventAsync(
        long eventId,
        UpdateEventRequest req,
        string studentId,
        string ownerToken,
        bool isOrganizerMode,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var ev = db.Events.FirstOrDefault(e => e.Id == eventId);
            if (ev is null)
            {
                return (false, false, null, "Событие не найдено.");
            }

            if (!isOrganizerMode && !string.Equals(ev.OwnerToken, ownerToken, StringComparison.Ordinal))
            {
                return (true, true, null, "Редактировать движ может только его автор.");
            }

            if (req.UrgentTeam.HasValue)
            {
                ev.UrgentTeam = req.UrgentTeam.Value;
            }

            if (!string.IsNullOrWhiteSpace(req.Title))
            {
                var nextTitle = InputNormalizer.TrimToMax(req.Title, 110).ToUpperInvariant();
                if (nextTitle.Length < 3)
                {
                    return (true, false, null, "Название должно быть не короче 3 символов.");
                }
                ev.Title = nextTitle;
            }

            if (!string.IsNullOrWhiteSpace(req.DateLabel))
            {
                ev.DateLabel = InputNormalizer.TrimToMax(req.DateLabel, 50).ToUpperInvariant();
            }

            if (!string.IsNullOrWhiteSpace(req.Location))
            {
                ev.Location = InputNormalizer.TrimToMax(req.Location, 100);
            }

            if (req.Description is not null)
            {
                ev.Description = InputNormalizer.TrimToMax(req.Description, 220);
            }

            if (req.Organizer is not null)
            {
                ev.Organizer = InputNormalizer.TrimToMax(req.Organizer, 60);
            }

            await SaveUnsafeAsync(db, ct);
            return (true, false, ProjectSingleEvent(db, ev, studentId, ownerToken), null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, bool Forbidden)> DeleteEventAsync(
        long eventId,
        string ownerToken,
        bool isOrganizerMode,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var ev = db.Events.FirstOrDefault(e => e.Id == eventId);
            if (ev is null)
            {
                return (false, false);
            }

            if (!isOrganizerMode && !string.Equals(ev.OwnerToken, ownerToken, StringComparison.Ordinal))
            {
                return (true, true);
            }

            db.Events.Remove(ev);
            db.Participations.RemoveAll(p => p.EventId == eventId);
            db.TeamRequests.RemoveAll(r => r.EventId == eventId);
            await SaveUnsafeAsync(db, ct);
            return (true, false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, ToggleGoingResultDto? Result)> ToggleGoingAsync(
        long eventId,
        string studentId,
        ToggleGoingRequest? req,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var ev = db.Events.FirstOrDefault(e => e.Id == eventId);
            if (ev is null)
            {
                return (false, null);
            }

            var existing = db.Participations.FirstOrDefault(p =>
                p.EventId == eventId &&
                string.Equals(p.StudentId, studentId, StringComparison.Ordinal));

            bool isGoing;
            if (existing is not null)
            {
                db.Participations.Remove(existing);
                isGoing = false;
            }
            else
            {
                var normalizedTg = string.Empty;
                if (!string.IsNullOrWhiteSpace(req?.Telegram))
                {
                    var tgCheck = InputNormalizer.TryNormalizeTelegram(req.Telegram);
                    if (tgCheck.Ok)
                    {
                        normalizedTg = tgCheck.Normalized;
                    }
                }

                db.Participations.Add(new EventParticipation
                {
                    EventId = eventId,
                    StudentId = studentId,
                    StudentLabel = InputNormalizer.TrimToMax(req?.StudentLabel, 60),
                    Telegram = normalizedTg,
                    CheckedIn = false,
                    JoinedAt = DateTimeOffset.UtcNow
                });
                isGoing = true;
            }

            await SaveUnsafeAsync(db, ct);
            var trackedCount = db.Participations.Count(p => p.EventId == eventId);
            return (true, new ToggleGoingResultDto(
                eventId,
                isGoing,
                ev.BaseGoingCount + trackedCount,
                BuildSummary(db)));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, IReadOnlyList<ParticipantDto> Participants)> GetEventParticipantsAsync(
        long eventId,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            if (db.Events.All(e => e.Id != eventId))
            {
                return (false, []);
            }

            var list = db.Participations
                .Where(p => p.EventId == eventId)
                .OrderByDescending(p => p.JoinedAt)
                .Select(p => new ParticipantDto(
                    p.StudentId,
                    string.IsNullOrWhiteSpace(p.StudentLabel) ? "Студент кампуса" : p.StudentLabel,
                    p.Telegram,
                    p.CheckedIn,
                    p.JoinedAt))
                .ToList();

            return (true, list);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, ParticipantDto? Participant)> SetParticipantCheckInAsync(
        long eventId,
        string studentId,
        bool checkedIn,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var participant = db.Participations.FirstOrDefault(p =>
                p.EventId == eventId &&
                string.Equals(p.StudentId, studentId, StringComparison.Ordinal));

            if (participant is null)
            {
                return (false, null);
            }

            participant.CheckedIn = checkedIn;
            await SaveUnsafeAsync(db, ct);
            return (true, new ParticipantDto(
                participant.StudentId,
                string.IsNullOrWhiteSpace(participant.StudentLabel) ? "Студент кампуса" : participant.StudentLabel,
                participant.Telegram,
                participant.CheckedIn,
                participant.JoinedAt));
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<TeamRequestDto>> GetTeamRequestsAsync(
        string? ownerToken,
        long? eventId,
        string? status,
        string? query,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            return ProjectTeamRequests(db, ownerToken, eventId, status, query);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Ok, TeamRequestDto? Request, string? Error)> CreateTeamRequestAsync(
        CreateTeamRequest req,
        string ownerToken,
        CancellationToken ct = default)
    {
        var author = InputNormalizer.TrimToMax(req.Author, 60);
        var roleTag = InputNormalizer.TrimToMax(req.RoleTag, 45);
        var bio = InputNormalizer.TrimToMax(req.Bio, 240);

        if (author.Length < 2)
        {
            return (false, null, "Представься (например: Саня, 2 курс ИВТ).");
        }

        if (roleTag.Length < 2)
        {
            return (false, null, "Укажи тег роли или кого ищешь в команду.");
        }

        if (bio.Length < 4)
        {
            return (false, null, "Напиши пару слов о себе или о задаче — без душноты.");
        }

        var tgCheck = InputNormalizer.TryNormalizeTelegram(req.Telegram);
        if (!tgCheck.Ok)
        {
            return (false, null, tgCheck.Error);
        }

        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var targetEvent = db.Events.FirstOrDefault(e => e.Id == req.EventId);
            if (targetEvent is null)
            {
                return (false, null, "Выбранное мероприятие не найдено.");
            }

            var id = db.NextRequestId++;
            var idx = db.TeamRequests.Count;

            var sticker = new TeamRequest
            {
                Id = id,
                EventId = req.EventId,
                Author = author,
                RoleTag = roleTag,
                Bio = bio,
                Telegram = tgCheck.Normalized,
                Status = TeamRequestStatuses.Active,
                ThemeVariant = idx % 3,
                Tilt = idx % 2 == 0 ? "-1deg" : "1deg",
                OwnerToken = ownerToken,
                CreatedAt = DateTimeOffset.UtcNow
            };

            db.TeamRequests.Insert(0, sticker);
            await SaveUnsafeAsync(db, ct);

            return (true, new TeamRequestDto(
                sticker.Id,
                sticker.EventId,
                targetEvent.Title,
                targetEvent.Category,
                sticker.Author,
                sticker.RoleTag,
                sticker.Bio,
                sticker.Telegram,
                sticker.Status,
                true,
                sticker.ThemeVariant,
                sticker.Tilt,
                sticker.CreatedAt), null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, bool Forbidden, TeamRequestDto? Request, string? Error)> UpdateTeamRequestStatusAsync(
        long requestId,
        string? status,
        string ownerToken,
        bool isOrganizerMode,
        CancellationToken ct = default)
    {
        if (!TeamRequestStatuses.IsValid(status))
        {
            return (true, false, null, "Допустимые статусы анкеты: active или found.");
        }

        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var req = db.TeamRequests.FirstOrDefault(r => r.Id == requestId);
            if (req is null)
            {
                return (false, false, null, "Анкета не найдена.");
            }

            if (!isOrganizerMode && !string.Equals(req.OwnerToken, ownerToken, StringComparison.Ordinal))
            {
                return (true, true, null, "Менять статус стикера может только его автор.");
            }

            req.Status = TeamRequestStatuses.Normalize(status!);
            await SaveUnsafeAsync(db, ct);

            var ev = db.Events.FirstOrDefault(e => e.Id == req.EventId);
            return (true, false, new TeamRequestDto(
                req.Id,
                req.EventId,
                ev?.Title ?? "ДВИЖ КАМПУСА",
                ev?.Category ?? EventCategories.Hackathons,
                req.Author,
                req.RoleTag,
                req.Bio,
                req.Telegram,
                req.Status,
                string.Equals(req.OwnerToken, ownerToken, StringComparison.Ordinal),
                req.ThemeVariant,
                req.Tilt,
                req.CreatedAt), null);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<(bool Found, bool Forbidden)> DeleteTeamRequestAsync(
        long requestId,
        string ownerToken,
        bool isOrganizerMode,
        CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var req = db.TeamRequests.FirstOrDefault(r => r.Id == requestId);
            if (req is null)
            {
                return (false, false);
            }

            if (!isOrganizerMode && !string.Equals(req.OwnerToken, ownerToken, StringComparison.Ordinal))
            {
                return (true, true);
            }

            db.TeamRequests.Remove(req);
            await SaveUnsafeAsync(db, ct);
            return (true, false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AnalyticsSummaryDto> TrackTgClickAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            db.Analytics.TgClicks++;
            await SaveUnsafeAsync(db, ct);
            return BuildSummary(db);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AnalyticsSummaryDto> GetSummaryAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            return BuildSummary(db);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> BuildOrganizerCsvReportAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = await LoadUnsafeAsync(ct);
            var sb = new StringBuilder();
            sb.AppendLine("ID;Мероприятие;Категория;Дата;Локация;Организатор;Всего идут;Отметки в приложении;Подтверждено чекином;Активных анкет тимы;Собрано команд");

            foreach (var ev in db.Events)
            {
                var tracked = db.Participations.Count(p => p.EventId == ev.Id);
                var checkedIn = db.Participations.Count(p => p.EventId == ev.Id && p.CheckedIn);
                var activeTeams = db.TeamRequests.Count(r => r.EventId == ev.Id && r.Status == TeamRequestStatuses.Active);
                var formedTeams = db.TeamRequests.Count(r => r.EventId == ev.Id && r.Status == TeamRequestStatuses.Found);
                var totalGoing = ev.BaseGoingCount + tracked;

                sb.AppendLine(string.Join(";",
                    ev.Id,
                    CsvEscape(ev.Title),
                    CsvEscape(ev.Category),
                    CsvEscape(ev.DateLabel),
                    CsvEscape(ev.Location),
                    CsvEscape(ev.Organizer),
                    totalGoing,
                    tracked,
                    checkedIn,
                    activeTeams,
                    formedTeams));
            }

            return sb.ToString();
        }
        finally
        {
            _gate.Release();
        }
    }

    private static string CsvEscape(string? val)
    {
        var text = val ?? string.Empty;
        if (text.Contains(';') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
        {
            return $"\"{text.Replace("\"", "\"\"")}\"";
        }
        return text;
    }

    private static IReadOnlyList<EventDto> ProjectEvents(
        EventaDatabase db,
        string? studentId,
        string? ownerToken,
        string? category,
        bool urgentOnly,
        string? query)
    {
        var q = query?.Trim();
        var hasCategoryFilter = !string.IsNullOrWhiteSpace(category) &&
                                !string.Equals(category.Trim(), EventCategories.All, StringComparison.OrdinalIgnoreCase);

        var results = new List<EventDto>();
        foreach (var ev in db.Events)
        {
            if (hasCategoryFilter && !string.Equals(ev.Category, category!.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var dto = ProjectSingleEvent(db, ev, studentId, ownerToken);

            if (urgentOnly && !dto.HasTeamCall)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(q))
            {
                var matchedRole = db.TeamRequests.Any(r =>
                    r.EventId == ev.Id &&
                    r.Status == TeamRequestStatuses.Active &&
                    (r.RoleTag.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                     r.Bio.Contains(q, StringComparison.OrdinalIgnoreCase)));

                var matches = ev.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              ev.Location.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              ev.Category.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              ev.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              ev.Organizer.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              matchedRole;

                if (!matches)
                {
                    continue;
                }
            }

            results.Add(dto);
        }

        return results;
    }

    private static EventDto ProjectSingleEvent(
        EventaDatabase db,
        CampusEvent ev,
        string? studentId,
        string? ownerToken)
    {
        var participations = db.Participations.Where(p => p.EventId == ev.Id).ToList();
        var activeTeamCount = db.TeamRequests.Count(r => r.EventId == ev.Id && r.Status == TeamRequestStatuses.Active);
        var isGoing = !string.IsNullOrWhiteSpace(studentId) &&
                      participations.Any(p => string.Equals(p.StudentId, studentId, StringComparison.Ordinal));
        var isMine = !string.IsNullOrWhiteSpace(ownerToken) &&
                     string.Equals(ev.OwnerToken, ownerToken, StringComparison.Ordinal);

        return new EventDto(
            ev.Id,
            ev.Title,
            ev.Category,
            ev.DateLabel,
            ev.Location,
            ev.Description,
            ev.Organizer,
            ev.BaseGoingCount + participations.Count,
            participations.Count,
            participations.Count(p => p.CheckedIn),
            activeTeamCount,
            ev.UrgentTeam,
            ev.UrgentTeam || activeTeamCount > 0,
            isGoing,
            isMine,
            ev.ThemeVariant,
            ev.Tilt,
            ev.CreatedAt);
    }

    private static IReadOnlyList<TeamRequestDto> ProjectTeamRequests(
        EventaDatabase db,
        string? ownerToken,
        long? eventId,
        string? status,
        string? query)
    {
        var eventMap = db.Events.ToDictionary(e => e.Id, e => e);
        var q = query?.Trim();
        var filterByStatus = !string.IsNullOrWhiteSpace(status) &&
                             !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase);

        var results = new List<TeamRequestDto>();
        foreach (var req in db.TeamRequests)
        {
            if (eventId.HasValue && req.EventId != eventId.Value)
            {
                continue;
            }

            if (filterByStatus && !string.Equals(req.Status, status, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            eventMap.TryGetValue(req.EventId, out var ev);
            var eventTitle = ev?.Title ?? "ДВИЖ КАМПУСА";
            var eventCategory = ev?.Category ?? EventCategories.Hackathons;

            if (!string.IsNullOrEmpty(q))
            {
                var matches = req.Author.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              req.RoleTag.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              req.Bio.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              req.Telegram.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              eventTitle.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!matches)
                {
                    continue;
                }
            }

            var isMine = !string.IsNullOrWhiteSpace(ownerToken) &&
                         string.Equals(req.OwnerToken, ownerToken, StringComparison.Ordinal);

            results.Add(new TeamRequestDto(
                req.Id,
                req.EventId,
                eventTitle,
                eventCategory,
                req.Author,
                req.RoleTag,
                req.Bio,
                req.Telegram,
                req.Status,
                isMine,
                req.ThemeVariant,
                req.Tilt,
                req.CreatedAt));
        }

        return results;
    }

    private static AnalyticsSummaryDto BuildSummary(EventaDatabase db)
    {
        var categoryStats = EventCategories.AllEditable.Select(cat =>
        {
            var catEvents = db.Events.Where(e => e.Category == cat).ToList();
            var catEventIds = catEvents.Select(e => e.Id).ToHashSet();
            var going = catEvents.Sum(e => e.BaseGoingCount) +
                        db.Participations.Count(p => catEventIds.Contains(p.EventId));
            var activeRequests = db.TeamRequests.Count(r =>
                catEventIds.Contains(r.EventId) && r.Status == TeamRequestStatuses.Active);

            return new CategoryStatDto(cat, catEvents.Count, going, activeRequests);
        }).ToList();

        var totalGoing = db.Events.Sum(e => e.BaseGoingCount) + db.Participations.Count;
        var urgentCount = db.Events.Count(ev =>
            ev.UrgentTeam || db.TeamRequests.Any(r => r.EventId == ev.Id && r.Status == TeamRequestStatuses.Active));

        return new AnalyticsSummaryDto(
            db.Events.Count,
            urgentCount,
            totalGoing,
            db.Participations.Count,
            db.Participations.Count(p => p.CheckedIn),
            db.TeamRequests.Count(r => r.Status == TeamRequestStatuses.Active),
            db.TeamRequests.Count(r => r.Status == TeamRequestStatuses.Found),
            db.Analytics.TgClicks,
            categoryStats);
    }

    private async Task<EventaDatabase> LoadUnsafeAsync(CancellationToken ct)
    {
        if (_cache is not null)
        {
            return _cache;
        }

        if (File.Exists(_filePath))
        {
            await using var stream = File.OpenRead(_filePath);
            var loaded = await JsonSerializer.DeserializeAsync<EventaDatabase>(stream, JsonOptions, ct);
            if (loaded is not null)
            {
                _cache = loaded;
                return _cache;
            }
        }

        _cache = CreateSeedDatabase();
        await SaveUnsafeAsync(_cache, ct);
        return _cache;
    }

    private async Task SaveUnsafeAsync(EventaDatabase db, CancellationToken ct)
    {
        _cache = db;
        var tempPath = _filePath + ".tmp";
        await using (var stream = File.Create(tempPath))
        {
            await JsonSerializer.SerializeAsync(stream, db, JsonOptions, ct);
        }

        File.Move(tempPath, _filePath, overwrite: true);
    }

    private static EventaDatabase CreateSeedDatabase()
    {
        var now = DateTimeOffset.UtcNow;
        var db = new EventaDatabase
        {
            NextEventId = 7,
            NextRequestId = 509,
            Analytics = new AnalyticsMetrics { TgClicks = 29 },
            Events =
            [
                new CampusEvent
                {
                    Id = 1,
                    Title = "NIGHT HACK: КОД ДО УТРА И ЭНЕРГЕТИКИ",
                    Category = EventCategories.Hackathons,
                    DateLabel = "ПТ, 20:00 — ДО УТРА",
                    Location = "Главный корпус, Точка кипения",
                    Description = "48 часов на прототип кампусного сервиса. Пицца, менторы из IT и быстрый питч перед жюри.",
                    Organizer = "IT-клуб & СНО",
                    BaseGoingCount = 91,
                    UrgentTeam = true,
                    ThemeVariant = 0,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-18)
                },
                new CampusEvent
                {
                    Id = 2,
                    Title = "НОЧНОЙ КВАРТИРНИК И КИНОВЕЧЕР В ЛОФТЕ",
                    Category = EventCategories.PartiesAndClubs,
                    DateLabel = "СБ, 21:00",
                    Location = "Лофт-подвал у 3-го общежития",
                    Description = "Акустика, гитара, проектор и чай с печеньем для тех, кто хочет познакомиться без официоза.",
                    Organizer = "Арт-комьюнити",
                    BaseGoingCount = 125,
                    UrgentTeam = true,
                    ThemeVariant = 1,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-15)
                },
                new CampusEvent
                {
                    Id = 3,
                    Title = "ЗАРУБА 3×3 ПО СТРИТБОЛУ И ТУРНИК-БАТТЛ",
                    Category = EventCategories.Sport,
                    DateLabel = "ВС, 16:00",
                    Location = "Спортплощадка за главным корпусом",
                    Description = "Сетки 3×3 на вылет, музыка из колонки и кубок кампуса для самой сыгранной тройки.",
                    Organizer = "Спортклуб",
                    BaseGoingCount = 40,
                    UrgentTeam = true,
                    ThemeVariant = 2,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-12)
                },
                new CampusEvent
                {
                    Id = 4,
                    Title = "CAMPUS MAJOR: НОЧНОЙ ТУРНИР ПО CS2",
                    Category = EventCategories.PartiesAndClubs,
                    DateLabel = "ПТ, 22:00",
                    Location = "Киберарена кампуса / Discord",
                    Description = "Турнир 5×5 BO1 до полуфиналов. Можно залететь готовым стаком или добрать пятого со стены.",
                    Organizer = "Киберлига вуза",
                    BaseGoingCount = 153,
                    UrgentTeam = true,
                    ThemeVariant = 0,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-10)
                },
                new CampusEvent
                {
                    Id = 5,
                    Title = "ПИТЧ-СЕССИЯ СТАРТАПОВ: ИДЕЯ ЗА 3 МИНУТЫ",
                    Category = EventCategories.LecturesAndScience,
                    DateLabel = "СР, 17:30",
                    Location = "Корпус УЛК, ауд. 304",
                    Description = "Открытый микрофон под грант «Студенческий стартап». Разбор проектов без воды от выпускников.",
                    Organizer = "Акселератор & Профком",
                    BaseGoingCount = 65,
                    UrgentTeam = false,
                    ThemeVariant = 1,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-7)
                },
                new CampusEvent
                {
                    Id = 6,
                    Title = "ВЕЧЕР НАСТОЛОК И БУНКЕР ДО ЗАКРЫТИЯ",
                    Category = EventCategories.PartiesAndClubs,
                    DateLabel = "ЧТ, 18:30",
                    Location = "Коворкинг в общаге №1",
                    Description = "Бункер, Мафия, Codenames и новые знакомства между курсами и общагами.",
                    Organizer = "Клуб настолок",
                    BaseGoingCount = 38,
                    UrgentTeam = false,
                    ThemeVariant = 2,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-4)
                }
            ],
            Participations =
            [
                new EventParticipation
                {
                    EventId = 1,
                    StudentId = "seed-dimon",
                    StudentLabel = "Димон, 3 курс ПИ",
                    Telegram = "@dimon_backend",
                    CheckedIn = true,
                    JoinedAt = now.AddHours(-14)
                },
                new EventParticipation
                {
                    EventId = 1,
                    StudentId = "seed-lera",
                    StudentLabel = "Лера, 2 курс Дизайн",
                    Telegram = "@lera_figma_queen",
                    CheckedIn = true,
                    JoinedAt = now.AddHours(-12)
                },
                new EventParticipation
                {
                    EventId = 1,
                    StudentId = "seed-egor",
                    StudentLabel = "Егор, 2 курс ИВТ",
                    Telegram = "@egor_react_dev",
                    CheckedIn = false,
                    JoinedAt = now.AddHours(-8)
                },
                new EventParticipation
                {
                    EventId = 2,
                    StudentId = "seed-max",
                    StudentLabel = "Макс и Кирилл, 1 курс",
                    Telegram = "@max_freshman",
                    CheckedIn = true,
                    JoinedAt = now.AddHours(-10)
                },
                new EventParticipation
                {
                    EventId = 2,
                    StudentId = "seed-sonya",
                    StudentLabel = "Соня, 1 курс Реклама",
                    Telegram = "@sonya_acoustic",
                    CheckedIn = false,
                    JoinedAt = now.AddHours(-6)
                },
                new EventParticipation
                {
                    EventId = 3,
                    StudentId = "seed-artem",
                    StudentLabel = "Артём, 2 курс Мехмат",
                    Telegram = "@artem_dunk",
                    CheckedIn = false,
                    JoinedAt = now.AddHours(-5)
                },
                new EventParticipation
                {
                    EventId = 4,
                    StudentId = "seed-vlad",
                    StudentLabel = "Влад, 4 курс ИБ",
                    Telegram = "@vlad_igl_cs",
                    CheckedIn = true,
                    JoinedAt = now.AddHours(-9)
                },
                new EventParticipation
                {
                    EventId = 4,
                    StudentId = "seed-denis",
                    StudentLabel = "Денис, 2 курс ПИ",
                    Telegram = "@denis_awp",
                    CheckedIn = false,
                    JoinedAt = now.AddHours(-3)
                },
                new EventParticipation
                {
                    EventId = 5,
                    StudentId = "seed-alina",
                    StudentLabel = "Алина, 3 курс Менеджмент",
                    Telegram = "@alina_pitch",
                    CheckedIn = true,
                    JoinedAt = now.AddHours(-4)
                }
            ],
            TeamRequests =
            [
                new TeamRequest
                {
                    Id = 501,
                    EventId = 1,
                    Author = "Димон, 3 курс ПИ",
                    RoleTag = "Бэкендер на костылях",
                    Bio = "Пишу на C#, FastAPI и Go. Нужен фронтендер и дизайнер, чтобы не верстать на голом HTML в 4 утра.",
                    Telegram = "@dimon_backend",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 0,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-14)
                },
                new TeamRequest
                {
                    Id = 502,
                    EventId = 1,
                    Author = "Лера, 2 курс Дизайн",
                    RoleTag = "Дизайнер в Фигме",
                    Bio = "Соберу сочный прототип и презентацию, с которой жюри точно проснется. Ищу разрабов в тиму!",
                    Telegram = "@lera_figma_queen",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 1,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-11)
                },
                new TeamRequest
                {
                    Id = 503,
                    EventId = 2,
                    Author = "Макс и Кирилл, 1 курс",
                    RoleTag = "За компанию на фуршет",
                    Bio = "Мы первокурсники, никого еще не знаем. Принесем гитару и снеки, впишите в компанию!",
                    Telegram = "@max_freshman",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 2,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-9)
                },
                new TeamRequest
                {
                    Id = 504,
                    EventId = 4,
                    Author = "Влад, 4 курс ИБ",
                    RoleTag = "Тимлид CS2",
                    Bio = "Собираю стак на ночной лан по CS2. Нужен опорник Б и снайпер, без токсичности.",
                    Telegram = "@vlad_igl_cs",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 1,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-8)
                },
                new TeamRequest
                {
                    Id = 505,
                    EventId = 3,
                    Author = "Артём, 2 курс Мехмат",
                    RoleTag = "Центровой 192 см",
                    Bio = "Не хватает третьего на стритбол 3×3 в воскресенье. Главное — прийти вовремя!",
                    Telegram = "@artem_dunk",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 0,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-6)
                },
                new TeamRequest
                {
                    Id = 506,
                    EventId = 5,
                    Author = "Алина, 3 курс Менеджмент",
                    RoleTag = "Питчер и аналитик",
                    Bio = "Умею считать юнит-экономику и красиво говорить со сцены. Ищу технаря в пару под грант.",
                    Telegram = "@alina_pitch",
                    Status = TeamRequestStatuses.Active,
                    ThemeVariant = 2,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-5)
                },
                new TeamRequest
                {
                    Id = 507,
                    EventId = 1,
                    Author = "Никита, 2 курс ИВТ",
                    RoleTag = "Fullstack / ML",
                    Bio = "Уже скооперировался с двумя ребятами со стены за 15 минут. Готовим AI-бота!",
                    Telegram = "@nikita_ml_dev",
                    Status = TeamRequestStatuses.Found,
                    ThemeVariant = 0,
                    Tilt = "-1deg",
                    CreatedAt = now.AddHours(-3)
                },
                new TeamRequest
                {
                    Id = 508,
                    EventId = 4,
                    Author = "Стас, 3 курс РТФ",
                    RoleTag = "Рифлер 2100 ELO",
                    Bio = "Фулл-стак собран через Eventa. Увидимся на сетке в пятницу!",
                    Telegram = "@stas_rifler",
                    Status = TeamRequestStatuses.Found,
                    ThemeVariant = 1,
                    Tilt = "1deg",
                    CreatedAt = now.AddHours(-2)
                }
            ]
        };

        return db;
    }
}
