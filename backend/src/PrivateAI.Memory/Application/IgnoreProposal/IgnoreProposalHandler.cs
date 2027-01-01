using Mediator;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application.IgnoreProposal;

/// <summary>Use case "the user does not want this to be remembered". When they say it again they are not asked again.</summary>
public sealed class IgnoreProposalHandler(IProposalRepository proposals, IMemoryUnitOfWork unitOfWork, TimeProvider clock) : ICommandHandler<IgnoreProposalCommand, bool>
{
    public async ValueTask<bool> Handle(IgnoreProposalCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await proposals.GetAsync(command.Id, cancellationToken) is not { } proposal)
        {
            return false;
        }

        if (proposal.Status == ProposalStatus.Open)
        {
            proposal.Ignored(clock.GetUtcNow());
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return true;
    }
}
