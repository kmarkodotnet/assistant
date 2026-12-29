using System.Security.Cryptography;
using FamilyOs.Infrastructure.Security;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;

namespace FamilyOs.Infrastructure.Tests.Security;

public sealed class DataProtectionSourceConfigProtectorTests
{
    // Ephemeral, per-test key ring (not the container's persistent /var/lib/family-os/dp-keys
    // path) so this test is self-contained and doesn't touch real deployment state.
    private static DataProtectionSourceConfigProtector BuildProtector()
    {
        var tempDir = Directory.CreateTempSubdirectory("familyos-dp-test-");
        var provider = DataProtectionProvider.Create(tempDir);
        return new DataProtectionSourceConfigProtector(provider);
    }

    [Fact]
    public void ProtectThenUnprotect_RoundTripsToOriginalPlaintext()
    {
        // Arrange
        var protector = BuildProtector();
        const string plaintext = """{"refresh_token":"rt-super-secret"}""";

        // Act
        var protectedText = protector.Protect(plaintext);
        var roundTripped = protector.Unprotect(protectedText);

        // Assert
        protectedText.Should().NotBe(plaintext);
        protectedText.Should().NotContain("rt-super-secret");
        roundTripped.Should().Be(plaintext);
    }

    [Fact]
    public void Unprotect_OnPlaintextLegacyData_ThrowsCryptographicException()
    {
        // Arrange — a pre-encryption legacy record: ConfigJson is still plaintext JSON, not a
        // Data Protection payload. Callers (GmailIngestionService) rely on this exact exception
        // type to detect the legacy case and re-encrypt lazily.
        var protector = BuildProtector();
        const string legacyPlaintext = """{"refresh_token":"rt-legacy"}""";

        // Act
        var act = () => protector.Unprotect(legacyPlaintext);

        // Assert
        act.Should().Throw<CryptographicException>();
    }
}
