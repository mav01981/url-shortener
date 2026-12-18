namespace UrlShortener.Api.Extensions;

public static class ConfigurationExtensions
{
    // Host filtering: the short URL is built from the request Host header, so only listed host
    // names are trusted. Fail startup when none are configured, and never allow a wildcard.
    public static IServiceCollection AddAllowedHosts(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedHosts = (configuration["AllowedHosts"] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (allowedHosts.Length == 0)
            throw new InvalidOperationException("AllowedHosts must configure at least one host.");

        if (allowedHosts.Contains("*", StringComparer.Ordinal))
            throw new InvalidOperationException("AllowedHosts must not contain a wildcard '*'.");

        return services;
    }

    // CORS – allow the React dev server and any configured frontend origin.
    // Fail startup when no origins are configured, and never allow a wildcard.
    public static IServiceCollection AddFrontendCors(this IServiceCollection services, IConfiguration configuration)
    {
        var allowedOrigins = configuration.GetSection("AllowedOrigins").Get<string[]>()
            ?.Where(static origin => !string.IsNullOrWhiteSpace(origin))
            .ToArray();

        if (allowedOrigins is null || allowedOrigins.Length == 0)
            throw new InvalidOperationException("AllowedOrigins must configure at least one origin.");

        if (allowedOrigins.Contains("*", StringComparer.Ordinal))
            throw new InvalidOperationException("AllowedOrigins must not contain a wildcard '*'.");

        services.AddCors(options =>
        {
            options.AddPolicy("FrontendPolicy", policy =>
                policy.WithOrigins(allowedOrigins)
                      .AllowAnyMethod()
                      .AllowAnyHeader());
        });

        return services;
    }
}
