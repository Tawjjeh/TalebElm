namespace TalebElm.Api.Networking;

public sealed class TrustedProxyOptions
{
    public const string SectionName = "TrustedProxies";

    public bool Enabled { get; set; }

    public string[] KnownProxies { get; set; } = [];

    public string[] KnownNetworks { get; set; } = [];

    public int ForwardLimit { get; set; } = 1;
}
