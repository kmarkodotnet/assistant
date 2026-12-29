using FamilyOs.Application.Settings;
using Microsoft.Extensions.Logging.Abstractions;

namespace FamilyOs.Application.Tests.Settings;

public sealed class PatchSystemSettingsCommandHandlerTests
{
    [Fact]
    public async Task Handle_NoOpByDesign_ReturnsAppliedFalseWithRestartNote()
    {
        // The MVP handler never persists anything (settings live in env vars/appsettings.json);
        // the response must say so honestly instead of implying success (code-review-teendok C-A10).
        var handler = new PatchSystemSettingsCommandHandler(
            NullLogger<PatchSystemSettingsCommandHandler>.Instance);

        var result = await handler.Handle(
            new PatchSystemSettingsCommand(new SmtpSettingsDto("smtp.test", 587, "noreply@test.com"), 30),
            CancellationToken.None);

        result.Applied.Should().BeFalse();
        result.Note.Should().NotBeNullOrWhiteSpace();
        result.Note.Should().Contain("restart");
    }
}
