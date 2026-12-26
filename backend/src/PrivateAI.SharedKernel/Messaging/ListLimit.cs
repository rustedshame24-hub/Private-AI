namespace PrivateAI.SharedKernel.Messaging;

/// <summary>How many rows a list may return: the same rule for every list the API offers.</summary>
public static class ListLimit
{
    /// <summary>Rows returned when the caller does not ask for a number.</summary>
    public const int Default = 50;

    /// <summary>Most rows a caller may ask for.</summary>
    public const int Max = 200;

    /// <param name="limit">What the caller asked for; <c>null</c> for <see cref="Default"/>.</param>
    /// <returns><c>null</c> when the limit may be used.</returns>
    public static InvalidInput? Validate(int? limit) =>
        limit is < 1 or > Max ? new InvalidInput("limit", $"limit must be between 1 and {Max}.") : null;
}
