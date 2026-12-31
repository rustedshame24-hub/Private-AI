using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.UnitTests.SharedKernel.Prompts;

public sealed class PromptVersionTests
{
    private static readonly PromptFile Chat = PromptFile.Parse("chat.md", "## hello\nSay hello.");
    private static readonly PromptFile Documents = PromptFile.Parse("documents.md", "A note.\n\n## answer\nCite {what}.\n\n## nothing\nSay so.");

    private static readonly PromptVersion Before = PromptVersion.Of([Chat, Documents]);

    [Theory]
    [InlineData("## answer\nCite {what}!\n\n## nothing\nSay so.")]
    [InlineData("## answers\nCite {what}.\n\n## nothing\nSay so.")]
    [InlineData("## answer\nCite {what}.")]
    [InlineData("## answer\nSay so.\n\n## nothing\nCite {what}.")]
    public void One_letter_a_name_or_a_part_makes_another_version(string changed) =>
        Assert.NotEqual(Before, PromptVersion.Of([Chat, PromptFile.Parse("documents.md", changed)]));

    [Fact]
    public void What_the_model_does_not_see_does_not_count()
    {
        // The order of the files and of the parts, the note above them, and the line endings.
        var same = PromptFile.Parse("documents.md", "Another note.\r\n\r\n## nothing\r\nSay so.\r\n\r\n## answer\r\nCite {what}.\r\n");

        Assert.Equal(Before, PromptVersion.Of([same, Chat]));
    }

    [Fact]
    public void It_is_short_enough_to_read_out_loud()
    {
        Assert.Matches("^[0-9a-f]{12}$", Before.Value);
        Assert.Equal(Before.Value, Before.ToString());
    }
}
