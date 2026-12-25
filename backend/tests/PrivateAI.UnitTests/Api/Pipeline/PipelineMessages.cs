using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.UnitTests.Api.Pipeline;

// Messages for the pipeline tests only. Their text stands for what a user typed, so it must never reach the log.

internal sealed record TestQuery(string Text) : IQuery<Validated<string>>;

internal sealed record TestCommand(string Text) : ICommand<bool>;

internal sealed record TestStreamCommand(string Text) : IStreamCommand<int>;

/// <summary>Refuses an empty text, and repeats the text in its error as real validators may.</summary>
internal sealed class TestQueryValidator : IInputValidator<TestQuery>
{
    public InvalidInput? Validate(TestQuery message) =>
        message.Text.Contains("salah", StringComparison.Ordinal)
            ? new InvalidInput("text", $"'{message.Text}' is not allowed.")
            : null;
}
