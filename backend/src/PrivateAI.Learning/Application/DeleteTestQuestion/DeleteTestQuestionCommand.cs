using Mediator;

namespace PrivateAI.Learning.Application.DeleteTestQuestion;

/// <summary>Someone deletes a test question. Answers <c>false</c> when there is no such question.</summary>
public sealed record DeleteTestQuestionCommand(Guid Id) : ICommand<bool>;
