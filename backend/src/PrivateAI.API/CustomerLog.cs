using PrivateAI.Infrastructure.Customers;

namespace PrivateAI.API;

/// <summary>Writes at the start which customer configuration this is, so a log tells what the application ran with.</summary>
internal static partial class CustomerLog
{
    private const string None = "none";

    public static void Write(ILogger logger, CustomerSettings customer) =>
        LogCustomer(
            logger,
            customer.Name,
            customer.Version,
            Names(customer.Connectors.Select(connector => connector.Id)),
            Names(customer.Sources.TurnedOff.Select(source => source.Value).Order(StringComparer.Ordinal)));

    private static string Names(IEnumerable<string> names) => string.Join(", ", names) is { Length: > 0 } joined ? joined : None;

    [LoggerMessage(EventId = 1, Level = LogLevel.Information,
        Message = "Customer {Customer}, configuration version {Version}; connectors: {Connectors}; answer sources turned off: {TurnedOff}")]
    private static partial void LogCustomer(ILogger logger, string customer, string version, string connectors, string turnedOff);
}
