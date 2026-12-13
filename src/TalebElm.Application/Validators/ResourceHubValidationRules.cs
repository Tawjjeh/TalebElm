using System.Text.RegularExpressions;

namespace TalebElm.Application.Validators;

internal static partial class ResourceHubValidationRules
{
    public static bool BeValidHttpUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return true;

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    public static bool BeValidSlug(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return false;

        return SlugRegex().IsMatch(slug.Trim());
    }

    [GeneratedRegex("^[a-zA-Z0-9]+(?:-[a-zA-Z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();
}
