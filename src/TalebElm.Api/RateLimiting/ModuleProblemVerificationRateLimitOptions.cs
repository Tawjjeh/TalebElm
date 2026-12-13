namespace TalebElm.Api.RateLimiting;

public sealed class ModuleProblemVerificationRateLimitOptions
{
    public const string SectionName = "ModuleProblemVerificationRateLimit";
    public const string PolicyName = "ModuleProblemVerification";
    public const int MaxPermitLimit = 10_000;
    public const int MaxWindowSeconds = 86_400;

    public int PermitLimit { get; set; } = 5;
    public int WindowSeconds { get; set; } = 60;
}
