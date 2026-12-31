using PrivateAI.Chat.Application;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.Infrastructure.Customers;

/// <summary>What differs per customer, read from one folder (<see cref="CustomerFolder"/>). It holds no secret.</summary>
/// <param name="Version">The version the customer's folder gives itself, for the log.</param>
/// <param name="Fingerprint">Tells two folders apart also when that version was not raised (<see cref="SharedKernel.Configuration.Fingerprint"/>).</param>
/// <param name="SystemPrompt">The instructions every conversation starts with.</param>
/// <param name="Sources">The customer's names for the answer sources, and which are turned off.</param>
/// <param name="Models">Replaces the environment's chat models; <c>null</c> keeps them.</param>
/// <param name="Connectors">The systems the connector files describe, also those that are turned off.</param>
public sealed record CustomerSettings(
    string Name,
    string Version,
    string Fingerprint,
    string SystemPrompt,
    AnswerSourceSettings Sources,
    CustomerModels? Models,
    IReadOnlyList<ConnectorDefinition> Connectors);

/// <summary>The chat models of a customer; see <see cref="ChatOptions"/> for what each list means.</summary>
public sealed record CustomerModels(string Default, IReadOnlyList<string> Allowed, IReadOnlyList<string> ThinkingOff);
