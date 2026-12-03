using FluentAssertions;
using FocusLab.Application.Services;
using Xunit;

namespace FocusLab.Application.Tests;

public sealed class LoginAttemptLimiterTests
{
    private const string Key = "user@example.com";

    private readonly FakeClock _clock = new();
    private readonly LoginAttemptLimiter _sut;

    public LoginAttemptLimiterTests() => _sut = new LoginAttemptLimiter(_clock);

    private void Fail(string key, int times)
    {
        for (var i = 0; i < times; i++)
            _sut.RegisterFailure(key);
    }

    [Fact]
    public void BelowThreshold_IsNotLocked()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts - 1);

        _sut.IsLocked(Key, out _).Should().BeFalse();
    }

    [Fact]
    public void ReachingThreshold_LocksForBaseDelay()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts);

        _sut.IsLocked(Key, out var remaining).Should().BeTrue();
        remaining.Should().Be(LoginAttemptLimiter.BaseLockout);
    }

    [Fact]
    public void Lock_ExpiresAfterDelay()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts);

        _clock.Advance(LoginAttemptLimiter.BaseLockout + TimeSpan.FromSeconds(1));

        _sut.IsLocked(Key, out _).Should().BeFalse();
    }

    [Fact]
    public void NextFailureAfterLock_DoublesDelay()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts);
        _clock.Advance(LoginAttemptLimiter.BaseLockout);

        _sut.RegisterFailure(Key);

        _sut.IsLocked(Key, out var remaining).Should().BeTrue();
        remaining.Should().Be(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void Delay_IsCapped()
    {
        Fail(Key, 40);

        _sut.IsLocked(Key, out var remaining).Should().BeTrue();
        remaining.Should().Be(LoginAttemptLimiter.MaxLockout);
    }

    [Fact]
    public void Reset_ClearsCounterAndLock()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts);

        _sut.Reset(Key);

        _sut.IsLocked(Key, out _).Should().BeFalse();
        Fail(Key, LoginAttemptLimiter.FreeAttempts - 1);
        _sut.IsLocked(Key, out _).Should().BeFalse("лічильник почався спочатку");
    }

    [Fact]
    public void CounterIsForgotten_AfterQuietPeriod()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts - 1);

        _clock.Advance(LoginAttemptLimiter.ForgetAfter + TimeSpan.FromSeconds(1));
        _sut.RegisterFailure(Key);

        _sut.IsLocked(Key, out _).Should().BeFalse("стара серія невдач більше не враховується");
    }

    [Fact]
    public void Keys_AreIndependent()
    {
        Fail(Key, LoginAttemptLimiter.FreeAttempts);

        _sut.IsLocked("other@example.com", out _).Should().BeFalse();
    }
}
