using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TalebElm.Api.RateLimiting;

public sealed class LoginRateLimitKeyMiddleware(
    RequestDelegate next,
    IOptions<LoginRateLimitOptions> options)
{
    public const string EmailItemKey = "TalebElm.LoginRateLimit.Email";

    private const string LoginPath = "/api/auth/login";
    private const int ReadBufferSize = 4096;

    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        MaxDepth = 16
    };

    private readonly LoginRateLimitOptions _options = options.Value;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsLoginRequest(context.Request))
        {
            await next(context);
            return;
        }

        var normalizedEmail = await TryReadEmailAsync(context);
        if (normalizedEmail is null)
            return;

        context.Items[EmailItemKey] = normalizedEmail;
        await next(context);
    }

    private async Task<string?> TryReadEmailAsync(HttpContext context)
    {
        var maxBodyBytes = _options.MaxBodyBytes;
        if (context.Request.ContentLength is long contentLength
            && contentLength > maxBodyBytes)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            return null;
        }

        var capacity = context.Request.ContentLength is long length
            ? (int)Math.Min(length, maxBodyBytes)
            : 0;
        using var buffer = new MemoryStream(capacity);
        var readBuffer = new byte[Math.Min(ReadBufferSize, maxBodyBytes + 1)];

        try
        {
            while (true)
            {
                var remaining = maxBodyBytes + 1 - (int)buffer.Length;
                var read = await context.Request.Body.ReadAsync(
                    readBuffer.AsMemory(0, Math.Min(readBuffer.Length, remaining)),
                    context.RequestAborted);

                if (read == 0)
                    break;

                buffer.Write(readBuffer, 0, read);
                if (buffer.Length > maxBodyBytes)
                {
                    context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
                    return null;
                }
            }
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (IOException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return null;
        }

        var body = buffer.ToArray();
        context.Request.Body = new MemoryStream(body, writable: false);
        context.Request.ContentLength = body.Length;

        return ExtractNormalizedEmail(body);
    }

    private string ExtractNormalizedEmail(byte[] body)
    {
        if (body.Length == 0)
            return string.Empty;

        try
        {
            using var document = JsonDocument.Parse(body, DocumentOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return string.Empty;

            string? email = null;
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!property.Name.Equals("email", StringComparison.OrdinalIgnoreCase))
                    continue;

                email = property.Value.ValueKind == JsonValueKind.String
                    ? property.Value.GetString()
                    : null;
            }

            if (string.IsNullOrWhiteSpace(email))
                return string.Empty;

            var normalized = email.Trim();
            return normalized.Length <= _options.MaxEmailLength
                ? normalized.ToLowerInvariant()
                : string.Empty;
        }
        catch (JsonException)
        {
            return string.Empty;
        }
    }

    private static bool IsLoginRequest(HttpRequest request)
    {
        if (!HttpMethods.IsPost(request.Method))
            return false;

        var path = request.Path.Value;
        return path is not null
            && path.TrimEnd('/').Equals(LoginPath, StringComparison.OrdinalIgnoreCase);
    }
}
