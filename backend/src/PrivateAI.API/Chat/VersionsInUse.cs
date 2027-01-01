using System.Reflection;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.Memory.Application;
using PrivateAI.SharedKernel.Prompts;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Chat;

/// <summary>What this application answers with: its prompts, the customer's folder, and the commit it was built from.</summary>
internal static class VersionsInUse
{
    /// <summary>As much of a commit's id as Git needs to find it.</summary>
    private const int CommitLength = 12;

    private const string Unknown = "unknown";

    public static AnswerVersions Of(CustomerSettings customer) => new(
        PromptVersion.Of([.. ChatPrompts.All, .. ConnectorPrompts.All, .. MemoryPrompts.All]).Value,
        customer.Version,
        customer.Fingerprint,
        CommitIn(typeof(VersionsInUse).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion));

    /// <param name="version">Such as "1.0.0+54a808501c64...": .NET writes the commit after the plus when it builds in a Git folder.</param>
    internal static string CommitIn(string? version) =>
        version?.Split('+') is [_, { Length: >= CommitLength } commit] ? commit[..CommitLength] : Unknown;
}
