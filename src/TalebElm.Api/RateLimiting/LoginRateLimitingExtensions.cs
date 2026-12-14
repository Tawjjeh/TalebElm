using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace TalebElm.Api.RateLimiting;

public static class LoginRateLimitingExtensions
{
    public static IServiceCollection AddLoginRateLimiting(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<LoginRateLimitOptions>()
            .Bind(configuration.GetSection(LoginRateLimitOptions.SectionName))
            .Validate(
                options => options.PermitLimit is > 0 and <= LoginRateLimitOptions.MaxPermitLimit,
                $"{LoginRateLimitOptions.SectionName}:PermitLimit must be between 1 and {LoginRateLimitOptions.MaxPermitLimit}.")
            .Validate(
                options => options.WindowSeconds is > 0 and <= LoginRateLimitOptions.MaxWindowSeconds,
                $"{LoginRateLimitOptions.SectionName}:WindowSeconds must be between 1 and {LoginRateLimitOptions.MaxWindowSeconds}.")
            .Validate(
                options => options.MaxBodyBytes is > 0 and <= LoginRateLimitOptions.MaxAllowedBodyBytes,
                $"{LoginRateLimitOptions.SectionName}:MaxBodyBytes must be between 1 and {LoginRateLimitOptions.MaxAllowedBodyBytes}.")
            .Validate(
                options => options.MaxEmailLength is > 0 and <= LoginRateLimitOptions.MaxAllowedEmailLength,
                $"{LoginRateLimitOptions.SectionName}:MaxEmailLength must be between 1 and {LoginRateLimitOptions.MaxAllowedEmailLength}.")
            .ValidateOnStart();

        services
            .AddOptions<CodeforcesHandleVerificationRateLimitOptions>()
            .Bind(configuration.GetSection(CodeforcesHandleVerificationRateLimitOptions.SectionName))
            .Validate(
                options => options.PermitLimit is > 0 and <= CodeforcesHandleVerificationRateLimitOptions.MaxPermitLimit,
                $"{CodeforcesHandleVerificationRateLimitOptions.SectionName}:PermitLimit must be between 1 and {CodeforcesHandleVerificationRateLimitOptions.MaxPermitLimit}.")
            .Validate(
                options => options.WindowSeconds is > 0 and <= CodeforcesHandleVerificationRateLimitOptions.MaxWindowSeconds,
                $"{CodeforcesHandleVerificationRateLimitOptions.SectionName}:WindowSeconds must be between 1 and {CodeforcesHandleVerificationRateLimitOptions.MaxWindowSeconds}.")
            .ValidateOnStart();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            options.AddPolicy<string>(LoginRateLimitOptions.PolicyName, httpContext =>
            {
                var limits = httpContext.RequestServices
                    .GetRequiredService<IOptions<LoginRateLimitOptions>>()
                    .Value;

                return RateLimitPartition.GetFixedWindowLimiter(
                    BuildPartitionKey(httpContext),
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.PermitLimit,
                        Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });

            options.AddPolicy<string>(CodeforcesHandleVerificationRateLimitOptions.PolicyName, httpContext =>
            {
                var limits = httpContext.RequestServices
                    .GetRequiredService<IOptions<CodeforcesHandleVerificationRateLimitOptions>>()
                    .Value;

                return RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "anonymous",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = limits.PermitLimit,
                        Window = TimeSpan.FromSeconds(limits.WindowSeconds),
                        QueueLimit = 0,
                        AutoReplenishment = true
                    });
            });

            options.OnRejected = (context, _) =>
            {
                var services = context.HttpContext.RequestServices;
                var windowSeconds = context.HttpContext.Request.Path.StartsWithSegments("/api/users/me/external-accounts/codeforces/verify")
                    ? services.GetRequiredService<IOptions<CodeforcesHandleVerificationRateLimitOptions>>().Value.WindowSeconds
                    : services.GetRequiredService<IOptions<LoginRateLimitOptions>>().Value.WindowSeconds;

                var retryAfter = TimeSpan.FromSeconds(windowSeconds);
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var leaseRetryAfter))
                    retryAfter = leaseRetryAfter;

                var retryAfterSeconds = Math.Max(
                    1,
                    (int)Math.Ceiling(retryAfter.TotalSeconds));

                context.HttpContext.Response.Headers["Retry-After"] =
                    retryAfterSeconds.ToString(CultureInfo.InvariantCulture);

                return ValueTask.CompletedTask;
            };
        });

        return services;
    }

    private static string BuildPartitionKey(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (address is not null && address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        var clientIp = address?.ToString() ?? "unknown";
        var normalizedEmail = context.Items.TryGetValue(
            LoginRateLimitKeyMiddleware.EmailItemKey,
            out var email) && email is string value
                ? value
                : string.Empty;

        return string.Concat(clientIp, "\n", normalizedEmail);
    }
}
