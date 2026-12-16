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
}
