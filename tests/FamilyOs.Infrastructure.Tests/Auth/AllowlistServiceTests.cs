using FamilyOs.Infrastructure.Auth;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace FamilyOs.Infrastructure.Tests.Auth;

public sealed class AllowlistServiceTests
{
    private static IConfiguration BuildConfig(Dictionary<string, string?> values)
        => new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void IsEmailAllowed_IndexedChildKeys_AllAreAllowed()
    {
        // Arrange — Auth:AllowedEmails:0/1/2 (the ConfigurationBinder-native array format)
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Auth:AllowedEmails:0"] = "a@test.local",
            ["Auth:AllowedEmails:1"] = "b@test.local",
            ["Auth:AllowedEmails:2"] = "c@test.local",
            ["Auth:BootstrapAdmin"] = "a@test.local",
        });

        var sut = new AllowlistService(config);

        // Assert
        sut.IsEmailAllowed("a@test.local").Should().BeTrue();
        sut.IsEmailAllowed("b@test.local").Should().BeTrue();
        sut.IsEmailAllowed("c@test.local").Should().BeTrue();
        sut.IsEmailAllowed("stranger@test.local").Should().BeFalse();
    }

    [Fact]
    public void IsEmailAllowed_CommaSeparatedScalarValue_AllAreAllowed()
    {
        // Arrange — BUG-5: docker-compose's `Auth__AllowedEmails: ${ALLOWED_EMAILS:-}` passes
        // the whole comma-separated .env.example string as a single scalar env key — this must
        // bind just as well as the indexed form above.
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Auth:AllowedEmails"] = "e2e-admin@test.local, e2e-adult@test.local ,e2e-child@test.local",
            ["Auth:BootstrapAdmin"] = "e2e-admin@test.local",
        });

        var sut = new AllowlistService(config);

        // Assert
        sut.IsEmailAllowed("e2e-admin@test.local").Should().BeTrue();
        sut.IsEmailAllowed("e2e-adult@test.local").Should().BeTrue();
        sut.IsEmailAllowed("e2e-child@test.local").Should().BeTrue();
        sut.IsEmailAllowed("stranger@test.local").Should().BeFalse();
    }

    [Fact]
    public void IsEmailAllowed_SemicolonSeparatedScalarValue_AllAreAllowed()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Auth:AllowedEmails"] = "a@test.local;b@test.local",
        });

        var sut = new AllowlistService(config);

        sut.IsEmailAllowed("a@test.local").Should().BeTrue();
        sut.IsEmailAllowed("b@test.local").Should().BeTrue();
    }

    [Fact]
    public void IsEmailAllowed_IsCaseInsensitive_ForScalarFormat()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Auth:AllowedEmails"] = "Mixed.Case@Test.Local",
        });

        var sut = new AllowlistService(config);

        sut.IsEmailAllowed("mixed.case@test.local").Should().BeTrue();
    }

    [Fact]
    public void IsEmailAllowed_BootstrapAdmin_AlwaysAllowed_EvenWithoutAllowedEmailsConfigured()
    {
        var config = BuildConfig(new Dictionary<string, string?>
        {
            ["Auth:BootstrapAdmin"] = "bootstrap@test.local",
        });

        var sut = new AllowlistService(config);

        sut.IsEmailAllowed("bootstrap@test.local").Should().BeTrue();
        sut.IsEmailAllowed("other@test.local").Should().BeFalse();
    }

    [Fact]
    public void IsEmailAllowed_NoConfiguration_NobodyAllowed()
    {
        var config = BuildConfig(new Dictionary<string, string?>());

        var sut = new AllowlistService(config);

        sut.IsEmailAllowed("anyone@test.local").Should().BeFalse();
    }
}
