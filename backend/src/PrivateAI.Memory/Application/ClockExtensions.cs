namespace PrivateAI.Memory.Application;

internal static class ClockExtensions
{
    /// <summary>The user's date.</summary>
    public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
}
