using TalebElm.Application.DTOs.External;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Exceptions;

namespace TalebElm.Tests.Fakes;

/// <summary>
/// Offline test double for <see cref="ICodeforcesClient"/> (Decision 30).
/// Supports canned profiles, 1-based paged submissions, not-found defaults,
/// cancellation honoring, call recording, and simulated outages.
/// </summary>
public sealed class FakeCodeforcesClient : ICodeforcesClient
{
    private readonly Dictionary<string, CodeforcesUser> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<CodeforcesSubmission>> _submissions = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _profileCalls = [];
    private readonly List<(string Handle, int From, int Count)> _submissionCalls = [];

    private Exception? _profileFailure;
    private Exception? _submissionsFailure;

    public IReadOnlyList<string> ProfileCalls => _profileCalls;
    public IReadOnlyList<(string Handle, int From, int Count)> SubmissionCalls => _submissionCalls;

    public FakeCodeforcesClient WithProfile(CodeforcesUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        _profiles[user.Handle] = user;
        return this;
    }

    public FakeCodeforcesClient WithSubmissions(string handle, IEnumerable<CodeforcesSubmission> submissions)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(handle);
        ArgumentNullException.ThrowIfNull(submissions);
        _submissions[handle] = submissions.ToList();
        return this;
    }

    public FakeCodeforcesClient WithSubmissions(string handle, params CodeforcesSubmission[] submissions)
        => WithSubmissions(handle, (IEnumerable<CodeforcesSubmission>)submissions);

    public FakeCodeforcesClient SimulateOutage(string message = "Simulated Codeforces outage.")
    {
        var failure = new ExternalServiceUnavailableException(message);
        _profileFailure = failure;
        _submissionsFailure = failure;
        return this;
    }

    public FakeCodeforcesClient SimulateProfileOutage(string message = "Simulated Codeforces user.info outage.")
    {
        _profileFailure = new ExternalServiceUnavailableException(message);
        return this;
    }

    public FakeCodeforcesClient SimulateSubmissionsOutage(string message = "Simulated Codeforces user.status outage.")
    {
        _submissionsFailure = new ExternalServiceUnavailableException(message);
        return this;
    }

    public FakeCodeforcesClient ClearOutage()
    {
        _profileFailure = null;
        _submissionsFailure = null;
        return this;
    }

    public Task<CodeforcesUser?> GetUserProfileAsync(string handle, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(handle))
            throw new ArgumentException("Handle must not be empty.", nameof(handle));

        _profileCalls.Add(handle);

        if (_profileFailure is not null)
            return Task.FromException<CodeforcesUser?>(_profileFailure);

        _profiles.TryGetValue(handle, out var user);
        return Task.FromResult<CodeforcesUser?>(user);
    }

    public Task<IReadOnlyList<CodeforcesSubmission>> GetUserSubmissionsAsync(
        string handle,
        int from,
        int count,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(handle))
            throw new ArgumentException("Handle must not be empty.", nameof(handle));
        if (from < 1)
            throw new ArgumentOutOfRangeException(nameof(from), from, "from must be at least 1.");
        if (count is < 1 or > 10000)
            throw new ArgumentOutOfRangeException(nameof(count), count, "count must be between 1 and 10000.");

        _submissionCalls.Add((handle, from, count));

        if (_submissionsFailure is not null)
            return Task.FromException<IReadOnlyList<CodeforcesSubmission>>(_submissionsFailure);

        if (!_submissions.TryGetValue(handle, out var all) || from > all.Count)
            return Task.FromResult<IReadOnlyList<CodeforcesSubmission>>([]);

        var page = all
            .Skip(from - 1)
            .Take(count)
            .ToList();

        return Task.FromResult<IReadOnlyList<CodeforcesSubmission>>(page);
    }
}
