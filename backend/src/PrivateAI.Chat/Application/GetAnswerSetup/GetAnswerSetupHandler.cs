using Mediator;
using PrivateAI.Chat.Contracts;
using PrivateAI.Chat.Domain;

namespace PrivateAI.Chat.Application.GetAnswerSetup;

/// <summary>The settings and versions every answer is made with, as its trace keeps them.</summary>
public sealed class GetAnswerSetupHandler(ChatOptions options, AnswerVersions versions) : IQueryHandler<AnswerSetupQuery, AnswerSetup>
{
    public ValueTask<AnswerSetup> Handle(AnswerSetupQuery query, CancellationToken cancellationToken) =>
        ValueTask.FromResult(new AnswerSetup(
            options.DefaultModel, options.Temperature, versions.Prompts, versions.Configuration, versions.Fingerprint, versions.Build));
}
