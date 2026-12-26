using PrivateAI.API.Pipeline;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Api.Pipeline;

/// <summary>Invalid input comes back as a value, and the handler never sees it.</summary>
public sealed class ValidationBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ValidationBehavior<TestQuery, Validated<string>> _behavior = new(new TestQueryValidator());
    private int _handled;

    [Fact]
    public async Task Valid_input_reaches_the_handler()
    {
        var result = await SendAsync(new TestQuery("benar"));

        Assert.Null(result.Invalid);
        Assert.Equal("benar!", result.Value);
        Assert.Equal(1, _handled);
    }

    [Fact]
    public async Task Invalid_input_is_returned_without_running_the_handler()
    {
        var result = await SendAsync(new TestQuery("salah"));

        Assert.Equal(new InvalidInput("text", "'salah' is not allowed."), result.Invalid);
        Assert.Equal(0, _handled);
    }

    private ValueTask<Validated<string>> SendAsync(TestQuery query) =>
        _behavior.Handle(
            query,
            (message, _) =>
            {
                _handled++;
                return ValueTask.FromResult(Validated.Accept($"{message.Text}!"));
            },
            Ct);
}
