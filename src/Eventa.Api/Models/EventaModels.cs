using System.Text.RegularExpressions;

namespace Eventa.Api.Models;

public static class EventCategories
{
    public const string All = "ВСЕ";
    public const string Hackathons = "ХАКАТОНЫ";
    public const string PartiesAndClubs = "ТУСЫ И КЛУБЫ";
    public const string Sport = "СПОРТ";
    public const string LecturesAndScience = "ЛЕКЦИИ И НАУКА";

    public static readonly IReadOnlyList<string> AllEditable =
    [
        Hackathons,
        PartiesAndClubs,
        Sport,
        LecturesAndScience
    ];

    public static readonly IReadOnlyList<string> AllFilterable =
    [
        All,
        Hackathons,
        PartiesAndClubs,
        Sport,
        LecturesAndScience
    ];

    public static bool IsValid(string? category) =>
        !string.IsNullOrWhiteSpace(category) &&
        AllEditable.Contains(category.Trim(), StringComparer.OrdinalIgnoreCase);

    public static string Normalize(string category) =>
        AllEditable.First(c => string.Equals(c, category.Trim(), StringComparison.OrdinalIgnoreCase));
}

public static class TeamRequestStatuses
{
    public const string Active = "active";
    public const string Found = "found";

    public static bool IsValid(string? status) =>
        string.Equals(status, Active, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, Found, StringComparison.OrdinalIgnoreCase);

    public static string Normalize(string status) =>
        string.Equals(status, Found, StringComparison.OrdinalIgnoreCase) ? Found : Active;
}

public sealed class CampusEvent
{
    public long Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = EventCategories.Hackathons;
    public string DateLabel { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Organizer { get; set; } = string.Empty;
    public int BaseGoingCount { get; set; }
    public bool UrgentTeam { get; set; }
    public int ThemeVariant { get; set; }
    public string Tilt { get; set; } = "-1deg";
    public string OwnerToken { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class EventParticipation
{
    public long EventId { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public string StudentLabel { get; set; } = string.Empty;
    public string Telegram { get; set; } = string.Empty;
    public bool CheckedIn { get; set; }
    public DateTimeOffset JoinedAt { get; set; }
}

public sealed class TeamRequest
{
    public long Id { get; set; }
    public long EventId { get; set; }
    public string Author { get; set; } = string.Empty;
    public string RoleTag { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string Telegram { get; set; } = string.Empty;
    public string Status { get; set; } = TeamRequestStatuses.Active;
    public int ThemeVariant { get; set; }
    public string Tilt { get; set; } = "-1deg";
    public string OwnerToken { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class AnalyticsMetrics
{
    public long TgClicks { get; set; }
}

public sealed class EventaDatabase
{
    public long NextEventId { get; set; } = 1;
    public long NextRequestId { get; set; } = 501;
    public List<CampusEvent> Events { get; set; } = [];
    public List<EventParticipation> Participations { get; set; } = [];
    public List<TeamRequest> TeamRequests { get; set; } = [];
    public AnalyticsMetrics Analytics { get; set; } = new();
}

// Public API DTOs

public sealed record EventDto(
    long Id,
    string Title,
    string Category,
    string DateLabel,
    string Location,
    string Description,
    string Organizer,
    int GoingCount,
    int TrackedGoingCount,
    int CheckedInCount,
    int ActiveTeamCount,
    bool UrgentTeam,
    bool HasTeamCall,
    bool IsGoing,
    bool IsMine,
    int ThemeVariant,
    string Tilt,
    DateTimeOffset CreatedAt);

public sealed record TeamRequestDto(
    long Id,
    long EventId,
    string EventTitle,
    string EventCategory,
    string Author,
    string RoleTag,
    string Bio,
    string Telegram,
    string Status,
    bool IsMine,
    int ThemeVariant,
    string Tilt,
    DateTimeOffset CreatedAt);

public sealed record ParticipantDto(
    string StudentId,
    string StudentLabel,
    string Telegram,
    bool CheckedIn,
    DateTimeOffset JoinedAt);

public sealed record CategoryStatDto(
    string Category,
    int EventCount,
    int GoingCount,
    int ActiveTeamRequests);

public sealed record AnalyticsSummaryDto(
    int TotalEvents,
    int UrgentEventsCount,
    int TotalGoingCount,
    int TrackedParticipationsCount,
    int ConfirmedCheckInsCount,
    int ActiveTeamRequestsCount,
    int FormedTeamsCount,
    long TgClicksCount,
    IReadOnlyList<CategoryStatDto> CategoryStats);

public sealed record BootstrapDto(
    IReadOnlyList<string> Categories,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<TeamRequestDto> TeamRequests,
    AnalyticsSummaryDto Summary);

public sealed record ToggleGoingResultDto(
    long EventId,
    bool IsGoing,
    int GoingCount,
    AnalyticsSummaryDto Summary);

// Incoming Request Payloads

public sealed record CreateEventRequest(
    string? Title,
    string? Category,
    string? DateLabel,
    string? Location,
    string? Description,
    string? Organizer,
    bool UrgentTeam);

public sealed record UpdateEventRequest(
    bool? UrgentTeam,
    string? Title,
    string? DateLabel,
    string? Location,
    string? Description,
    string? Organizer);

public sealed record ToggleGoingRequest(
    string? StudentLabel,
    string? Telegram);

public sealed record CheckInParticipantRequest(
    string? StudentId,
    bool CheckedIn);

public sealed record CreateTeamRequest(
    long EventId,
    string? Author,
    string? RoleTag,
    string? Bio,
    string? Telegram);

public sealed record UpdateTeamStatusRequest(
    string? Status);

public sealed record TrackClickRequest(
    long? RequestId,
    string? ActionType);

public static partial class InputNormalizer
{
    [GeneratedRegex(@"^[a-zA-Z0-9_]{3,32}$")]
    private static partial Regex TelegramHandleRegex();

    public static (bool Ok, string Normalized, string? Error) TryNormalizeTelegram(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (false, string.Empty, "Укажи свой Telegram (@username), чтобы напарники могли сразу написать.");
        }

        var cleaned = raw.Trim();
        if (cleaned.StartsWith("https://t.me/", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["https://t.me/".Length..];
        }
        else if (cleaned.StartsWith("http://t.me/", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["http://t.me/".Length..];
        }
        else if (cleaned.StartsWith("t.me/", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned["t.me/".Length..];
        }

        cleaned = cleaned.Trim().TrimStart('@').Split('?', '/')[0];

        if (!TelegramHandleRegex().IsMatch(cleaned))
        {
            return (false, string.Empty, "Ник в Telegram должен содержать от 3 до 32 символов (латиница, цифры или _).");
        }

        return (true, "@" + cleaned, null);
    }

    public static string TrimToMax(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
