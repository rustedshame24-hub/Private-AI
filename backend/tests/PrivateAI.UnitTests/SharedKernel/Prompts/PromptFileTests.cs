using PrivateAI.SharedKernel.Prompts;

namespace PrivateAI.UnitTests.SharedKernel.Prompts;

public sealed class PromptFileTests
{
    private const string Text = """
        For whoever changes this file: the model never sees this.

        ## answer
        Answer from the excerpts.
        - Cite them.

        - Do not guess.

        ## greeting
        Say hello to {name} on {day}, {name}.
        """;

    [Fact]
    public void A_part_is_the_text_under_its_heading_without_the_empty_lines_around_it()
    {
        var file = PromptFile.Parse("documents.md", Text);

        Assert.Equal("Answer from the excerpts.\n- Cite them.\n\n- Do not guess.", file["answer"]);
    }

    [Fact]
    public void The_model_gets_the_same_text_whatever_the_line_endings_of_the_file_are()
    {
        var windows = PromptFile.Parse("documents.md", Text.ReplaceLineEndings("\r\n"));

        Assert.Equal(PromptFile.Parse("documents.md", Text)["answer"], windows["answer"]);
    }

    [Fact]
    public void Names_in_braces_are_filled_in_and_what_is_filled_in_is_not_read_again()
    {
        var file = PromptFile.Parse("documents.md", Text);

        Assert.Equal("Say hello to {day} on Monday, {day}.", file.Write("greeting", ("name", "{day}"), ("day", "Monday")));
    }

    [Fact]
    public void A_name_nobody_fills_in_is_a_mistake_and_not_sent_to_the_model()
    {
        var file = PromptFile.Parse("documents.md", Text);

        Assert.Contains("day", Assert.Throws<ArgumentException>(() => file.Write("greeting", ("name", "Budi"))).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => file["greeting"]);
    }

    [Fact]
    public void A_value_the_part_does_not_ask_for_is_a_mistake()
    {
        var file = PromptFile.Parse("documents.md", Text);

        Assert.Contains("name", Assert.Throws<ArgumentException>(() => file.Write("answer", ("name", "Budi"))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_part_that_is_not_there_is_named()
    {
        var file = PromptFile.Parse("documents.md", Text);

        var error = Assert.Throws<ArgumentException>(() => file["goodbye"]);

        Assert.Contains("documents.md", error.Message, StringComparison.Ordinal);
        Assert.Contains("goodbye", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("## answer\nOne.\n\n## answer\nTwo.", "twice")]
    [InlineData("## answer\n\n## greeting\nHello.", "empty")]
    [InlineData("## answer\nUse {braces.", "brace")]
    [InlineData("Only a note.", "no part")]
    public void A_file_that_cannot_be_right_is_refused(string text, string reason)
    {
        var error = Assert.Throws<FormatException>(() => PromptFile.Parse("documents.md", text));

        Assert.Contains("documents.md", error.Message, StringComparison.Ordinal);
        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }
}
