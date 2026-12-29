using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Abstractions.Security;
using FamilyOs.Application.Sources;
using FamilyOs.Application.Tests.Common;
using FamilyOs.Domain.Entities;
using FamilyOs.Domain.Enums;
using NSubstitute;

namespace FamilyOs.Application.Tests.Sources;

public sealed class ConnectGmailCommandHandlerTests
{
    [Fact]
    public async Task Handle_NewSource_StoresProtectedConfigJson_NotPlaintextToken()
    {
        // Arrange
        var db = Substitute.For<IFamilyOsDbContext>();
        var sourcesSet = MockDbSet.Create(new List<Source>());
        db.Sources.Returns(sourcesSet);
        db.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        Source? added = null;
        db.Sources.When(s => s.Add(Arg.Any<Source>())).Do(c => added = c.Arg<Source>());

        var protector = Substitute.For<ISourceConfigProtector>();
        protector.Protect(Arg.Any<string>()).Returns(ci => $"ENC[{ci.Arg<string>()}]");

        var handler = new ConnectGmailCommandHandler(db, protector);

        // Act
        await handler.Handle(new ConnectGmailCommand("rt-super-secret"), CancellationToken.None);

        // Assert — the stored ConfigJson is the Protect()-ed value, not the raw plaintext JSON
        added.Should().NotBeNull();
        added!.ConfigJson.Should().Be("ENC[{\"refresh_token\":\"rt-super-secret\"}]");
    }

    [Fact]
    public async Task Handle_ExistingSource_UpdatesWithProtectedConfigJson()
    {
        // Arrange
        var existing = Source.Create("Gmail", SourceKind.GmailAccount, "ENC[old]");
        var db = Substitute.For<IFamilyOsDbContext>();
        var sourcesSet = MockDbSet.Create(new List<Source> { existing });
        db.Sources.Returns(sourcesSet);
        db.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        var protector = Substitute.For<ISourceConfigProtector>();
        protector.Protect(Arg.Any<string>()).Returns(ci => $"ENC[{ci.Arg<string>()}]");

        var handler = new ConnectGmailCommandHandler(db, protector);

        // Act
        await handler.Handle(new ConnectGmailCommand("rt-rotated"), CancellationToken.None);

        // Assert
        existing.ConfigJson.Should().Be("ENC[{\"refresh_token\":\"rt-rotated\"}]");
    }
}
