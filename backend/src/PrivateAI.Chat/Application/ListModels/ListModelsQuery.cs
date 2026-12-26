using Mediator;

namespace PrivateAI.Chat.Application.ListModels;

/// <summary>Which models can the user choose from?</summary>
public sealed record ListModelsQuery : IQuery<AvailableModels>;

/// <summary>The models a message may name, and the one used when it names none.</summary>
public sealed record AvailableModels(string DefaultModel, IReadOnlyList<string> AllowedModels);
