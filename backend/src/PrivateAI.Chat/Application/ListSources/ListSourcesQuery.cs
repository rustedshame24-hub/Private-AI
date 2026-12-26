using Mediator;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application.ListSources;

/// <summary>Where can an answer come from?</summary>
public sealed record ListSourcesQuery : IQuery<IReadOnlyList<SourceDetails>>;

/// <summary>An answer source as the user sees it.</summary>
/// <param name="Label">Its name for this customer.</param>
/// <param name="About">What can be asked; <c>null</c> for a source that is not listed on the start page.</param>
/// <param name="System">The system its data comes from; <c>null</c> when it looks nothing up in one.</param>
public sealed record SourceDetails(SourceId Id, string Label, string? About, string? System);
