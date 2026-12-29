using FamilyOs.Application.Abstractions.Persistence;
using FamilyOs.Application.Sources;
using FamilyOs.Domain.Enums;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace FamilyOs.Api.IntegrationTests.Sources;

/// <summary>
/// Reproduces and guards a real production bug (2026-07-16): app.source.config_json was typed
/// "jsonb" in the DB, but every write path (this handler) stores an ENCRYPTED blob
/// (ISourceConfigProtector.Protect — ASP.NET Core Data Protection, a base64 ciphertext), never
/// raw JSON. Postgres rejected every real Gmail-connect with "22P02: invalid input syntax for
/// type json" — but the existing unit test (ConnectGmailCommandHandlerTests) mocks
/// ISourceConfigProtector, so it never touches a real column and never caught this. This test
/// uses the REAL, DI-registered DataProtectionSourceConfigProtector against a REAL Postgres
/// (Testcontainers), which is the only way this class of bug is actually observable.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IntegrationTests")]
public sealed class ConnectGmailCommandHandlerIntegrationTests(FamilyOsTestFixture fixture)
{
    [Fact]
    public async Task Handle_RealEncryptedConfig_PersistsSuccessfully_NotJsonColumnError()
    {
        var sender = fixture.ResolveService<ISender>();

        var act = async () => await sender.Send(new ConnectGmailCommand("rt-integration-test-token"), CancellationToken.None);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_SecondCall_UpdatesExistingSourceInPlace()
    {
        var sender = fixture.ResolveService<ISender>();
        var db = fixture.ResolveService<IFamilyOsDbContext>();

        await sender.Send(new ConnectGmailCommand("rt-first"), CancellationToken.None);
        await sender.Send(new ConnectGmailCommand("rt-rotated"), CancellationToken.None);

        var sources = await db.Sources.Where(s => s.Kind == SourceKind.GmailAccount).ToListAsync();
        sources.Should().ContainSingle(); // update-in-place, not a duplicate row
    }
}
