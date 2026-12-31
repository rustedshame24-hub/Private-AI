using PrivateAI.API.Commands;
using PrivateAI.API.Evaluating;
using PrivateAI.Learning.Domain;

namespace PrivateAI.UnitTests.Api;

/// <summary>What is typed after <c>evaluate</c>. A run takes minutes, so what is not understood never starts one.</summary>
public sealed class EvaluateRequestTests
{
    public static TheoryData<string, object> Understood => new()
    {
        { "", new EvaluateRequest.Run(1) },
        { "--rounds 3", new EvaluateRequest.Run(3) },
        { "--rounds=3", new EvaluateRequest.Run(3) },
        { "--environment=Testing --rounds 2 --Customer:Folder=x", new EvaluateRequest.Run(2) },
        { "--environment Testing", new EvaluateRequest.Run(1) },
        { "list", new EvaluateRequest.List() },
        { "list --environment=Testing", new EvaluateRequest.List() },
        { "compare 6 7", new EvaluateRequest.Compare("6", "7") },
        { "--environment Testing compare 6 7", new EvaluateRequest.Compare("6", "7") },
    };

    [Theory]
    [MemberData(nameof(Understood))]
    public void What_is_typed_is_understood(string typed, object expected) => Assert.Equal(expected, Read(typed));

    [Theory]
    [InlineData("--rounds", "--rounds must be a whole number")]
    [InlineData("--rounds 0", "--rounds must be a whole number")]
    [InlineData("--rounds 11", "--rounds must be a whole number")]
    [InlineData("--rounds drie", "--rounds must be a whole number")]
    [InlineData("compare 6", "Name the two runs")]
    [InlineData("compare 6 7 8", "Name the two runs")]
    [InlineData("lst", "'lst' is not something")]
    public void What_is_not_understood_says_why(string typed, string why) =>
        Assert.StartsWith(why, Assert.IsType<EvaluateRequest.Unclear>(Read(typed)).Why, StringComparison.Ordinal);

    [Theory]
    [InlineData("evaluate", typeof(EvaluateCommand))]
    [InlineData("check", typeof(PrivateAI.API.Checking.CheckCommand))]
    [InlineData("--urls=http://localhost:5080", null)]
    [InlineData("", null)]
    public void The_first_word_says_which_command_it_is(string typed, Type? command) =>
        Assert.Equal(command, ProgramCommand.From(Words(typed), TextWriter.Null)?.GetType());

    /// <summary>A kind without words would only fail when somebody makes that mistake.</summary>
    [Fact]
    public void Every_mistake_has_words() =>
        Assert.All(Enum.GetValues<MistakeKind>(), kind => Assert.NotEmpty(Scores.Describe(new Mistake(kind, "x"))));

    private static EvaluateRequest Read(string typed) => EvaluateRequest.Read(Words(typed));

    private static string[] Words(string typed) => typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
