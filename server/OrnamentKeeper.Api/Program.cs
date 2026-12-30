using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Backups;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Ornaments;
using OrnamentKeeper.Api.Photos;

var builder = WebApplication.CreateBuilder(args);

var connectionString =
    builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Connection string 'Default' is not set.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

builder.AddAccounts();
builder.AddSignInLimit();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentCollection>();
builder.Services.AddSingleton<IPhotoStorage, FilePhotoStorage>();
builder.Services.AddSingleton<PhotoProcessor>();

var isCommand = AccountCommands.IsCommand(args) || ImportCommand.IsCommand(args);
if (isCommand)
{
    builder.Logging.SetMinimumLevel(LogLevel.Warning).AddFilter("Microsoft", LogLevel.Warning);
}

var app = builder.Build();

// Fine while the app runs as a single instance. Move this to a deploy step before running several.
await using (var scope = app.Services.CreateAsyncScope())
{
    await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
}

if (ImportCommand.IsCommand(args))
{
    return await ImportCommand.RunAsync(args, app.Services, ImportCommand.OpenInput(), Console.Out);
}
if (isCommand)
{
    return await AccountCommands.RunAsync(
        args,
        app.Services,
        AccountCommands.AskPassword,
        Console.Out
    );
}

// Always asks for the latest page, since the scripts it names are replaced with every update.
var files = new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (context.File.Name == "index.html")
        {
            context.Context.Response.Headers.CacheControl = "no-cache";
        }
    },
};
// Before anything that looks at who is asking.
app.UseForwardedHeaders();
app.UseStaticFiles(files);
app.UseForgedRequestProtection();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

// Everything in the API needs a signed-in user unless it says otherwise.
var api = app.MapGroup("/api").RequireAuthorization();
api.MapAuthEndpoints();
api.MapUserEndpoints();
api.MapBackupEndpoints();

var collection = api.MapGroup("").AddEndpointFilter(CurrentCollection.RequireAsync);
collection.MapOrnamentEndpoints();
collection.MapSeriesEndpoints();
collection.MapPhotoEndpoints();

api.MapHealthChecks(
    "/health",
    new HealthCheckOptions
    {
        ResponseWriter = (context, report) =>
            context.Response.WriteAsJsonAsync(
                new
                {
                    status = report.Status.ToString(),
                    checks = report.Entries.ToDictionary(
                        entry => entry.Key,
                        entry => entry.Value.Status.ToString()
                    ),
                }
            ),
    }
).AllowAnonymous();

// Unknown API routes return 404. Every other unknown path loads the frontend, which does its own routing.
app.MapFallback("/api/{**path}", () => Results.NotFound());
app.MapFallbackToFile("index.html", files);

app.Run();
return 0;
