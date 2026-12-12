using TalebElm.Application.DTOs.External;
using TalebElm.Domain.Exceptions;
using TalebElm.Tests.Fakes;

namespace TalebElm.Tests.UnitTests;

public class FakeCodeforcesClientTests
{
    [Fact]
    public async Task GetUserProfileAsync_ReturnsCannedProfileCaseInsensitivelyAndNullWhenMissing()
    {
        var fake = new FakeCodeforcesClient()
            .WithProfile(new CodeforcesUser("Tourist", "Gennady", "ITMO", 3900, "legendary grandmaster"));

        var found = await fake.GetUserProfileAsync("tourist");
        var missing = await fake.GetUserProfileAsync("unknown_handle");

        Assert.NotNull(found);
        Assert.Equal("Tourist", found.Handle);
        Assert.Equal("Gennady", found.FirstName);
        Assert.Null(missing);
        Assert.Equal(["tourist", "unknown_handle"], fake.ProfileCalls);
    }

    [Fact]
    public async Task GetUserSubmissionsAsync_SupportsOneBasedPagingAndEmptyDefaults()
    {
        var submissions = Enumerable.Range(1, 5)
            .Select(i => new CodeforcesSubmission(
                Id: i,
                ContestId: 100 + i,
                Problem: new CodeforcesProblemInfo(100 + i, "A", $"Problem {i}", 800),
                Verdict: "OK",
                PassedTestCount: 10,
                CreationTimeSeconds: 1700000000 + i))
            .ToArray();

        var fake = new FakeCodeforcesClient().WithSubmissions("coder", submissions);

        var page1 = await fake.GetUserSubmissionsAsync("coder", from: 1, count: 2);
        var page2 = await fake.GetUserSubmissionsAsync("CODER", from: 3, count: 2);
        var page3 = await fake.GetUserSubmissionsAsync("coder", from: 5, count: 2);
        var pastEnd = await fake.GetUserSubmissionsAsync("coder", from: 6, count: 2);
        var unknown = await fake.GetUserSubmissionsAsync("nobody", from: 1, count: 10);

        Assert.Equal([1L, 2L], page1.Select(s => s.Id).ToArray());
        Assert.Equal([3L, 4L], page2.Select(s => s.Id).ToArray());
        Assert.Equal([5L], page3.Select(s => s.Id).ToArray());
        Assert.Empty(pastEnd);
        Assert.Empty(unknown);
        Assert.Equal(5, fake.SubmissionCalls.Count);
    }

    [Fact]
    public async Task OutageSimulation_ThrowsExternalServiceUnavailableAndCanBeCleared()
    {
        var fake = new FakeCodeforcesClient()
            .WithProfile(new CodeforcesUser("tourist", null, null, null, null))
            .SimulateOutage("CF down");

        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetUserProfileAsync("tourist"));
        await Assert.ThrowsAsync<ExternalServiceUnavailableException>(() => fake.GetUserSubmissionsAsync("tourist", 1, 10));

        fake.ClearOutage();

        Assert.NotNull(await fake.GetUserProfileAsync("tourist"));
        Assert.Empty(await fake.GetUserSubmissionsAsync("tourist", 1, 10));
    }

    [Fact]
    public async Task Operations_HonorCancellationToken()
    {
        var fake = new FakeCodeforcesClient();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.GetUserProfileAsync("tourist", cts.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.GetUserSubmissionsAsync("tourist", 1, 10, cts.Token));
        Assert.Empty(fake.ProfileCalls);
        Assert.Empty(fake.SubmissionCalls);
    }
}
