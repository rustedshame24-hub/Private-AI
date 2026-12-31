using Mediator;

namespace PrivateAI.Chat.Contracts;

/// <summary>What does the chat answer with now? Two answers to one question may differ because one of these does.</summary>
public sealed record AnswerSetupQuery : IQuery<AnswerSetup>;

/// <param name="Model">The model that answers when the user picks none.</param>
/// <param name="Temperature">How freely it writes; <c>null</c> for its own setting.</param>
/// <param name="Prompts">Version of the prompts that come with the application.</param>
/// <param name="Configuration">The version the customer's folder gives itself.</param>
/// <param name="Fingerprint">Version of what is in that folder.</param>
/// <param name="Build">The commit the application was built from.</param>
public sealed record AnswerSetup(string Model, double? Temperature, string Prompts, string Configuration, string Fingerprint, string Build);
