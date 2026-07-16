using FamilyOs.Infrastructure.Ai.Prompts;
using FluentAssertions;

namespace FamilyOs.Infrastructure.Tests.Ai;

public sealed class PromptTemplateTests
{
    [Theory]
    [InlineData(PromptCatalog.SysPrefix)]
    [InlineData(PromptCatalog.Summarize)]
    [InlineData(PromptCatalog.Classify)]
    [InlineData(PromptCatalog.ClassifyEmail)]
    [InlineData(PromptCatalog.ExtractDeadlines)]
    [InlineData(PromptCatalog.ExtractTasks)]
    [InlineData(PromptCatalog.ExtractWarranty)]
    [InlineData(PromptCatalog.ExtractMedical)]
    [InlineData(PromptCatalog.ExtractFinancial)]
    [InlineData(PromptCatalog.QaMagyar)]
    public void Load_AllCatalogEntries_ReturnNonEmptyContent(string resourceName)
    {
        var content = PromptTemplate.Load(resourceName);

        content.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Load_NonExistentResource_ThrowsInvalidOperationException()
    {
        var act = () => PromptTemplate.Load("does-not-exist.txt");

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*does-not-exist.txt*");
    }

    [Fact]
    public void Replace_ReplacesAllPlaceholders()
    {
        var template = "Hello {{NAME}}, your doc is {{TITLE}}.";
        var placeholders = new Dictionary<string, string>
        {
            ["NAME"] = "Alice",
            ["TITLE"] = "Invoice",
        };

        var result = PromptTemplate.Replace(template, placeholders);

        result.Should().Be("Hello Alice, your doc is Invoice.");
    }

    [Fact]
    public void Replace_UnknownPlaceholder_LeavesItUntouched()
    {
        var template = "Hello {{NAME}} and {{UNKNOWN}}.";
        var placeholders = new Dictionary<string, string> { ["NAME"] = "Alice" };

        var result = PromptTemplate.Replace(template, placeholders);

        result.Should().Be("Hello Alice and {{UNKNOWN}}.");
    }

    [Theory]
    [InlineData("sysprefix.v1.txt", "v1")]
    [InlineData("summarize.v1.txt", "v1")]
    [InlineData("extract-deadlines.v1.txt", "v1")]
    [InlineData("classify.v2.txt", "v2")]
    public void GetVersion_ReturnsCorrectVersion(string resourceName, string expectedVersion)
    {
        var version = PromptCatalog.GetVersion(resourceName);

        version.Should().Be(expectedVersion);
    }

    /// <summary>
    /// F4 (06-ai-minoseg-vegrehajtasi-terv): pins the catalog's post-eval decisions so an
    /// accidental revert (or an unreviewed swap) is caught immediately, without needing another
    /// Ollama run to notice. sysprefix/classify/extract-tasks moved to v2 (eval showed no
    /// regression, classify's accuracy improved 0.75→0.9); classify-email/extract-deadlines
    /// stayed on v1 — their v2 attempts measurably regressed High-recall and deadline-recall
    /// respectively (see the v2 files' own header comments for the eval numbers).
    /// </summary>
    [Fact]
    public void GetVersion_ReflectsF4Decisions()
    {
        PromptCatalog.GetVersion(PromptCatalog.SysPrefix).Should().Be("v2");
        // v3: topic selection is now a closed-set pick from the caller's actual existing topics,
        // not free generation (see OllamaDocumentClassifier / IDocumentClassifier).
        PromptCatalog.GetVersion(PromptCatalog.Classify).Should().Be("v3");
        PromptCatalog.GetVersion(PromptCatalog.ExtractTasks).Should().Be("v2");
        PromptCatalog.GetVersion(PromptCatalog.ClassifyEmail).Should().Be("v1");
        PromptCatalog.GetVersion(PromptCatalog.ExtractDeadlines).Should().Be("v1");
    }
}
