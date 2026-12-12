using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using IpAddress = System.Net.IPAddress;
using IpNetwork = System.Net.IPNetwork;

namespace TalebElm.Api.Networking;

public static class TrustedProxyExtensions
{
    private const int MaxForwardLimit = 10;

    public static IServiceCollection AddTrustedProxyForwardedHeaders(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddOptions<TrustedProxyOptions>()
            .Bind(configuration.GetSection(TrustedProxyOptions.SectionName))
            .Validate(
                options => !options.Enabled
                    || (options.KnownProxies?.Length ?? 0)
                    + (options.KnownNetworks?.Length ?? 0) > 0,
                $"{TrustedProxyOptions.SectionName}: when enabled, at least one trusted proxy or network is required.")
            .Validate(
                options => options.KnownProxies?.All(IsValidProxy) ?? true,
                $"{TrustedProxyOptions.SectionName}:KnownProxies contains an invalid IP address.")
            .Validate(
                options => options.KnownNetworks?.All(IsValidNetwork) ?? true,
                $"{TrustedProxyOptions.SectionName}:KnownNetworks contains an invalid network.")
            .Validate(
                options => options.ForwardLimit is > 0 and <= MaxForwardLimit,
                $"{TrustedProxyOptions.SectionName}:ForwardLimit must be between 1 and {MaxForwardLimit}.")
            .ValidateOnStart();

        services
            .AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<TrustedProxyOptions>>((forwarded, trusted) =>
            {
                var options = trusted.Value;
                if (!options.Enabled)
                    return;

                forwarded.ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                forwarded.ForwardLimit = options.ForwardLimit;

                forwarded.KnownProxies.Clear();
                forwarded.KnownIPNetworks.Clear();

                foreach (var proxy in options.KnownProxies)
                {
                    if (IpAddress.TryParse(proxy.Trim(), out var address))
                        forwarded.KnownProxies.Add(address);
                }

                foreach (var network in options.KnownNetworks)
                {
                    if (IpNetwork.TryParse(network.Trim(), out var parsed))
                        forwarded.KnownIPNetworks.Add(parsed);
                }
            });

        return services;
    }

    public static IApplicationBuilder UseTrustedProxyForwardedHeaders(
        this IApplicationBuilder app)
    {
        var options = app.ApplicationServices
            .GetRequiredService<IOptions<TrustedProxyOptions>>()
            .Value;

        if (options.Enabled)
            app.UseForwardedHeaders();

        return app;
    }

    private static bool IsValidProxy(string value)
        => IpAddress.TryParse(value.Trim(), out _);

    private static bool IsValidNetwork(string value)
        => IpNetwork.TryParse(value.Trim(), out _);
}
