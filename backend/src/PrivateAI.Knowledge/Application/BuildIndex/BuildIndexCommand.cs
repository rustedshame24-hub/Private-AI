using Mediator;

namespace PrivateAI.Knowledge.Application.BuildIndex;

/// <summary>
/// Make sure the index in use was built with today's settings, and build it again when it was not. Sent by the background
/// worker when the API starts, before it processes documents.
/// </summary>
public sealed record BuildIndexCommand : ICommand<BuildIndexOutcome>;

/// <summary>What <see cref="BuildIndexCommand"/> did.</summary>
public abstract record BuildIndexOutcome;

/// <summary>The index in use already has today's recipe.</summary>
public sealed record IndexUpToDate : BuildIndexOutcome;

/// <summary>A new index is in use.</summary>
/// <param name="Documents">How many documents it has.</param>
/// <param name="Chunks">How many chunks they gave.</param>
/// <param name="Replaced">What the index before it was built with; <c>null</c> when the documents could not be searched before.</param>
public sealed record IndexBuilt(int Documents, int Chunks, IndexRecipe? Replaced) : BuildIndexOutcome;
