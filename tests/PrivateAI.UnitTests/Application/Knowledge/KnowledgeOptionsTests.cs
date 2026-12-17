using System.ComponentModel.DataAnnotations;
using PrivateAI.Application.Knowledge;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class KnowledgeOptionsTests
{
    [Fact]
    public void Default_settings_are_valid()
    {
        Assert.Empty(Validate(new KnowledgeOptions()));
    }

    [Fact]
    public void Default_result_count_must_not_exceed_the_maximum()
    {
        var options = new KnowledgeOptions { DefaultSearchResults = 10, MaxSearchResults = 5 };

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(KnowledgeOptions.DefaultSearchResults), error.MemberNames);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(1.1)]
    public void Relevance_score_must_be_between_zero_and_one(double score)
    {
        var error = Assert.Single(Validate(new KnowledgeOptions { MinRelevanceScore = score }));

        Assert.Contains(nameof(KnowledgeOptions.MinRelevanceScore), error.MemberNames);
    }

    private static List<ValidationResult> Validate(KnowledgeOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
