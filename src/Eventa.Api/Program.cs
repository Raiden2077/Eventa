using Eventa.Api.Endpoints;
using Eventa.Api.Storage;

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
            ?? Path.Combine(resolvedContentRoot, "data");

        builder.Services.AddSingleton(new JsonEventaStore(dataDirectory));

        var app = builder.Build();

        if (!string.IsNullOrWhiteSpace(app.Environment.WebRootPath) && Directory.Exists(app.Environment.WebRootPath))
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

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
