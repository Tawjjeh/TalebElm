using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using TalebElm.Api.RateLimiting;

namespace TalebElm.Tests.UnitTests;

public class LoginRateLimitKeyMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_LoginRequest_ReplaysBodyAndStoresNormalizedEmail()
    {
        const string body = """{"email":" Student@Example.Test ","password":"Password1"}""";
        var context = CreateLoginContext(body);
        string? observedBody = null;

        var middleware = new LoginRateLimitKeyMiddleware(
            async ctx =>
            {
                using var reader = new StreamReader(
                    ctx.Request.Body,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    bufferSize: 1024,
                    leaveOpen: true);
                observedBody = await reader.ReadToEndAsync();
            },
            Options.Create(new LoginRateLimitOptions()));

        await middleware.InvokeAsync(context);

        Assert.Equal(body, observedBody);
        Assert.Equal(Encoding.UTF8.GetByteCount(body), context.Request.ContentLength);
        Assert.Equal("student@example.test", context.Items[LoginRateLimitKeyMiddleware.EmailItemKey]);
    }

    [Fact]
    public async Task InvokeAsync_ContentLengthAboveLimit_Returns413WithoutCallingNext()
    {
        var context = CreateLoginContext("""{"email":"student@example.test"}""");
        context.Request.ContentLength = new LoginRateLimitOptions().MaxBodyBytes + 1;
        var nextCalled = false;

        var middleware = new LoginRateLimitKeyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new LoginRateLimitOptions()));

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_ChunkedBodyAboveLimit_Returns413WithoutCallingNext()
    {
        var context = CreateLoginContext(new string('x', new LoginRateLimitOptions().MaxBodyBytes + 1));
        context.Request.ContentLength = null;
        var nextCalled = false;

        var middleware = new LoginRateLimitKeyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new LoginRateLimitOptions()));

        await middleware.InvokeAsync(context);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_MalformedJson_UsesEmptyEmailPartition()
    {
        var context = CreateLoginContext("{ not-json");
        var nextCalled = false;

        var middleware = new LoginRateLimitKeyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new LoginRateLimitOptions()));

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal(string.Empty, context.Items[LoginRateLimitKeyMiddleware.EmailItemKey]);
    }

    [Fact]
    public async Task InvokeAsync_EmailAboveLimit_UsesEmptyEmailPartition()
    {
        var email = new string('a', LoginRateLimitOptions.MaxAllowedEmailLength + 1);
        var context = CreateLoginContext($$"""{"email":"{{email}}","password":"Password1"}""");
        var nextCalled = false;

        var middleware = new LoginRateLimitKeyMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            Options.Create(new LoginRateLimitOptions()));

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Equal(string.Empty, context.Items[LoginRateLimitKeyMiddleware.EmailItemKey]);
    }

    private static DefaultHttpContext CreateLoginContext(string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/api/auth/login";
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = bytes.Length;
        context.Request.Body = new MemoryStream(bytes);
        return context;
    }
}
