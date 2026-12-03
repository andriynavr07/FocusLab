using FluentAssertions;
using FluentAssertions.Common;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Logging;
using FocusLab.Application.Services;
using FocusLab.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FocusLab.Application.Tests;

public class LoggingHygieneTests
{
    private const string Password = "SuperSecret123";
    private const string Email = "oleh@example.com";
    private const string Hash = "v1.210000.SALT.HASHVALUE";

    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly ICurrentAccount _current = Substitute.For<ICurrentAccount>();
    private readonly FakeClock _clock = new();
    private readonly ListLogger<AuthService> _log = new();
    private readonly AuthService _sut;

    public LoggingHygieneTests()
    {
        _hasher.Hash(Arg.Any<string>()).Returns(Hash);
        _sut = new AuthService(_accounts, _hasher, _current, new LoginAttemptLimiter(_clock), _log);
    }

    private void AssertNoSecretsLogged()
    {
        _log.Messages.Should().NotBeEmpty();
        foreach (var message in _log.Messages)
        {
            message.Should().NotContain(Password);
            message.Should().NotContain(Hash);
            message.Should().NotContain("@example.com");   // жодної частини пошти
        }
    }

    [Fact]
    public async Task Register_DoesNotLogPasswordHashOrFullEmail()
    {
        _accounts.GetLocalAsync(Arg.Any<CancellationToken>())
            .Returns(new Account { Id = 1, Username = "local", Email = "", PasswordHash = "" });

        await _sut.RegisterAsync("Oleh", Email, Password);

        AssertNoSecretsLogged();
    }

    [Fact]
    public async Task FailedLogin_DoesNotLogEmail()
    {
        _accounts.GetByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((Account?)null);

        await _sut.LoginAsync(Email, Password);

        AssertNoSecretsLogged();
        _log.Messages.Should().Contain(m => m.Contains("Невдалий вхід"));
    }

    [Theory]
    [InlineData("oleh@example.com", "o***@example.com")]
    [InlineData("a@b.com", "a***@b.com")]
    [InlineData("no-at-sign", "***")]
    [InlineData("", "(порожньо)")]
    [InlineData(null, "(порожньо)")]
    public void MaskEmail_HidesLocalPart(string? input, string expected)
        => LogSanitizer.MaskEmail(input).Should().Be(expected);
}
