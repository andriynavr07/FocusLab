using FluentAssertions;
using FocusLab.Application.Abstractions;
using FocusLab.Application.Dto;
using FocusLab.Application.Services;
using FocusLab.Application.Validation;
using FocusLab.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FocusLab.Application.Tests;

/// <summary>Невалідні дані на вході сервісів і чистих перевірок (#120).</summary>
public class InputValidationTests
{
    // ---------- посилання ----------

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/path?q=1#x")]
    [InlineData("  https://docs.example.com/a  ")]
    public void ValidateWebLink_AcceptsHttpAndHttps(string url)
        => InputValidation.ValidateWebLink(url).Should().BeNull();

    [Theory]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("mailto:someone@example.com")]
    [InlineData("ftp://example.com/file")]
    [InlineData("C:\\Windows\\notepad.exe")]
    [InlineData("example.com")]
    [InlineData("https://")]
    public void ValidateWebLink_RejectsOtherSchemesAndRelative(string url)
        => InputValidation.ValidateWebLink(url).Should().Be("Дозволені лише посилання http:// або https://.");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateWebLink_RejectsEmpty(string? url)
        => InputValidation.ValidateWebLink(url).Should().Be("Вкажіть адресу посилання.");

    [Fact]
    public void ValidateWebLink_RejectsTooLong()
        => InputValidation.ValidateWebLink("https://example.com/" + new string('a', InputLimits.MaxUrlLength))
            .Should().Contain("2048");

    // ---------- шляхи вкладень ----------

    [Fact]
    public void ValidateAttachmentPath_AcceptsNormalPath()
        => InputValidation.ValidateAttachmentPath(@"C:\Users\me\Documents\report.pdf").Should().BeNull();

    [Fact]
    public void ValidateAttachmentPath_RejectsTooLongPath()
        => InputValidation.ValidateAttachmentPath(@"C:\" + string.Join('\\', Enumerable.Repeat(new string('d', 100), 11)))
            .Should().Contain("1024");

    [Fact]
    public void ValidateAttachmentPath_RejectsTooLongName()
        => InputValidation.ValidateAttachmentPath(@"C:\docs\" + new string('n', 256) + ".txt")
            .Should().Be("Назва вкладення не може бути довшою за 255 символів.");

    [Fact]
    public void ValidateAttachmentPath_RejectsInvalidCharacters()
        => InputValidation.ValidateAttachmentPath("C:\\docs\\a\0b.txt")
            .Should().Be("Шлях до вкладення містить недопустимі символи.");

    // ---------- пароль ----------

    [Theory]
    [InlineData("password123")]
    [InlineData("1234abcd")]
    [InlineData("Пароль2026")]
    [InlineData("short")]   // занадто короткий пароль перевіряє AuthService окремим повідомленням
    public void ValidatePasswordStrength_AcceptsLetterAndDigit(string password)
        => InputValidation.ValidatePasswordStrength(password).Should().BeNull();

    [Theory]
    [InlineData("onlyletters")]
    [InlineData("1234567890")]
    [InlineData("!!!!!!!!!!")]
    public void ValidatePasswordStrength_RequiresLetterAndDigit(string password)
        => InputValidation.ValidatePasswordStrength(password)
            .Should().Be("Пароль має містити хоча б одну літеру й одну цифру.");

    [Fact]
    public void ValidatePasswordStrength_RejectsTooLong()
        => InputValidation.ValidatePasswordStrength("a1" + new string('x', InputLimits.MaxPasswordLength))
            .Should().Be("Пароль не може бути довшим за 128 символів.");

    // ---------- AuthService ----------

    private static AuthService CreateAuth(out IAccountRepository accounts)
    {
        accounts = Substitute.For<IAccountRepository>();
        accounts.GetLocalAsync(Arg.Any<CancellationToken>())
            .Returns(new Account { Id = Account.LocalAccountId, Username = "local", Email = "", PasswordHash = "" });
        var hasher = Substitute.For<IPasswordHasher>();
        hasher.Hash(Arg.Any<string>()).Returns("HASHED");
        return new AuthService(accounts, hasher, Substitute.For<ICurrentAccount>(), new LoginAttemptLimiter(new FakeClock()));
    }

    [Fact]
    public async Task Register_WeakPassword_FailsAndDoesNotSave()
    {
        var auth = CreateAuth(out var accounts);

        var result = await auth.RegisterAsync("Oleh", "oleh@example.com", "onlyletters");

        result.Success.Should().BeFalse();
        result.Error.Should().Be("Пароль має містити хоча б одну літеру й одну цифру.");
        await accounts.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task Register_EmailLongerThan254_Fails()
    {
        var auth = CreateAuth(out var accounts);
        var email = new string('a', 64) + "@" + new string('b', 63) + "." + new string('c', 63) + "." + new string('d', 60) + ".com";
        email.Length.Should().BeGreaterThan(InputLimits.MaxEmailLength);

        var result = await auth.RegisterAsync("Oleh", email, "password123");

        result.Error.Should().Be("Некоректна адреса пошти.");
        await accounts.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task UpdateProfile_EmailLongerThan254_Fails()
    {
        var auth = CreateAuth(out _);
        var email = new string('a', 64) + "@" + new string('b', 200) + ".com";

        var result = await auth.UpdateProfileAsync("Oleh", email);

        result.Error.Should().Be("Некоректна адреса пошти.");
    }

    // ---------- TaskService ----------

    private static TaskService CreateTasks(out ITaskRepository repository)
    {
        repository = Substitute.For<ITaskRepository>();
        repository.GetByIdAsync(1, Arg.Any<CancellationToken>()).Returns(new TaskItem { Id = 1, Title = "T" });
        var clock = Substitute.For<IClock>();
        clock.UtcNow.Returns(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        return new TaskService(repository, clock);
    }

    public static TheoryData<string, TaskDto> InvalidTasks()
    {
        static TaskDto Task(Action<TaskDto> change)
        {
            var dto = new TaskDto { Id = 1, Title = "Task" };
            change(dto);
            return dto;
        }

        return new TheoryData<string, TaskDto>
        {
            { "Опис задачі не може бути довшим за 4000 символів.",
                Task(t => t.Description = new string('d', InputLimits.MaxTaskDescriptionLength + 1)) },
            { "У задачі може бути не більше 50 підзадач.",
                Task(t => t.Subtasks = Enumerable.Range(0, InputLimits.MaxSubtasksPerTask + 1)
                    .Select(i => new TaskSubtaskDto(i.ToString(), "s" + i, false)).ToList()) },
            { "Назва підзадачі не може бути довшою за 255 символів.",
                Task(t => t.Subtasks = [new TaskSubtaskDto("1", new string('s', InputLimits.MaxSubtaskTitleLength + 1), false)]) },
            { "До задачі можна додати не більше 10 тегів.",
                Task(t => t.TagIds = Enumerable.Range(1, InputLimits.MaxTagsPerTask + 1).ToList()) },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidTasks))]
    public async Task CreateAsync_InvalidContent_ThrowsAndDoesNotSave(string expected, TaskDto dto)
    {
        var service = CreateTasks(out var repository);

        var act = () => service.CreateAsync(dto);

        (await act.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith(expected);
        await repository.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [MemberData(nameof(InvalidTasks))]
    public async Task UpdateAsync_InvalidContent_ThrowsAndDoesNotSave(string expected, TaskDto dto)
    {
        var service = CreateTasks(out var repository);

        var act = () => service.UpdateAsync(dto);

        (await act.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().StartWith(expected);
        await repository.DidNotReceiveWithAnyArgs().UpdateAsync(default!, default);
    }

    [Fact]
    public async Task CreateAsync_ContentAtLimits_IsSaved()
    {
        var service = CreateTasks(out var repository);
        var dto = new TaskDto
        {
            Title = "Task",
            Description = new string('d', InputLimits.MaxTaskDescriptionLength),
            Subtasks = Enumerable.Range(0, InputLimits.MaxSubtasksPerTask)
                .Select(i => new TaskSubtaskDto(i.ToString(), new string('s', InputLimits.MaxSubtaskTitleLength), false))
                .ToList(),
            // Дублікати не рахуються: 10 різних тегів.
            TagIds = Enumerable.Range(1, InputLimits.MaxTagsPerTask).Concat([1, 2]).ToList()
        };

        await service.CreateAsync(dto);

        await repository.Received(1).AddAsync(Arg.Any<TaskItem>(), Arg.Any<CancellationToken>());
    }
}
