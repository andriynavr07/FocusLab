using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Services;
using FocusLab.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FocusLab.Application.Tests;

/// <summary>Обмеження спроб входу (security-review: захист від brute-force).</summary>
public class AuthServiceLockoutTests
{
    private const string Email = "user@example.com";
    private const string CorrectPassword = "password123";
    private const string WrongPassword = "wrong-pass";

    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly ICurrentAccount _current = Substitute.For<ICurrentAccount>();
    private readonly FakeClock _clock = new();
    private readonly AuthService _sut;

    public AuthServiceLockoutTests()
    {
        var account = new Account { Id = 1, Username = "User", Email = Email, PasswordHash = "HASHED" };
        _accounts.GetByEmailAsync(Email, Arg.Any<CancellationToken>()).Returns(account);
        _hasher.Verify(Arg.Any<string>(), "HASHED").Returns(call => call.ArgAt<string>(0) == CorrectPassword);

        _sut = new AuthService(_accounts, _hasher, _current, new LoginAttemptLimiter(_clock));
    }

    private async Task FailLoginAsync(int times, string email = Email)
    {
        for (var i = 0; i < times; i++)
            (await _sut.LoginAsync(email, WrongPassword)).Success.Should().BeFalse();
    }

    [Fact]
    public async Task FewWrongPasswords_StillAllowCorrectLogin()
    {
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts - 1);

        var result = await _sut.LoginAsync(Email, CorrectPassword);

        result.Success.Should().BeTrue();
        _current.Received(1).SignIn(1);
    }

    [Fact]
    public async Task AfterThreshold_EvenCorrectPasswordIsRejected_WithoutCheckingHash()
    {
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts);

        var result = await _sut.LoginAsync(Email, CorrectPassword);

        result.Success.Should().BeFalse();
        result.Error.Should().Be(AuthService.TooManyAttemptsMessage);
        _current.DidNotReceive().SignIn(Arg.Any<int>());
        _hasher.Received(LoginAttemptLimiter.FreeAttempts).Verify(Arg.Any<string>(), Arg.Any<string>());
    }

    [Fact]
    public async Task AfterLockoutExpires_CorrectPasswordWorks()
    {
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts);

        _clock.Advance(LoginAttemptLimiter.BaseLockout + TimeSpan.FromSeconds(1));

        (await _sut.LoginAsync(Email, CorrectPassword)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task SuccessfulLogin_ResetsFailureCounter()
    {
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts - 1);
        (await _sut.LoginAsync(Email, CorrectPassword)).Success.Should().BeTrue();

        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts - 1);

        (await _sut.LoginAsync(Email, CorrectPassword)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task EmailCaseAndSpaces_DoNotBypassLock()
    {
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts, "  USER@Example.com ");

        var result = await _sut.LoginAsync(Email, CorrectPassword);

        result.Error.Should().Be(AuthService.TooManyAttemptsMessage);
    }

    [Fact]
    public async Task UnknownEmail_IsThrottledTheSameWay()
    {
        _accounts.GetByEmailAsync("nobody@example.com", Arg.Any<CancellationToken>()).Returns((Account?)null);
        await FailLoginAsync(LoginAttemptLimiter.FreeAttempts, "nobody@example.com");

        var result = await _sut.LoginAsync("nobody@example.com", "whatever1");

        result.Error.Should().Be(AuthService.TooManyAttemptsMessage);
    }
}
