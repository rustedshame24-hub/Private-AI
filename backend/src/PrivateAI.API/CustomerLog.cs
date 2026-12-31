using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Customers;

namespace PrivateAI.API;

/// <summary>Writes at the start which customer configuration, prompts and build these are, so a log tells what the application ran with.</summary>
internal static partial class CustomerLog
{
    private const string None = "none";

    public static void Write(ILogger logger, CustomerSettings customer, AnswerVersions versions) =>
        LogCustomer(
            logger,
            customer.Name,
            versions.Configuration,
            versions.Fingerprint,
            versions.Prompts,
            versions.Build,
            Names(customer.Connectors.Select(connector => connector.Id)),
            Names(customer.Sources.TurnedOff.Select(source => source.Value).Order(StringComparer.Ordinal)));

    private static string Names(IEnumerable<string> names) => string.Join(", ", names) is { Length: > 0 } joined ? joined : None;

    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "Customer {Customer}, configuration version {Version} ({Fingerprint}), prompts {Prompts}, build {Build}; connectors: {Connectors}; answer sources turned off: {TurnedOff}")]
    private static partial void LogCustomer(
        ILogger logger, string customer, string version, string fingerprint, string prompts, string build, string connectors, string turnedOff);
}
