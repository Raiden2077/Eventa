using Microsoft.AspNetCore.Identity;

namespace Eventa.Api.Data;

public enum UserStatus
{
    Active = 0,
    Pending = 1,
    Blocked = 2
}

public enum EventStatus
{
    Draft = 0,
    Pending = 1,
    Published = 2,
    Rejected = 3,
    Archived = 4
}

public enum RegistrationStatus
{
    Going = 0,
    Cancelled = 1,
    CheckedIn = 2
}

public enum TeamRequestStatus
{
    Active = 0,
    Found = 1,
    Closed = 2
}

public sealed class Department
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string University { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string InviteCode { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<AppUser> Users { get; set; } = [];
    public ICollection<Event> Events { get; set; } = [];
    public ICollection<AuditLog> AuditLogs { get; set; } = [];
}

public sealed class AppUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string GroupName { get; set; } = string.Empty;
    public int? Course { get; set; }
    public string? TelegramUsername { get; set; }
    public long? TelegramId { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public UserStatus Status { get; set; } = UserStatus.Active;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Event> CreatedEvents { get; set; } = [];
    public ICollection<EventRegistration> Registrations { get; set; } = [];
    public ICollection<TeamRequest> TeamRequests { get; set; } = [];
}

public sealed class Event
{
    public long Id { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset? EndsAt { get; set; }
    public string Location { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Organizer { get; set; } = string.Empty;
    public bool NeedTeam { get; set; }
    public EventStatus Status { get; set; } = EventStatus.Draft;
    public Guid CreatedByUserId { get; set; }
    public AppUser CreatedByUser { get; set; } = null!;
    public int? Capacity { get; set; }
    public int ThemeVariant { get; set; }
    public string Tilt { get; set; } = "-1deg";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<EventRegistration> Registrations { get; set; } = [];
    public ICollection<TeamRequest> TeamRequests { get; set; } = [];
}

public sealed class EventRegistration
{
    public long Id { get; set; }
    public long EventId { get; set; }
    public Event Event { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Going;
    public DateTimeOffset RegisteredAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CheckedInAt { get; set; }
}

public sealed class TeamRequest
{
    public long Id { get; set; }
    public long EventId { get; set; }
    public Event Event { get; set; } = null!;
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string RoleTag { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string Telegram { get; set; } = string.Empty;
    public TeamRequestStatus Status { get; set; } = TeamRequestStatus.Active;
    public int ThemeVariant { get; set; }
    public string Tilt { get; set; } = "-1deg";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditLog
{
    public long Id { get; set; }
    public Guid DepartmentId { get; set; }
    public Department Department { get; set; } = null!;
    public Guid? UserId { get; set; }
    public AppUser? User { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
