using PrivateAI.Application.Chat;

namespace PrivateAI.UnitTests.Application;

public sealed class ChatRequestTests
{
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Requires_a_model_name(string model)
    {
        Assert.Throws<ArgumentException>(() => new ChatRequest(model, [new ChatTurn(ChatRole.User, "Halo")]));
    }

    [Fact]
    public void Requires_at_least_one_message()
    {
        Assert.Throws<ArgumentException>(() => new ChatRequest("llama3.2:3b-instruct-q4_K_M", []));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Context_window_must_be_positive_when_given(int tokens)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ChatRequest("llama3.2:3b-instruct-q4_K_M", [new ChatTurn(ChatRole.User, "Halo")], tokens));
    }

    [Fact]
    public void Temperature_must_not_be_negative_when_given()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ChatRequest("llama3.2:3b-instruct-q4_K_M", [new ChatTurn(ChatRole.User, "Halo")], temperature: -0.1));
    }
}
