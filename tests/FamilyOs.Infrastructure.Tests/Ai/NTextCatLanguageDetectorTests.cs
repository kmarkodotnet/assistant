using FamilyOs.Infrastructure.Ai.Lang;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

public sealed class NTextCatLanguageDetectorTests
{
    private readonly NTextCatLanguageDetector _sut = new();

    [Fact]
    public void Detect_NullOrEmptyText_ReturnsUnknown()
    {
        _sut.Detect(string.Empty).Should().Be("unknown");
        _sut.Detect("   ").Should().Be("unknown");
    }

    [Fact]
    public void Detect_AnyText_DoesNotThrow()
    {
        // If profile XML is missing the detector gracefully returns "unknown"
        // If it's present it returns a real ISO 639-1 code
        var act = () => _sut.Detect("The quick brown fox jumps over the lazy dog");
        act.Should().NotThrow();
    }

    [Fact]
    public void Detect_AnyText_ReturnsStringResult()
    {
        var result = _sut.Detect("The quick brown fox jumps over the lazy dog");
        result.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Detect_VeryLongText_OnlyUses1000Chars_DoesNotThrow()
    {
        var longText = string.Concat(Enumerable.Repeat("Hello world this is a test sentence. ", 200));
        longText.Length.Should().BeGreaterThan(1000);

        var act = () => _sut.Detect(longText);
        act.Should().NotThrow();
    }

    [Fact]
    public void Detect_BinaryGarbage_ReturnsUnknownOrValidCode_DoesNotThrow()
    {
        // Non-natural-language input — just check it doesn't crash
        var garbage = new string('\x01', 500);
        var act = () => _sut.Detect(garbage);
        act.Should().NotThrow();
    }

    /// <summary>
    /// 06-ai-minoseg-vegrehajtasi-terv F8 — regression guard for a real, previously-silent bug:
    /// the Core14.profile.xml language-classifier profile was never actually deployed to any
    /// output directory (FamilyOs.Infrastructure.Ai.csproj referenced the semicolon-separated
    /// $(NuGetPackageFolders) property as if it were a single path, so its Exists() condition
    /// always evaluated false) — meaning NTextCatLanguageDetector.Detect() silently returned
    /// "unknown" for every document in every environment, including production. These tests
    /// assert REAL, specific detection results rather than "doesn't throw" — if the profile ever
    /// stops loading again, these fail loudly instead of quietly returning "unknown".
    /// </summary>
    [Fact]
    public void Detect_EnglishText_ReturnsEn()
    {
        var result = _sut.Detect(
            "This letter confirms your follow-up appointment with the doctor on the third of August. " +
            "Please arrive ten minutes early and bring your identification documents with you.");

        result.Should().Be("en");
    }

    /// <summary>
    /// 06-ai-minoseg-vegrehajtasi-terv F8 — documents a confirmed, real classifier limitation
    /// rather than hiding it: NTextCat's bundled Core14.profile.xml does not include a Hungarian
    /// model at all (confirmed via the profile's own XML language list and empirically with
    /// several real Hungarian samples, all of which misclassify as other languages). This is why
    /// <see cref="Options.OllamaOptions.SupportedLanguages"/> stays single-language ("hu") instead
    /// of enabling real detection — see backlog for the follow-up to adopt a Hungarian-capable
    /// classifier. If this test starts failing because the result IS "hu", the profile has been
    /// fixed/replaced and this test (and the config comment) should be updated to expect "hu".
    /// </summary>
    [Fact]
    public void Detect_HungarianText_KnownGap_DoesNotDetectHu()
    {
        var result = _sut.Detect(
            "Ez a levél megerősíti a kontroll vizsgálat időpontját augusztus harmadikán. " +
            "Kérjük tíz perccel korábban érkezzen, és hozza magával a személyi igazolványát.");

        result.Should().NotBeNullOrEmpty().And.NotBe("hu");
    }
}
