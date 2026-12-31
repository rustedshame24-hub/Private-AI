using PrivateAI.API.Checking;
using PrivateAI.API.Evaluating;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.SharedKernel.Configuration;

namespace PrivateAI.API.Commands;

/// <summary>
/// The program started to do one thing and end, instead of as a server. It has the API's own services, serves nothing, and starts
/// no background work.
/// </summary>
internal interface IProgramCommand
{
    /// <summary>Reports a customer folder that cannot be used; nothing else can be done then.</summary>
    /// <returns>The exit code.</returns>
    int FolderRefused(InvalidConfigurationException refusal);

    /// <param name="services">The API's own services, not started.</param>
    /// <returns>The exit code.</returns>
    Task<int> RunAsync(IServiceProvider services, CustomerSettings customer, CancellationToken cancellationToken);
}

internal static class ProgramCommand
{
    /// <returns><c>null</c> when the program is started as a server.</returns>
    public static IProgramCommand? From(string[] args, TextWriter output) =>
        CheckCommand.From(args, output) ?? (IProgramCommand?)EvaluateCommand.From(args, output);
}
