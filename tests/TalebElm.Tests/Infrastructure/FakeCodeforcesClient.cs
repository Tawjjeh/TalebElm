using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;

namespace TalebElm.Tests.Infrastructure;

/// <summary>
/// Hand-written fake for <see cref="ICodeforcesClient"/>. Never touches the network.
/// Simulate an outage with <see cref="ProfileException"/>, not with a null profile.
/// </summary>
public sealed class FakeCodeforcesClient : ICodeforcesClient
{
    public CodeforcesUser? Profile { get; set; }
    public Exception? ProfileException { get; set; }
    public int ProfileCallCount { get; private set; }
    public string? LastHandle { get; private set; }

    public Task<CodeforcesUser?> GetUserProfileAsync(string handle, CancellationToken cancellationToken = default)
    {
        ProfileCallCount++;
        LastHandle = handle;

        if (ProfileException is not null)
            throw ProfileException;

        return Task.FromResult(Profile);
    }

    public Task<IReadOnlyList<CodeforcesSubmission>> GetUserSubmissionsAsync(
        string handle, int from, int count, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Profile verification must not read submissions.");
}
