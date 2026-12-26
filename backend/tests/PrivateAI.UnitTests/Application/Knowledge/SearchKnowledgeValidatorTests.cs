using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.SearchKnowledge;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Application.Knowledge;

public sealed class SearchKnowledgeValidatorTests
{
    private readonly SearchKnowledgeValidator _validator = new(new KnowledgeOptions { MaxSearchResults = 20, MaxQueryLength = 100 });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_question_is_rejected(string? query) =>
        Assert.Equal(new InvalidInput("query", "Query must not be empty."), Validate(query));

    [Fact]
    public void Too_long_question_is_rejected() =>
        Assert.Equal(new InvalidInput("query", "Query must be at most 100 characters."), Validate(new string('a', 101)));

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void Result_count_outside_the_allowed_range_is_rejected(int limit) =>
        Assert.Equal(new InvalidInput("limit", "limit must be between 1 and 20."), Validate("ganti mold", limit));

    [Theory]
    [InlineData(null)]
    [InlineData(1)]
    [InlineData(20)]
    public void A_question_with_an_allowed_or_no_result_count_is_accepted(int? limit) => Assert.Null(Validate("ganti mold", limit));

    /// <summary>The spaces around it are not part of the question.</summary>
    [Fact]
    public void A_question_of_the_longest_length_is_accepted_with_spaces_around_it() =>
        Assert.Null(Validate($"  {new string('a', 100)}  "));

    private InvalidInput? Validate(string? query, int? limit = null) => _validator.Validate(new SearchKnowledgeQuery(query, limit));
}
