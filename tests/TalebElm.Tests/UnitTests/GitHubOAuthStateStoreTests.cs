using Microsoft.Extensions.Options;
using TalebElm.Application.Options;
using TalebElm.Application.Services.Concrete;

namespace TalebElm.Tests.UnitTests;

public class GitHubOAuthStateStoreTests
{
    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private static GitHubOAuthStateStore CreateStore(TimeProvider timeProvider, string signingKey = "test-signing-key-1234567890")
        => new(
            Microsoft.Extensions.Options.Options.Create(new GitHubOAuthOptions
            {
                StateSigningKey = signingKey,
                StateLifetimeMinutes = 10
            }),
            timeProvider);

    [Fact]
    public void CreateAndConsume_ValidState_SucceedsOnceAndRejectsReplay()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var store = CreateStore(clock);
        var expectedUserId = Guid.NewGuid();

        var state = store.CreateState(expectedUserId);

        Assert.True(store.TryConsumeState(state, out var actualUserId));
        Assert.Equal(expectedUserId, actualUserId);

        // Second attempt with the same state must be rejected (single-use).
        Assert.False(store.TryConsumeState(state, out var replayUserId));
        Assert.Equal(Guid.Empty, replayUserId);
    }

    [Fact]
    public void TryConsumeState_AfterTenMinuteExpiry_ReturnsFalse()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var store = CreateStore(clock);

        var state = store.CreateState(Guid.NewGuid());

        clock.UtcNow = clock.UtcNow.AddMinutes(10).AddSeconds(1);

        Assert.False(store.TryConsumeState(state, out _));
    }

    [Fact]
    public void TryConsumeState_TamperedOrMissingOrWrongKey_ReturnsFalse()
    {
        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero));
        var store = CreateStore(clock, "key-a");
        var otherStore = CreateStore(clock, "key-b");

        var state = store.CreateState(Guid.NewGuid());
        var dot = state.IndexOf('.');
        var sigCharIndex = dot + 5;
        var tamperedSignature = state[..sigCharIndex] + (state[sigCharIndex] == 'A' ? 'B' : 'A') + state[(sigCharIndex + 1)..];
        var tamperedTrailingChar = state[..^1] + (state[^1] == 'A' ? 'B' : 'A');

        Assert.False(store.TryConsumeState(null, out _));
        Assert.False(store.TryConsumeState("", out _));
        Assert.False(store.TryConsumeState("not-a-valid-state", out _));
        Assert.False(store.TryConsumeState(tamperedSignature, out _));
        Assert.False(store.TryConsumeState(tamperedTrailingChar, out _));
        Assert.False(otherStore.TryConsumeState(state, out _));
    }
}
