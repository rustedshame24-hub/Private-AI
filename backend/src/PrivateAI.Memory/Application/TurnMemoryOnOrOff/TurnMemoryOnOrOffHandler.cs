using Mediator;
using PrivateAI.Memory.Domain;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Memory.Application.TurnMemoryOnOrOff;

/// <summary>Use case "the user says whether notes and earlier conversations may be used".</summary>
public sealed class TurnMemoryOnOrOffHandler(IMemorySettingsRepository settings, IMemoryUnitOfWork unitOfWork, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<TurnMemoryOnOrOffCommand>
{
    public async ValueTask<Unit> Handle(TurnMemoryOnOrOffCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await settings.GetAsync(cancellationToken) is { } saved)
        {
            saved.Turn(command.IsOn, clock.GetUtcNow());
        }
        else
        {
            settings.Add(MemorySettings.Of(user, command.IsOn, clock.GetUtcNow()));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Unit.Value;
    }
}
