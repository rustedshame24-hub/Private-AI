using Microsoft.Extensions.Options;

namespace PrivateAI.API.Commands;

/// <summary>The checks the API makes when it starts, such as two sources with the same id, for a command that does not start it.</summary>
internal static class StartCheck
{
    /// <returns>What would stop the start; <c>null</c> when nothing does.</returns>
    public static string? ProblemOf(IServiceProvider services)
    {
        try
        {
            services.GetRequiredService<IStartupValidator>().Validate();
            services.CheckAnswerSources();
            return null;
        }
        catch (Exception exception) when (exception is OptionsValidationException or AggregateException or InvalidOperationException)
        {
            return exception.Message;
        }
    }
}
