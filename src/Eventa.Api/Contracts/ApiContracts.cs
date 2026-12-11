namespace Eventa.Api.Contracts;

public sealed record DepartmentDto(
    Guid Id,
    string Name,
    string University,
    string Slug);

public sealed record CurrentUserDto(
    Guid Id,
    string Email,
    string DisplayName,
    string GroupName,
    int? Course,
    string? TelegramUsername,
    bool TelegramLinked,
    string Status,
    IReadOnlyList<string> Roles);

public sealed record EventDto(
    long Id,
    string Title,
    string Category,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    string DateLabel,
    string Location,
    string Description,
    string Organizer,
    string Status,
    bool NeedTeam,
    int GoingCount,
    int CheckedInCount,
    int ActiveTeamCount,
    bool IsGoing,
    bool IsMine,
    bool CanEdit,
    bool CanCheckIn,
    int ThemeVariant,
    string Tilt,
    string? AuthorName,
    int? Capacity);

public sealed record TeamRequestDto(
    long Id,
    long EventId,
    string EventTitle,
    string EventCategory,
    DateTimeOffset EventStartsAt,
    Guid UserId,
    string Author,
    string RoleTag,
    string Bio,
    string Telegram,
    string Status,
    bool IsMine,
    bool CanManage,
    int ThemeVariant,
    string Tilt,
    DateTimeOffset CreatedAt);

public sealed record ParticipantDto(
    Guid UserId,
    string DisplayName,
    string GroupName,
    string? TelegramUsername,
    string Status,
    DateTimeOffset RegisteredAt,
    DateTimeOffset? CheckedInAt);

public sealed record CategoryStatDto(string Category, int Count);

public sealed record AnalyticsSummaryDto(
    int TotalEvents,
    int PublishedEvents,
    int TotalRegistrations,
    int ConfirmedCheckIns,
    int ActiveTeamRequests,
    int FormedTeams,
    int TotalUsers,
    IReadOnlyList<CategoryStatDto> Categories);

public sealed record BootstrapDto(
    DepartmentDto Department,
    CurrentUserDto? CurrentUser,
    IReadOnlyList<string> Categories,
    IReadOnlyList<EventDto> Events,
    IReadOnlyList<TeamRequestDto> TeamRequests,
    AnalyticsSummaryDto Summary);

public sealed record LoginRequest(string Email, string Password, bool RememberMe = false);

public sealed record RegisterRequest(
    string Email,
    string Password,
    string DisplayName,
    string GroupName,
    int? Course,
    string InviteCode);

public sealed record TelegramAuthRequest(
    long Id,
    string? FirstName,
    string? LastName,
    string? Username,
    string? PhotoUrl,
    long AuthDate,
    string Hash,
    string? InviteCode,
    string? DisplayName,
    string? GroupName,
    int? Course);

public sealed record LinkTelegramRequest(
    long Id,
    string? FirstName,
    string? LastName,
    string? Username,
    string? PhotoUrl,
    long AuthDate,
    string Hash);

public sealed record CreateEventRequest(
    string Title,
    string Category,
    DateTimeOffset StartsAt,
    DateTimeOffset? EndsAt,
    string Location,
    string Description,
    string Organizer,
    int? Capacity,
    bool NeedTeam);

public sealed record UpdateEventRequest(
    string? Title,
    string? Category,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    string? Location,
    string? Description,
    string? Organizer,
    int? Capacity,
    bool? NeedTeam);

public sealed record CreateTeamRequest(
    long EventId,
    string RoleTag,
    string Bio,
    string Telegram);

public sealed record UpdateTeamStatusRequest(string Status);

public sealed record CheckInParticipantRequest(Guid UserId, bool CheckedIn);

public sealed record UpdateUserRoleRequest(string Role);

public sealed record UpdateUserStatusRequest(string Status);

public sealed record ModerateEventRequest(string Status);

public sealed record DepartmentSettingsRequest(string Name, string University, string? InviteCode);

public sealed record AdminDepartmentDto(string Name, string University, string InviteCode);

public sealed record AdminUserDto(
    Guid Id,
    string Email,
    string DisplayName,
    string GroupName,
    int? Course,
    string? TelegramUsername,
    string Status,
    IReadOnlyList<string> Roles,
    int EventsCount,
    DateTimeOffset CreatedAt);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record ApiError(string Error, string? Code = null);
