using Mediator;

namespace PrivateAI.Chat.Application.ListModels;

/// <summary>Answers from the settings; the models themselves are not asked.</summary>
public sealed class ListModelsHandler(ChatOptions options) : IQueryHandler<ListModelsQuery, AvailableModels>
{
    public ValueTask<AvailableModels> Handle(ListModelsQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new AvailableModels(options.DefaultModel, [.. options.AllowedModels]));
}
