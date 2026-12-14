namespace TalebElm.Api.RateLimiting;

public sealed class CodeforcesHandleVerificationRateLimitOptions
{
    public const string SectionName = "CodeforcesHandleVerificationRateLimit";
    public const string PolicyName = "CodeforcesHandleVerification";
    public const int MaxPermitLimit = 10_000;
    public const int MaxWindowSeconds = 86_400;

    public int PermitLimit { get; set; } = 5;
    public int WindowSeconds { get; set; } = 60;
}
