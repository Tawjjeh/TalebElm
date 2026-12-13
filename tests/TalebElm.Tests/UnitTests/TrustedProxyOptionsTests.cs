using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TalebElm.Api.Networking;

namespace TalebElm.Tests.UnitTests;

public class TrustedProxyOptionsTests
{
    [Fact]
    public void DisabledWithoutTrustedProxy_PassesValidation()
    {
        var options = ResolveTrusted(("Enabled", "false"));

        Assert.False(options.Enabled);
    }

    [Fact]
    public void EnabledWithoutTrustedProxy_FailsValidation()
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
            ResolveTrusted(("Enabled", "true")));

        Assert.Contains(TrustedProxyOptions.SectionName, exception.Message);
    }

    [Theory]
    [InlineData("KnownProxies:0", "not-an-ip")]
    [InlineData("KnownNetworks:0", "not-a-network")]
    [InlineData("ForwardLimit", "0")]
    [InlineData("ForwardLimit", "11")]
    public void InvalidConfiguration_FailsValidation(string key, string value)
    {
        var exception = Assert.Throws<OptionsValidationException>(() =>
            ResolveTrusted(
                ("Enabled", "true"),
                ("KnownProxies:0", "127.0.0.1"),
                (key, value)));

        Assert.Contains(TrustedProxyOptions.SectionName, exception.Message);
    }

    [Fact]
    public void EnabledConfiguration_ReplacesDefaultProxiesAndNetworks()
    {
        using var provider = BuildProvider(
            ("Enabled", "true"),
            ("KnownProxies:0", "127.0.0.1"),
            ("KnownNetworks:0", "10.0.0.0/8"),
            ("ForwardLimit", "2"));

        var options = provider.GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;

        Assert.Equal(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            options.ForwardedHeaders);
        Assert.Equal(2, options.ForwardLimit);
        Assert.Single(options.KnownProxies);
        Assert.Equal("127.0.0.1", options.KnownProxies[0].ToString());
        Assert.Single(options.KnownIPNetworks);
        Assert.Equal("10.0.0.0/8", options.KnownIPNetworks[0].ToString());
    }

    private static TrustedProxyOptions ResolveTrusted(
        params (string Key, string Value)[] values)
    {
        using var provider = BuildProvider(values);
        return provider.GetRequiredService<IOptions<TrustedProxyOptions>>().Value;
    }

    private static ServiceProvider BuildProvider(params (string Key, string Value)[] values)
    {
        var configurationValues = new Dictionary<string, string?>();
        foreach (var (key, value) in values)
            configurationValues[$"{TrustedProxyOptions.SectionName}:{key}"] = value;

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configurationValues)
            .Build();

        var services = new ServiceCollection();
        services.AddTrustedProxyForwardedHeaders(configuration);
        return services.BuildServiceProvider();
    }
}
