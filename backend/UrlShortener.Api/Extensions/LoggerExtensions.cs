namespace UrlShortener.Api.Extensions;

/// <summary>
/// Source-generated log methods for the URL shortener. Full URLs are never logged: they can carry
/// tokens or other private data in the path or query.
/// </summary>
public static partial class LoggerExtensions
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Information, Message = "Short URL created for alias {Alias}")]
    public static partial void LogShortUrlCreated(this ILogger logger, string alias);

    [LoggerMessage(EventId = 1001, Level = LogLevel.Debug, Message = "Listed URLs: page {Page}, page size {PageSize}, {Count} items")]
    public static partial void LogListRequested(this ILogger logger, int page, int pageSize, int count);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Debug, Message = "Redirected alias {Alias}")]
    public static partial void LogRedirected(this ILogger logger, string alias);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Information, Message = "Alias {Alias} not found for {Operation}")]
    public static partial void LogAliasNotFound(this ILogger logger, string alias, string operation);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Information, Message = "Deleted alias {Alias}")]
    public static partial void LogAliasDeleted(this ILogger logger, string alias);
}
