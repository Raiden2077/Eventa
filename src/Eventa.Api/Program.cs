using Eventa.Api.Auth;
using Eventa.Api.Data;
using Eventa.Api.Endpoints;
using Eventa.Api.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var app = EventaAppHost.Build(args);
app.Run();

public static class EventaAppHost
{
    public static WebApplication Build(string[] args, string? dataDirectoryOverride = null, string? webRootOverride = null)
    {
        var cwd = Directory.GetCurrentDirectory();
        var resolvedContentRoot = ResolveContentRoot(cwd);
        var resolvedWebRoot = webRootOverride ?? Path.Combine(resolvedContentRoot, "wwwroot");

        var options = new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = resolvedContentRoot,
            WebRootPath = Directory.Exists(resolvedWebRoot) ? resolvedWebRoot : null
        };

        var builder = WebApplication.CreateBuilder(options);

        var portEnv = Environment.GetEnvironmentVariable("PORT");
        if (!string.IsNullOrWhiteSpace(portEnv) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
        {
            builder.WebHost.UseUrls($"http://0.0.0.0:{portEnv}");
        }

        var dataDirectory = dataDirectoryOverride
            ?? Environment.GetEnvironmentVariable("EVENTA_DATA_DIR")
            ?? Path.Combine(resolvedContentRoot, "App_Data");

        Directory.CreateDirectory(dataDirectory);
        var databasePath = Path.Combine(dataDirectory, "eventa.db");
        var keysDirectory = Path.Combine(dataDirectory, "keys");
        Directory.CreateDirectory(keysDirectory);

        builder.Services
            .AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keysDirectory))
            .SetApplicationName("Eventa");

        builder.Services.AddDbContext<EventaDbContext>(dbOptions =>
            dbOptions.UseSqlite($"Data Source={databasePath}"));

        builder.Services
            .AddIdentityCore<AppUser>(identity =>
            {
                identity.Password.RequiredLength = 8;
                identity.Password.RequireDigit = true;
                identity.Password.RequireLowercase = false;
                identity.Password.RequireUppercase = false;
                identity.Password.RequireNonAlphanumeric = false;
                identity.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<EventaDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        builder.Services.ConfigureApplicationCookie(cookie =>
        {
            cookie.Cookie.Name = "eventa.auth";
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Lax;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            cookie.LoginPath = "/login.html";
            cookie.AccessDeniedPath = "/login.html";
            cookie.ExpireTimeSpan = TimeSpan.FromDays(14);
            cookie.SlidingExpiration = true;
        });

        builder.Services.AddAuthorization();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddAntiforgery(antiforgery =>
        {
            antiforgery.HeaderName = "X-CSRF-TOKEN";
            antiforgery.Cookie.Name = "eventa.csrf";
            antiforgery.Cookie.HttpOnly = true;
            antiforgery.Cookie.SameSite = SameSiteMode.Lax;
            antiforgery.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

        builder.Services.AddScoped<CurrentUserService>();
        builder.Services.AddScoped<EventaService>();
        builder.Services.AddScoped<TelegramAuthService>();
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        var app = builder.Build();

        app.UseForwardedHeaders();

        if (!string.IsNullOrWhiteSpace(app.Environment.WebRootPath) && Directory.Exists(app.Environment.WebRootPath))
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

        app.UseAuthentication();
        app.UseAuthorization();

        app.Use(async (context, next) =>
        {
            if (HttpMethods.IsGet(context.Request.Method) ||
                HttpMethods.IsHead(context.Request.Method) ||
                HttpMethods.IsOptions(context.Request.Method) ||
                HttpMethods.IsTrace(context.Request.Method) ||
                !context.Request.Path.StartsWithSegments("/api") ||
                context.User.Identity?.IsAuthenticated != true)
            {
                await next();
                return;
            }

            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new { error = "Обнови страницу и попробуй ещё раз." });
                return;
            }

            await next();
        });

        EventaSeed.InitializeAsync(app.Services, app.Configuration).GetAwaiter().GetResult();

        app.MapAuthApi();
        app.MapEventaApi();

        return app;
    }

    private static string ResolveContentRoot(string cwd)
    {
        if (Directory.Exists(Path.Combine(cwd, "wwwroot")))
        {
            return cwd;
        }

        var repoProjectDir = Path.Combine(cwd, "src", "Eventa.Api");
        if (Directory.Exists(Path.Combine(repoProjectDir, "wwwroot")))
        {
            return repoProjectDir;
        }

        return AppContext.BaseDirectory;
    }
}
