using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TalebElm.Application.DTOs.External;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Exceptions;

namespace TalebElm.Infrastructure.Services;

/// <summary>
/// Typed HTTP client that exchanges a GitHub OAuth code for the user's immutable numeric
/// id and login, discarding the access token immediately without persisting or logging it.
/// </summary>
public sealed class GitHubOAuthClient : IGitHubOAuthClient
{
    private const string UserAgent = "TalebElm";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly GitHubOAuthOptions _options;
    private readonly ILogger<GitHubOAuthClient> _logger;

    public GitHubOAuthClient(
        HttpClient httpClient,
        IOptions<GitHubOAuthOptions> options,
        ILogger<GitHubOAuthClient>? logger = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger ?? NullLogger<GitHubOAuthClient>.Instance;

        if (_options.TimeoutSeconds > 0)
            _httpClient.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
    }

    public async Task<GitHubUser> ExchangeCodeForUserAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ValidationException("Authorization code is required.");

        if (string.IsNullOrWhiteSpace(_options.ClientId) || string.IsNullOrWhiteSpace(_options.ClientSecret))
            throw new ExternalServiceUnavailableException("GitHub OAuth is not configured.");

        var accessToken = await ExchangeCodeForAccessTokenAsync(code, ct);
        return await FetchAuthenticatedUserAsync(accessToken, ct);
    }

    private async Task<string> ExchangeCodeForAccessTokenAsync(string code, CancellationToken ct)
    {
        var formFields = new List<KeyValuePair<string, string>>
        {
            new("client_id", _options.ClientId),
            new("client_secret", _options.ClientSecret),
            new("code", code)
        };

        if (!string.IsNullOrWhiteSpace(_options.CallbackUri))
            formFields.Add(new("redirect_uri", _options.CallbackUri));

        using var request = new HttpRequestMessage(HttpMethod.Post, _options.TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(formFields)
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd(UserAgent);

        using var response = await SendAsync(request, "token exchange", ct);
        var payload = await ReadJsonAsync<TokenExchangePayload>(response, "token exchange", ct);

        if (payload is null)
            throw new ExternalServiceUnavailableException("GitHub OAuth token exchange returned an empty response.");

        if (!string.IsNullOrWhiteSpace(payload.Error))
        {
            if (string.Equals(payload.Error, "bad_verification_code", StringComparison.OrdinalIgnoreCase))
                throw new ValidationException("The GitHub authorization code is invalid or expired.");

            _logger.LogWarning("GitHub OAuth token exchange returned error code {ErrorCode}.", payload.Error);
            throw new ExternalServiceUnavailableException("GitHub OAuth token exchange failed.");
        }

        if (string.IsNullOrWhiteSpace(payload.AccessToken))
            throw new ExternalServiceUnavailableException("GitHub OAuth token exchange did not return an access token.");

        return payload.AccessToken;
    }

    private async Task<GitHubUser> FetchAuthenticatedUserAsync(string accessToken, CancellationToken ct)
    {
        // Attach the short-lived token to this request only so it never lingers on HttpClient defaults.
        using var request = new HttpRequestMessage(HttpMethod.Get, _options.UserEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.ParseAdd(UserAgent);

        using var response = await SendAsync(request, "user profile", ct);
        var user = await ReadJsonAsync<GitHubUser>(response, "user profile", ct);

        if (user is null || user.Id <= 0 || string.IsNullOrWhiteSpace(user.Login))
            throw new ExternalServiceUnavailableException("GitHub returned an invalid user profile response.");

        return user;
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        string operationName,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            var response = await _httpClient.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return response;

            var statusCode = (int)response.StatusCode;
            response.Dispose();
            _logger.LogWarning("GitHub OAuth {Operation} failed with HTTP {StatusCode}.", operationName, statusCode);
            throw new ExternalServiceUnavailableException(
                $"GitHub OAuth {operationName} failed with status code {statusCode}.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("GitHub OAuth {Operation} failed due to a network error.", operationName);
            throw new ExternalServiceUnavailableException("GitHub OAuth service is unavailable.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("GitHub OAuth {Operation} timed out.", operationName);
            throw new ExternalServiceUnavailableException("GitHub OAuth request timed out.", ex);
        }
    }

    private static async Task<T?> ReadJsonAsync<T>(
        HttpResponseMessage response,
        string operationName,
        CancellationToken ct) where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
        }
        catch (JsonException ex)
        {
            throw new ExternalServiceUnavailableException($"GitHub OAuth {operationName} returned malformed JSON.", ex);
        }
        catch (NotSupportedException ex)
        {
            throw new ExternalServiceUnavailableException($"GitHub OAuth {operationName} returned an unsupported media type.", ex);
        }
    }

    private sealed record TokenExchangePayload(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("error")] string? Error,
        [property: JsonPropertyName("error_description")] string? ErrorDescription);
}
