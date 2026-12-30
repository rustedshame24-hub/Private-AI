using System.ComponentModel.DataAnnotations;
using PrivateAI.Knowledge.Application;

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

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("01:00:01")]
    public void Longest_pause_for_a_chat_must_be_between_one_second_and_an_hour(string pause)
    {
        var options = new KnowledgeOptions { MaxChatPause = TimeSpan.Parse(pause, System.Globalization.CultureInfo.InvariantCulture) };

        var error = Assert.Single(Validate(options));

        Assert.Contains(nameof(KnowledgeOptions.MaxChatPause), error.MemberNames);
    }

    [Fact]
    public void A_search_on_words_that_could_add_nothing_is_a_mistake()
    {
        var options = new KnowledgeOptions { MinRelevanceScore = 0.4, MinWordMatchScore = 0.45 };

        Assert.Contains(nameof(KnowledgeOptions.MinWordMatchScore), Assert.Single(Validate(options)).MemberNames);

        options.WordSearch = false;

        Assert.Empty(Validate(options));
    }

    private static List<ValidationResult> Validate(KnowledgeOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}
