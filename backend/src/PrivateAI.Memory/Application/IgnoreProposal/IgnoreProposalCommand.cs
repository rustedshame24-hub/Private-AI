using Mediator;

namespace PrivateAI.Memory.Application.IgnoreProposal;

/// <summary>The user does not want this to be remembered. Answers <c>false</c> when there is no such proposal.</summary>
public sealed record IgnoreProposalCommand(Guid Id) : ICommand<bool>;
