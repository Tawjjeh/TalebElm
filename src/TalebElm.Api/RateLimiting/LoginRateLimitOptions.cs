namespace TalebElm.Api.RateLimiting;

public sealed class LoginRateLimitOptions
{
    public const string SectionName = "LoginRateLimit";
    public const string PolicyName = "login";
    public const int MaxPermitLimit = 10_000;
    public const int MaxWindowSeconds = 86_400;
    public const int MaxAllowedBodyBytes = 1_048_576;
    public const int MaxAllowedEmailLength = 256;

    public int PermitLimit { get; set; } = 5;

    public int WindowSeconds { get; set; } = 60;

    public int MaxBodyBytes { get; set; } = 16 * 1024;

    public int MaxEmailLength { get; set; } = 256;
}
