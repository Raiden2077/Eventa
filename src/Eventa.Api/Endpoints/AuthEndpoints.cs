using System.Security.Claims;
using Eventa.Api.Auth;
using Eventa.Api.Contracts;
using Eventa.Api.Data;
using Eventa.Api.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Eventa.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthApi(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth");

        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new { token = tokens.RequestToken });
        });

        auth.MapGet("/me", async (CurrentUserService current, EventaService service, CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            return viewer is null
                ? Results.Unauthorized()
                : Results.Ok(await service.MapCurrentUserAsync(viewer.User, ct));
        });

        auth.MapPost("/register", async (
            RegisterRequest request,
            UserManager<AppUser> users,
            SignInManager<AppUser> signIn,
            EventaDbContext db,
            EventaService service,
            CancellationToken ct) =>
        {
            var email = request.Email.Trim().ToLowerInvariant();
            var displayName = request.DisplayName.Trim();
            var groupName = request.GroupName.Trim();
            var inviteCode = request.InviteCode.Trim();

            if (!email.Contains('@') || email.Length < 5)
            {
                return Results.BadRequest(new ApiError("Укажи корректный email."));
            }

            if (displayName.Length < 2)
            {
                return Results.BadRequest(new ApiError("Укажи имя и фамилию."));
            }

            if (groupName.Length < 2)
            {
                return Results.BadRequest(new ApiError("Укажи группу."));
            }

            if (request.Course is < 1 or > 6)
            {
                return Results.BadRequest(new ApiError("Курс должен быть от 1 до 6."));
            }

            var department = await db.Departments.FirstOrDefaultAsync(ct);
            if (department is null ||
                !string.Equals(department.InviteCode, inviteCode, StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new ApiError("Неверный инвайт-код кафедры."));
            }

            if (await users.FindByEmailAsync(email) is not null)
            {
                return Results.Conflict(new ApiError("Этот email уже зарегистрирован."));
            }

            var user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = displayName,
                GroupName = groupName,
                Course = request.Course,
                DepartmentId = department.Id,
                Status = UserStatus.Active
            };

            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
            {
                return Results.BadRequest(new ApiError(string.Join(" ", created.Errors.Select(x => x.Description))));
            }

            var role = await users.AddToRoleAsync(user, EventaRoles.Student);
            if (!role.Succeeded)
            {
                return Results.BadRequest(new ApiError(string.Join(" ", role.Errors.Select(x => x.Description))));
            }

            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(await service.MapCurrentUserAsync(user, ct));
        });

        auth.MapPost("/login", async (
            LoginRequest request,
            UserManager<AppUser> users,
            SignInManager<AppUser> signIn,
            EventaService service,
            CancellationToken ct) =>
        {
            var email = request.Email.Trim().ToLowerInvariant();
            var user = await users.FindByEmailAsync(email);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (user.Status == UserStatus.Blocked)
            {
                return Results.Json(new ApiError("Аккаунт заблокирован. Напиши админу кафедры."), statusCode: StatusCodes.Status403Forbidden);
            }

            var result = await signIn.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true);
            if (result.IsLockedOut)
            {
                return Results.Json(new ApiError("Слишком много попыток. Попробуй через 15 минут."), statusCode: StatusCodes.Status429TooManyRequests);
            }

            if (!result.Succeeded)
            {
                return Results.Json(
                    new ApiError("Неверный email или пароль."),
                    statusCode: StatusCodes.Status401Unauthorized);
            }

            return Results.Ok(await service.MapCurrentUserAsync(user, ct));
        });

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        auth.MapPost("/telegram", async (
            TelegramAuthRequest request,
            TelegramAuthService telegram,
            UserManager<AppUser> users,
            SignInManager<AppUser> signIn,
            EventaDbContext db,
            EventaService service,
            CancellationToken ct) =>
        {
            if (!telegram.TryVerify(
                    request.Id,
                    request.FirstName,
                    request.LastName,
                    request.Username,
                    request.PhotoUrl,
                    request.AuthDate,
                    request.Hash,
                    out var telegramUser,
                    out var error) ||
                telegramUser is null)
            {
                return Results.BadRequest(new ApiError(error ?? "Не удалось проверить Telegram."));
            }

            var user = await users.Users
                .FirstOrDefaultAsync(x => x.TelegramId == telegramUser.Id, ct);

            if (user is null)
            {
                var inviteCode = request.InviteCode?.Trim() ?? string.Empty;
                var department = await db.Departments.FirstOrDefaultAsync(ct);
                if (department is null ||
                    !string.Equals(department.InviteCode, inviteCode, StringComparison.OrdinalIgnoreCase))
                {
                    return Results.BadRequest(new ApiError("Для первого входа нужен инвайт-код кафедры.", "invite_required"));
                }

                var displayName = string.IsNullOrWhiteSpace(request.DisplayName)
                    ? $"{telegramUser.FirstName} {telegramUser.LastName}".Trim()
                    : request.DisplayName.Trim();

                var groupName = string.IsNullOrWhiteSpace(request.GroupName)
                    ? "Не указана"
                    : request.GroupName.Trim();

                var email = $"telegram_{telegramUser.Id}@eventa.local";
                user = new AppUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true,
                    DisplayName = displayName,
                    GroupName = groupName,
                    Course = request.Course,
                    TelegramId = telegramUser.Id,
                    TelegramUsername = telegramUser.Username,
                    DepartmentId = department.Id,
                    Status = UserStatus.Active
                };

                var created = await users.CreateAsync(user);
                if (!created.Succeeded)
                {
                    return Results.BadRequest(new ApiError(string.Join(" ", created.Errors.Select(x => x.Description))));
                }

                await users.AddToRoleAsync(user, EventaRoles.Student);
            }

            if (user.Status == UserStatus.Blocked)
            {
                return Results.Json(new ApiError("Аккаунт заблокирован."), statusCode: StatusCodes.Status403Forbidden);
            }

            await signIn.SignInAsync(user, isPersistent: true);
            return Results.Ok(await service.MapCurrentUserAsync(user, ct));
        });

        auth.MapPost("/link-telegram", async (
            LinkTelegramRequest request,
            CurrentUserService current,
            TelegramAuthService telegram,
            UserManager<AppUser> users,
            EventaDbContext db,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            if (!telegram.TryVerify(
                    request.Id,
                    request.FirstName,
                    request.LastName,
                    request.Username,
                    request.PhotoUrl,
                    request.AuthDate,
                    request.Hash,
                    out var telegramUser,
                    out var error) ||
                telegramUser is null)
            {
                return Results.BadRequest(new ApiError(error ?? "Не удалось проверить Telegram."));
            }

            var busy = await db.Users.AnyAsync(x => x.TelegramId == telegramUser.Id && x.Id != viewer.Id, ct);
            if (busy)
            {
                return Results.Conflict(new ApiError("Этот Telegram уже привязан к другому аккаунту."));
            }

            var user = await users.FindByIdAsync(viewer.Id.ToString());
            if (user is null)
            {
                return Results.Unauthorized();
            }

            user.TelegramId = telegramUser.Id;
            user.TelegramUsername = telegramUser.Username;
            await users.UpdateAsync(user);

            return Results.Ok(await service.MapCurrentUserAsync(user, ct));
        });

        auth.MapPost("/unlink-telegram", async (
            CurrentUserService current,
            UserManager<AppUser> users,
            EventaService service,
            CancellationToken ct) =>
        {
            var viewer = await current.GetAsync();
            if (viewer is null)
            {
                return Results.Unauthorized();
            }

            var user = await users.FindByIdAsync(viewer.Id.ToString());
            if (user is null)
            {
                return Results.Unauthorized();
            }

            user.TelegramId = null;
            user.TelegramUsername = null;
            await users.UpdateAsync(user);

            return Results.Ok(await service.MapCurrentUserAsync(user, ct));
        });

        app.MapGet("/api/config", async (
            TelegramAuthService telegram,
            EventaService service,
            CancellationToken ct) =>
        {
            var department = await service.GetDepartmentAsync(ct);
            return Results.Ok(new
            {
                telegramBotUsername = telegram.BotUsername,
                departmentName = department.Name,
                universityName = department.University
            });
        });
    }
}
