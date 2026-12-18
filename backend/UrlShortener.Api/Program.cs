using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UrlShortener.Api.Data;
using UrlShortener.Api.Middleware;
using UrlShortener.Api.Options;
using UrlShortener.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// --- Services ---
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var message = context.ModelState.Values
                .SelectMany(static entry => entry.Errors)
                .Select(static error => error.ErrorMessage)
                .FirstOrDefault(static msg => !string.IsNullOrWhiteSpace(msg))
                ?? "Invalid request.";

            return new BadRequestObjectResult(new { error = message });
        };
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "URL Shortener API", Version = "v1" });
});

// SQLite persistence; database file lives in /data for Docker volume mounting
var dbPath = builder.Configuration["DatabasePath"] ?? "urlshortener.db";
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite($"Data Source={dbPath}"));

builder.Services.AddScoped<IUrlShortenerService, UrlShortenerService>();

// Page size for GET /urls comes from configuration, so it can change per environment without a
// deploy; ValidateOnStart fails fast on a bad value instead of on the first page request.
builder.Services.AddOptions<PagingOptions>()
    .Bind(builder.Configuration.GetSection(PagingOptions.SectionName))
    .Validate(o => o.PageSize > 0, "Paging:PageSize must be greater than zero.")
    .ValidateOnStart();

// Host filtering: the short URL is built from the request Host header, so only listed host
// names are trusted. Fail startup when none are configured, and never allow a wildcard.
var allowedHosts = (builder.Configuration["AllowedHosts"] ?? string.Empty)
    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

if (allowedHosts.Length == 0)
    throw new InvalidOperationException("AllowedHosts must configure at least one host.");

if (allowedHosts.Contains("*", StringComparer.Ordinal))
    throw new InvalidOperationException("AllowedHosts must not contain a wildcard '*'.");

// CORS – allow the React dev server and any configured frontend origin.
// Fail startup when no origins are configured, and never allow a wildcard.
var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>()
    ?.Where(static origin => !string.IsNullOrWhiteSpace(origin))
    .ToArray();

if (allowedOrigins is null || allowedOrigins.Length == 0)
    throw new InvalidOperationException("AllowedOrigins must configure at least one origin.");

if (allowedOrigins.Contains("*", StringComparer.Ordinal))
    throw new InvalidOperationException("AllowedOrigins must not contain a wildcard '*'.");

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
        policy.WithOrigins(allowedOrigins)
              .AllowAnyMethod()
              .AllowAnyHeader());
});

var app = builder.Build();

// --- Ensure DB is created / migrated on startup ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}

// --- Middleware pipeline ---
app.UseMiddleware<GlobalExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("FrontendPolicy");
app.MapControllers();

app.Run();

// Needed for WebApplicationFactory in integration tests
public partial class Program { }
