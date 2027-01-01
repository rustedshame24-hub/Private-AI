using Mediator;
using PrivateAI.Memory.Domain;

namespace PrivateAI.Memory.Application.ProposeNote;

/// <summary>
/// Did the user just say something worth remembering? Asked after a reply, of that reply. <c>null</c> when there is nothing to
/// propose, which is most of the time.
/// </summary>
public sealed record ProposeNoteCommand(Guid ConversationId, Guid ReplyId) : ICommand<OpenProposal?>;

/// <summary>What the user is asked about.</summary>
/// <param name="Text">In their own words.</param>
public sealed record OpenProposal(Guid Id, Guid ConversationId, Guid ReplyId, string Text, NoteKind Kind)
{
    internal static OpenProposal Of(MemoryProposal proposal) =>
        new(proposal.Id, proposal.ConversationId, proposal.ReplyId, proposal.Text!, proposal.Kind);
}
