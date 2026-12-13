using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TalebElm.Api.RateLimiting;

namespace TalebElm.Tests.UnitTests;

public class LoginRateLimitOptionsTests
{
    [Fact]
    public void DefaultConfiguration_UsesFiveAttemptsPerMinute()
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))
            .Build();

        var options = configuration
            .GetSection(LoginRateLimitOptions.SectionName)
            .Get<LoginRateLimitOptions>();

        Assert.NotNull(options);
        Assert.Equal(5, options.PermitLimit);
        Assert.Equal(60, options.WindowSeconds);
        Assert.Equal(16 * 1024, options.MaxBodyBytes);
        Assert.Equal(256, options.MaxEmailLength);
    }

    [Theory]
    [InlineData("PermitLimit", "0")]
    [InlineData("PermitLimit", "10001")]
    [InlineData("WindowSeconds", "0")]
    [InlineData("WindowSeconds", "86401")]
    [InlineData("MaxBodyBytes", "0")]
    [InlineData("MaxBodyBytes", "1048577")]
    [InlineData("MaxEmailLength", "0")]
    [InlineData("MaxEmailLength", "257")]
    public void InvalidConfiguration_FailsValidation(string key, string value)
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
            Resolve((key, value)));

        Assert.Contains(LoginRateLimitOptions.SectionName, exception.Message);
    }

    private static LoginRateLimitOptions Resolve((string Key, string Value) overrides)
    {
        var values = new Dictionary<string, string?>
        {
            [$"{LoginRateLimitOptions.SectionName}:PermitLimit"] = "5",
            [$"{LoginRateLimitOptions.SectionName}:WindowSeconds"] = "60",
            [$"{LoginRateLimitOptions.SectionName}:MaxBodyBytes"] = "16384",
            [$"{LoginRateLimitOptions.SectionName}:MaxEmailLength"] = "256"
        };
        values[$"{LoginRateLimitOptions.SectionName}:{overrides.Key}"] = overrides.Value;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLoginRateLimiting(configuration);

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<LoginRateLimitOptions>>().Value;
    }
}
