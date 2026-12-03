using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TalebElm.Infrastructure.Authentication;

namespace TalebElm.Tests.UnitTests;

public class JwtOptionsValidationTests
{
    [Fact]
    public void MissingKey_FailsValidation()
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            Resolve(ValidValues(("Jwt:Key", null)));
        });

        Assert.Contains(nameof(JwtOptions.Key), exception.Message);
    }

    [Fact]
    public void ShortKey_FailsValidation()
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            Resolve(ValidValues(("Jwt:Key", new string('a', 31))));
        });

        Assert.Contains(nameof(JwtOptions.Key), exception.Message);
    }

    [Fact]
    public void KeyOfExactly32Characters_PassesValidation()
    {
        var key = new string('a', 32);

        var options = Resolve(ValidValues(("Jwt:Key", key)));

        Assert.Equal(key, options.Key);
    }

    [Fact]
    public void AccessTokenMinutesZero_FailsValidation()
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
        {
            Resolve(ValidValues(("Jwt:AccessTokenMinutes", "0")));
        });

        Assert.Contains(nameof(JwtOptions.AccessTokenMinutes), exception.Message);
    }

    private static JwtOptions Resolve(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();

        var services = new ServiceCollection();
        services
            .AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations();

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<JwtOptions>>().Value;
    }

    private static Dictionary<string, string?> ValidValues(
        params (string Key, string? Value)[] overrides)
    {
        var values = new Dictionary<string, string?>
        {
            ["Jwt:Key"] = new string('a', 32),
            ["Jwt:Issuer"] = "TalebElm",
            ["Jwt:Audience"] = "TalebElm.Api",
            ["Jwt:AccessTokenMinutes"] = "60",
            ["Jwt:ClockSkewSeconds"] = "0"
        };

        foreach (var (key, value) in overrides)
        {
            values[key] = value;
        }

        return values;
    }
}
