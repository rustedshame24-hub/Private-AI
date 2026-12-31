using System.Data.Common;
using System.Globalization;
using Mediator;
using PrivateAI.API.Checking;
using PrivateAI.API.Commands;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.Learning.Application.GetEvaluationRun;
using PrivateAI.Learning.Application.ListEvaluationRuns;
using PrivateAI.Learning.Application.RunEvaluation;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Evaluating;

/// <summary>
/// The program started with <c>evaluate</c>: are the answers better now? It asks every test question the way the chat does, and
/// saves the score (<see cref="RunEvaluationCommand"/>); with <c>list</c> or <c>compare</c> it only reads earlier ones.
/// </summary>
/// <remarks>
/// A wrong answer is what it measures and not a failure, so the exit code only says whether it could measure. Wrong answers are
/// shown, which may repeat what a customer's system said: run it where its users' data may be seen.
/// </remarks>
internal sealed class EvaluateCommand(EvaluateRequest request, TextWriter output) : IProgramCommand
{
    private const int ListedRuns = 20;

    private readonly EvaluationReport _report = new(output);

    /// <returns><c>null</c> when the program is started for something else.</returns>
    public static EvaluateCommand? From(string[] args, TextWriter output) =>
        args is [EvaluateRequest.Name, .. var rest] ? new EvaluateCommand(EvaluateRequest.Read(rest), output) : null;

    public int FolderRefused(InvalidConfigurationException refusal) => new CheckReport(output).FolderRefused(refusal);

    public async Task<int> RunAsync(IServiceProvider services, CustomerSettings customer, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        try
        {
            return request switch
            {
                EvaluateRequest.Run run => await EvaluateAsync(services, sender, run.Rounds, cancellationToken),
                EvaluateRequest.List => await ListAsync(sender, cancellationToken),
                EvaluateRequest.Compare compare => await CompareAsync(sender, compare, cancellationToken),
                EvaluateRequest.Unclear unclear => Refuse(unclear.Why),
                _ => throw new InvalidOperationException($"Nothing does {request.GetType().Name}."),
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Such as a database that is down or has no tables yet.
            _report.Stopped(CauseOf(exception).Message);
            return CheckReport.Failed;
        }
    }

    private async Task<int> EvaluateAsync(IServiceProvider services, ISender sender, int rounds, CancellationToken cancellationToken)
    {
        if (StartCheck.ProblemOf(services) is { } problem)
        {
            _report.Stopped(problem);
            return CheckReport.Failed;
        }

        // The API does so when it starts. A question about a system that is down has no right answer.
        var connectors = services.GetRequiredService<ConnectorRegistry>();
        await connectors.ConnectAllAsync(cancellationToken);
        foreach (var connector in connectors.Statuses.Where(connector => !connector.Connected))
        {
            _report.NotConnected(connector.Label, connector.Failure?.Message);
        }

        var isSaved = false;
        await foreach (var update in sender.CreateStream(new RunEvaluationCommand(rounds), cancellationToken))
        {
            _report.Write(update);
            isSaved |= update is EvaluationEnded { Number: not null };
        }

        return isSaved ? CheckReport.Passed : CheckReport.Failed;
    }

    private async Task<int> ListAsync(ISender sender, CancellationToken cancellationToken)
    {
        _report.Write(await sender.Send(new ListEvaluationRunsQuery(ListedRuns), cancellationToken));
        return CheckReport.Passed;
    }

    private async Task<int> CompareAsync(ISender sender, EvaluateRequest.Compare compare, CancellationToken cancellationToken)
    {
        if (await FindAsync(sender, compare.First, cancellationToken) is not { } first
            || await FindAsync(sender, compare.Second, cancellationToken) is not { } second)
        {
            return CheckReport.Failed;
        }

        _report.Write(first, second, RunComparison.Of(first, second));
        return CheckReport.Passed;
    }

    /// <param name="name">The number of a saved run, or the file of a quality test.</param>
    private async Task<ScoredRun?> FindAsync(ISender sender, string name, CancellationToken cancellationToken)
    {
        if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
        {
            if (File.Exists(name))
            {
                return await EvaluationFile.ReadAsync(name, cancellationToken);
            }

            Refuse($"'{name}' is not the number of a run, and there is no file {Path.GetFullPath(name)}.");
            return null;
        }

        if (await sender.Send(new GetEvaluationRunQuery(number), cancellationToken) is not { } run)
        {
            _report.Stopped($"There is no run {number}. See: {EvaluateRequest.Name} list");
            return null;
        }

        return Scores.Of(run);
    }

    /// <summary>The database's own exception names its address or its table; the one around it says less, and so does the one inside.</summary>
    private static Exception CauseOf(Exception exception)
    {
        for (var cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is DbException)
            {
                return cause;
            }
        }

        return exception.GetBaseException();
    }

    private int Refuse(string why)
    {
        _report.Stopped($"{why}\n\n{EvaluateRequest.Usage}");
        return CheckReport.Failed;
    }
}
