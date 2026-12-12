using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Application.Services.Concrete;

public sealed class GitHubOAuthStateStore : IGitHubOAuthStateStore
{
    private const int NonceByteCount = 16;
    private readonly IOptions<GitHubOAuthOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _signingKey;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _activeNonces = new(StringComparer.Ordinal);

    public GitHubOAuthStateStore(IOptions<GitHubOAuthOptions> options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;

        var configuredKey = options.Value.StateSigningKey;
        _signingKey = string.IsNullOrWhiteSpace(configuredKey)
            ? RandomNumberGenerator.GetBytes(32)
            : SHA256.HashData(Encoding.UTF8.GetBytes(configuredKey));
    }

    public string CreateState(Guid userId)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User id must not be empty.", nameof(userId));

        var now = _timeProvider.GetUtcNow();
        PruneExpired(now);

        var lifetimeMinutes = _options.Value.StateLifetimeMinutes > 0
            ? _options.Value.StateLifetimeMinutes
            : 10;
        var expiresAt = now.AddMinutes(lifetimeMinutes);

        Span<byte> nonceBytes = stackalloc byte[NonceByteCount];
        RandomNumberGenerator.Fill(nonceBytes);
        var nonce = Convert.ToHexString(nonceBytes).ToLowerInvariant();
        nonceBytes.Clear();

        _activeNonces[nonce] = expiresAt;

        var payload = $"{userId:N}|{nonce}|{expiresAt.ToUnixTimeSeconds()}";
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var signature = HMACSHA256.HashData(_signingKey, payloadBytes);

        return $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(signature)}";
    }

    public bool TryConsumeState(string? state, out Guid userId)
    {
        userId = Guid.Empty;

        if (string.IsNullOrWhiteSpace(state))
            return false;

        var dotIndex = state.IndexOf('.');
        if (dotIndex <= 0 || dotIndex != state.LastIndexOf('.') || dotIndex == state.Length - 1)
            return false;

        var payloadPart = state[..dotIndex];
        var signaturePart = state[(dotIndex + 1)..];

        if (!TryBase64UrlDecode(payloadPart, out var payloadBytes)
            || !TryBase64UrlDecode(signaturePart, out var providedSignature))
        {
            return false;
        }

        var expectedSignature = HMACSHA256.HashData(_signingKey, payloadBytes);
        if (providedSignature.Length != expectedSignature.Length
            || !CryptographicOperations.FixedTimeEquals(providedSignature, expectedSignature))
        {
            return false;
        }

        var payload = Encoding.UTF8.GetString(payloadBytes);
        var parts = payload.Split('|');
        if (parts.Length != 3)
            return false;

        if (!Guid.TryParseExact(parts[0], "N", out var parsedUserId) || parsedUserId == Guid.Empty)
            return false;

        var nonce = parts[1];
        if (string.IsNullOrWhiteSpace(nonce))
            return false;

        if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var expiresAtUnix))
            return false;

        var now = _timeProvider.GetUtcNow();
        var signedExpiresAt = DateTimeOffset.FromUnixTimeSeconds(expiresAtUnix);

        if (!_activeNonces.TryRemove(nonce, out var recordedExpiresAt))
            return false;

        if (now > signedExpiresAt || now > recordedExpiresAt)
            return false;

        userId = parsedUserId;
        return true;
    }

    private void PruneExpired(DateTimeOffset now)
    {
        foreach (var entry in _activeNonces)
        {
            if (entry.Value < now)
                _activeNonces.TryRemove(entry.Key, out _);
        }
    }

    private static string Base64UrlEncode(byte[] bytes)
        => Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static bool TryBase64UrlDecode(string input, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(input))
            return false;

        var normalized = input.Replace('-', '+').Replace('_', '/');
        var padding = (4 - (normalized.Length % 4)) % 4;
        if (padding > 0)
            normalized += new string('=', padding);

        try
        {
            var decoded = Convert.FromBase64String(normalized);
            if (!string.Equals(Base64UrlEncode(decoded), input, StringComparison.Ordinal))
                return false;

            bytes = decoded;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
