using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eventa.Api.Data;

public static class EventaRoles
{
    public const string Student = "Student";
    public const string Organizer = "Organizer";
    public const string DepartmentAdmin = "DepartmentAdmin";

    public static readonly string[] All = [Student, Organizer, DepartmentAdmin];
}

public static class EventaSeed
{
    public const string DefaultAdminEmail = "admin@eventa.local";
    public const string DefaultAdminPassword = "EventaAdmin2026!";
    public const string DefaultOrganizerEmail = "organizer@eventa.local";
    public const string DefaultOrganizerPassword = "EventaOrganizer2026!";
    public const string DefaultStudentEmail = "student@eventa.local";
    public const string DefaultStudentPassword = "EventaStudent2026!";

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventaDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();

        await db.Database.MigrateAsync();

        foreach (var role in EventaRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role));
            }
        }

        var department = await db.Departments.FirstOrDefaultAsync();
        if (department is null)
        {
            department = new Department
            {
                Name = configuration["EVENTA_DEPARTMENT_NAME"] ?? "Кафедра программной инженерии",
                University = configuration["EVENTA_UNIVERSITY_NAME"] ?? "БГТУ «ВОЕНМЕХ» им. Д.Ф. Устинова",
                Slug = configuration["EVENTA_DEPARTMENT_SLUG"] ?? "software-engineering",
                InviteCode = configuration["EVENTA_INVITE_CODE"] ?? "EVENTA2026"
            };
            db.Departments.Add(department);
            await db.SaveChangesAsync();
        }

        var adminEmail = configuration["EVENTA_ADMIN_EMAIL"] ?? DefaultAdminEmail;
        var adminPassword = configuration["EVENTA_ADMIN_PASSWORD"] ?? DefaultAdminPassword;
        var admin = await EnsureUserAsync(
            userManager,
            department,
            adminEmail,
            adminPassword,
            "Админ кафедры",
            "Кафедра",
            null,
            EventaRoles.DepartmentAdmin);

        if (!await db.Events.AnyAsync())
        {
            await SeedDemoAsync(db, userManager, department, admin);
        }
    }

    private static async Task<AppUser> EnsureUserAsync(
        UserManager<AppUser> userManager,
        Department department,
        string email,
        string password,
        string displayName,
        string groupName,
        int? course,
        params string[] roles)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = displayName,
                GroupName = groupName,
                Course = course,
                DepartmentId = department.Id,
                Status = UserStatus.Active
            };

            var result = await userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(x => x.Description)));
            }
        }

        foreach (var role in roles)
        {
            if (!await userManager.IsInRoleAsync(user, role))
            {
                await userManager.AddToRoleAsync(user, role);
            }
        }

        return user;
    }

    private static async Task SeedDemoAsync(
        EventaDbContext db,
        UserManager<AppUser> userManager,
        Department department,
        AppUser admin)
    {
        var organizer = await EnsureUserAsync(
            userManager,
            department,
            DefaultOrganizerEmail,
            DefaultOrganizerPassword,
            "Миша, 2 курс ПИ",
            "ПИ-21",
            2,
            EventaRoles.Organizer);

        var student = await EnsureUserAsync(
            userManager,
            department,
            DefaultStudentEmail,
            DefaultStudentPassword,
            "Даня, 2 курс ПИ",
            "ПИ-21",
            2,
            EventaRoles.Student);

        var lera = await EnsureUserAsync(
            userManager,
            department,
            "lera@eventa.local",
            "EventaDemo2026!",
            "Лера, 2 курс Дизайн",
            "Д-22",
            2,
            EventaRoles.Student);

        var egor = await EnsureUserAsync(
            userManager,
            department,
            "egor@eventa.local",
            "EventaDemo2026!",
            "Егор, 2 курс ИВТ",
            "ИВТ-22",
            2,
            EventaRoles.Student);

        var sonya = await EnsureUserAsync(
            userManager,
            department,
            "sonya@eventa.local",
            "EventaDemo2026!",
            "Соня, 1 курс Реклама",
            "Р-11",
            1,
            EventaRoles.Student);

        var now = DateTimeOffset.Now;
        var events = new List<Event>
        {
            NewEvent(department, organizer, "NIGHT HACK: КОД ДО УТРА И ЭНЕРГЕТИКИ", "ХАКАТОНЫ",
                NextDay(now, 1, 20), "Главный корпус, Точка кипения",
                "48 часов на прототип кампусного сервиса. Пицца, менторы из IT и быстрый питч перед жюри.",
                "IT-клуб & СНО", 0, "-1deg"),
            NewEvent(department, organizer, "НОЧНОЙ КВАРТИРНИК И КИНОВЕЧЕР В ЛОФТЕ", "ТУСЫ И КЛУБЫ",
                NextDay(now, 2, 21), "Лофт-подвал у 3-го общежития",
                "Акустика, гитара, проектор и чай с печеньем для тех, кто хочет познакомиться без официоза.",
                "Арт-комьюнити", 1, "1deg"),
            NewEvent(department, organizer, "ЗАРУБА 3×3 ПО СТРИТБОЛУ И ТУРНИК-БАТТЛ", "СПОРТ",
                NextDay(now, 3, 16), "Спортплощадка за главным корпусом",
                "Сетки 3×3 на вылет, музыка из колонки и кубок кампуса для самой сыгранной тройки.",
                "Спортклуб", 2, "-1deg"),
            NewEvent(department, organizer, "CAMPUS MAJOR: НОЧНОЙ ТУРНИР ПО CS2", "ТУСЫ И КЛУБЫ",
                NextDay(now, 4, 22), "Киберарена кампуса / Discord",
                "Турнир 5×5 BO1 до полуфиналов. Можно залететь готовым стаком или добрать пятого со стены.",
                "Киберлига вуза", 0, "1deg"),
            NewEvent(department, organizer, "ПИТЧ-СЕССИЯ СТАРТАПОВ: ИДЕЯ ЗА 3 МИНУТЫ", "ЛЕКЦИИ И НАУКА",
                NextDay(now, 5, 17).AddMinutes(30), "Корпус УЛК, ауд. 304",
                "Открытый микрофон под грант «Студенческий стартап». Разбор проектов без воды от выпускников.",
                "Акселератор & Профком", 1, "-1deg"),
            NewEvent(department, organizer, "ВЕЧЕР НАСТОЛОК И БУНКЕР ДО ЗАКРЫТИЯ", "ТУСЫ И КЛУБЫ",
                NextDay(now, 6, 18).AddMinutes(30), "Коворкинг в общаге №1",
                "Бункер, Мафия, Codenames и новые знакомства между курсами и общагами.",
                "Клуб настолок", 2, "1deg")
        };

        db.Events.AddRange(events);
        await db.SaveChangesAsync();

        var registrations = new[]
        {
            new EventRegistration { EventId = events[0].Id, UserId = student.Id, Status = RegistrationStatus.CheckedIn, CheckedInAt = now.AddHours(-2), RegisteredAt = now.AddDays(-2) },
            new EventRegistration { EventId = events[0].Id, UserId = lera.Id, Status = RegistrationStatus.CheckedIn, CheckedInAt = now.AddHours(-1), RegisteredAt = now.AddDays(-2) },
            new EventRegistration { EventId = events[0].Id, UserId = egor.Id, Status = RegistrationStatus.Going, RegisteredAt = now.AddDays(-1) },
            new EventRegistration { EventId = events[1].Id, UserId = student.Id, Status = RegistrationStatus.Going, RegisteredAt = now.AddDays(-1) },
            new EventRegistration { EventId = events[1].Id, UserId = sonya.Id, Status = RegistrationStatus.Going, RegisteredAt = now.AddHours(-8) },
            new EventRegistration { EventId = events[2].Id, UserId = egor.Id, Status = RegistrationStatus.Going, RegisteredAt = now.AddHours(-6) },
            new EventRegistration { EventId = events[3].Id, UserId = student.Id, Status = RegistrationStatus.CheckedIn, CheckedInAt = now.AddHours(-3), RegisteredAt = now.AddDays(-3) },
            new EventRegistration { EventId = events[3].Id, UserId = lera.Id, Status = RegistrationStatus.Going, RegisteredAt = now.AddDays(-1) },
            new EventRegistration { EventId = events[4].Id, UserId = sonya.Id, Status = RegistrationStatus.CheckedIn, CheckedInAt = now.AddHours(-4), RegisteredAt = now.AddDays(-2) }
        };

        db.EventRegistrations.AddRange(registrations);

        db.TeamRequests.AddRange(
            NewTeamRequest(events[0], student, "Бэкендер на костылях",
                "Пишу на C#, FastAPI и Go. Нужен фронтендер и дизайнер, чтобы не верстать на голом HTML в 4 утра.",
                "@dimon_backend", TeamRequestStatus.Active, 0, "-1deg", now.AddHours(-14)),
            NewTeamRequest(events[0], lera, "Дизайнер в Фигме",
                "Соберу сочный прототип и презентацию, с которой жюри точно проснется. Ищу разрабов в тиму!",
                "@lera_figma_queen", TeamRequestStatus.Active, 1, "1deg", now.AddHours(-11)),
            NewTeamRequest(events[1], sonya, "За компанию на фуршет",
                "Я первокурсница, никого еще не знаю. Принесу гитару и снеки, впишите в компанию!",
                "@sonya_acoustic", TeamRequestStatus.Active, 2, "-1deg", now.AddHours(-9)),
            NewTeamRequest(events[3], egor, "Тимлид CS2",
                "Собираю стак на ночной лан по CS2. Нужен опорник Б и снайпер, без токсичности.",
                "@egor_react_dev", TeamRequestStatus.Active, 1, "1deg", now.AddHours(-8)),
            NewTeamRequest(events[2], student, "Центровой 192 см",
                "Не хватает третьего на стритбол 3×3 в воскресенье. Главное — прийти вовремя!",
                "@dimon_backend", TeamRequestStatus.Active, 0, "-1deg", now.AddHours(-6)),
            NewTeamRequest(events[4], lera, "Питчер и аналитик",
                "Умею считать юнит-экономику и красиво говорить со сцены. Ищу технаря в пару под грант.",
                "@lera_figma_queen", TeamRequestStatus.Active, 2, "1deg", now.AddHours(-5)),
            NewTeamRequest(events[0], egor, "Fullstack / ML",
                "Уже скооперировался с двумя ребятами со стены за 15 минут. Готовим AI-бота!",
                "@egor_react_dev", TeamRequestStatus.Found, 0, "-1deg", now.AddHours(-3)),
            NewTeamRequest(events[3], student, "Рифлер 2100 ELO",
                "Фулл-стак собран через Eventa. Увидимся на сетке в пятницу!",
                "@dimon_backend", TeamRequestStatus.Found, 1, "1deg", now.AddHours(-2)));

        await db.SaveChangesAsync();
    }

    private static Event NewEvent(
        Department department,
        AppUser author,
        string title,
        string category,
        DateTimeOffset startsAt,
        string location,
        string description,
        string organizer,
        int themeVariant,
        string tilt) => new()
    {
        DepartmentId = department.Id,
        CreatedByUserId = author.Id,
        Title = title,
        Category = category,
        StartsAt = startsAt,
        Location = location,
        Description = description,
        Organizer = organizer,
        Status = EventStatus.Published,
        ThemeVariant = themeVariant,
        Tilt = tilt,
        CreatedAt = DateTimeOffset.UtcNow,
        UpdatedAt = DateTimeOffset.UtcNow
    };

    private static TeamRequest NewTeamRequest(
        Event eventItem,
        AppUser user,
        string roleTag,
        string bio,
        string telegram,
        TeamRequestStatus status,
        int themeVariant,
        string tilt,
        DateTimeOffset createdAt) => new()
    {
        EventId = eventItem.Id,
        UserId = user.Id,
        RoleTag = roleTag,
        Bio = bio,
        Telegram = telegram,
        Status = status,
        ThemeVariant = themeVariant,
        Tilt = tilt,
        CreatedAt = createdAt
    };

    private static DateTimeOffset NextDay(DateTimeOffset now, int days, int hour)
    {
        var date = now.Date.AddDays(days).AddHours(hour);
        return new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date));
    }
}
