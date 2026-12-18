using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using UrlShortener.Api.Exceptions;
using UrlShortener.Api.Middleware;
using Xunit;

namespace UrlShortener.Tests;

public class GlobalExceptionMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_WhenClientDisconnects_DoesNotWriteAResponse()
    {
        var sut = new GlobalExceptionMiddleware(
            _ => throw new OperationCanceledException("client gone"),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cts.Token };
        var body = new MemoryStream();
        context.Response.Body = body;

        // A disconnect is not a server error: let the request end quietly.
        await sut.Invoking(s => s.InvokeAsync(context)).Should().NotThrowAsync();

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        body.Length.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_WhenResponseAlreadyStarted_DoesNotThrowOrOverwriteIt()
    {
        var sut = new GlobalExceptionMiddleware(
            _ => throw new InvalidAliasException("too late to change the response"),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var body = new MemoryStream();
        context.Response.Body = body;

        // The status and body are already on the wire; writing again would fail or corrupt them.
        await sut.Invoking(s => s.InvokeAsync(context)).Should().NotThrowAsync();

        body.Length.Should().Be(0);
    }

    [Fact]
    public async Task InvokeAsync_WhenDomainException_Returns400WithErrorEnvelope()
    {
        var sut = new GlobalExceptionMiddleware(
            _ => throw new InvalidAliasException("The alias is reserved."),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        var context = new DefaultHttpContext();
        var body = new MemoryStream();
        context.Response.Body = body;

        await sut.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        context.Response.ContentType.Should().Be("application/json");
        body.Position = 0;
        using var json = System.Text.Json.JsonDocument.Parse(body);
        json.RootElement.GetProperty("error").GetString().Should().Be("The alias is reserved.");
    }

    [Fact]
    public async Task InvokeAsync_WhenUnhandledException_Returns500WithGenericErrorEnvelope()
    {
        const string secret = "connection string: Data Source=/data/urlshortener.db";
        var sut = new GlobalExceptionMiddleware(
            _ => throw new InvalidOperationException(secret),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        var context = new DefaultHttpContext();
        var body = new MemoryStream();
        context.Response.Body = body;

        await sut.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        context.Response.ContentType.Should().Be("application/json");
        body.Position = 0;
        var text = await new StreamReader(body).ReadToEndAsync();
        using var json = System.Text.Json.JsonDocument.Parse(text);
        json.RootElement.GetProperty("error").GetString()
            .Should().Be("An unexpected error occurred. Please try again later.");
        // The exception detail goes to the log, never to the client.
        text.Should().NotContain(secret);
    }

    [Fact]
    public async Task InvokeAsync_WhenCancellationButClientStillConnected_Returns500()
    {
        // The `when (RequestAborted.IsCancellationRequested)` filter must not swallow a
        // cancellation that came from somewhere else, such as a timeout or a bug.
        var sut = new GlobalExceptionMiddleware(
            _ => throw new OperationCanceledException("internal timeout"),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        var context = new DefaultHttpContext();   // RequestAborted is not cancelled
        context.Response.Body = new MemoryStream();

        await sut.InvokeAsync(context);

        context.Response.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = StatusCodes.Status200OK;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = Stream.Null;
        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state) { }
        public void OnCompleted(Func<object, Task> callback, object state) { }
    }
}
