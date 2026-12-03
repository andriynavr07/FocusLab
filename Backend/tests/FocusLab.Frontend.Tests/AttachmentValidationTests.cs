using System.IO;
using FluentAssertions;
using Frontend.Services;
using Xunit;

namespace FocusLab.Frontend.Tests;

/// <summary>Вкладення: http/https-посилання, існування й довжина шляхів, локалізація помилок (#120).</summary>
public sealed class AttachmentValidationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "focuslab-tests-" + Guid.NewGuid().ToString("N"));

    public AttachmentValidationTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("C:\\Windows\\notepad.exe")]
    public void Store_RejectsNonHttpLink(string target)
    {
        var store = new TaskAttachmentStore();

        var act = () => store.Add(new TaskAttachment { TaskId = 1, Kind = AttachmentKind.Link, Name = "x", Target = target });

        act.Should().Throw<ArgumentException>();
        store.GetFor(1).Should().BeEmpty();
    }

    [Fact]
    public void Store_AcceptsHttpsLink()
    {
        var store = new TaskAttachmentStore();

        store.Add(new TaskAttachment { TaskId = 1, Kind = AttachmentKind.Link, Name = "docs", Target = "https://example.com" });

        store.GetFor(1).Should().ContainSingle();
    }

    [Fact]
    public void Store_RejectsTooLongName()
    {
        var store = new TaskAttachmentStore();

        var act = () => store.Add(new TaskAttachment
        {
            TaskId = 1,
            Kind = AttachmentKind.File,
            Name = new string('n', 256),
            Target = Path.Combine(_dir, "a.txt")
        });

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ValidateNew_ExistingFileAndFolder_Ok()
    {
        var file = Path.Combine(_dir, "report.pdf");
        File.WriteAllText(file, "x");

        AttachmentValidator.ValidateNew(AttachmentKind.File, file).Should().BeNull();
        AttachmentValidator.ValidateNew(AttachmentKind.Folder, _dir).Should().BeNull();
    }

    [Fact]
    public void ValidateNew_MissingFileOrFolder_Fails()
    {
        AttachmentValidator.ValidateNew(AttachmentKind.File, Path.Combine(_dir, "missing.pdf")).Should().Be("Файл не знайдено.");
        AttachmentValidator.ValidateNew(AttachmentKind.Folder, Path.Combine(_dir, "missing")).Should().Be("Папку не знайдено.");
    }

    [Fact]
    public void ValidateNew_FileIsNotAFolder()
    {
        var file = Path.Combine(_dir, "a.txt");
        File.WriteAllText(file, "x");

        AttachmentValidator.ValidateNew(AttachmentKind.Folder, file).Should().Be("Папку не знайдено.");
    }

    [Fact]
    public void UserMessage_StripsArgumentExceptionParameterSuffix()
    {
        var ex = new ArgumentException("Опис задачі не може бути довшим за 4000 символів.", "task");

        WpfDialogService.UserMessage(ex).Should().Be("Опис задачі не може бути довшим за 4000 символів.");
        WpfDialogService.UserMessage(new InvalidOperationException("boom")).Should().Be("boom");
    }

    [Theory]
    [InlineData("Пароль має містити хоча б одну літеру й одну цифру.")]
    [InlineData("Некоректна адреса пошти.")]
    [InlineData("Опис задачі не може бути довшим за 4000 символів.")]
    [InlineData("У задачі може бути не більше 50 підзадач.")]
    [InlineData("Назва підзадачі не може бути довшою за 255 символів.")]
    [InlineData("До задачі можна додати не більше 10 тегів.")]
    [InlineData("Дозволені лише посилання http:// або https://.")]
    [InlineData("Шлях до вкладення не може бути довшим за 1024 символів.")]
    [InlineData("Файл не знайдено.")]
    [InlineData("Папку не знайдено.")]
    public void ValidationMessages_HaveEnglishTranslation(string message)
        => UiPreferences.TranslateTo("English", message).Should().NotBe(message);
}
