using Mediator;
using Microsoft.Extensions.Options;
using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.TryQuestion;
using PrivateAI.Chat.Domain;
using PrivateAI.Infrastructure.Customers;
using PrivateAI.SharedKernel.Configuration;
using PrivateAI.Sources.Connectors;

namespace PrivateAI.API.Checking;

/// <summary>
/// The program started with <c>check</c> instead of as a server: is the customer's folder right, and does every connector
/// work? With a connector's id only that one is checked, and its test questions are asked to the real model.
/// </summary>
/// <remarks>
/// It serves nothing, saves nothing, and starts no background work. The report has no data of a system in it, only how
/// many records a call found.
/// </remarks>
/// <param name="connectorId">The one connector to check; <c>null</c> for all.</param>
internal sealed class CheckCommand(string? connectorId, TextWriter output)
{
    private const string Name = "check";

    private readonly CheckReport _report = new(output);

    /// <returns><c>null</c> when the program is started as a server.</returns>
    public static CheckCommand? From(string[] args, TextWriter output) => args switch
    {
        [Name, var id, ..] when !id.StartsWith('-') => new CheckCommand(id, output),
        [Name, ..] => new CheckCommand(connectorId: null, output),
        _ => null,
    };

    /// <summary>Reports a customer folder that cannot be used; there is nothing else to check then.</summary>
    /// <returns>The exit code.</returns>
    public int FolderRefused(InvalidConfigurationException refusal)
    {
        _report.Heading("Customer folder");
        foreach (var problem in refusal.Problems)
        {
            _report.Problem(problem.ToString());
        }

        return _report.Finish();
    }

    /// <param name="services">The API's own services, not started.</param>
    /// <returns>The exit code.</returns>
    public async Task<int> RunAsync(IServiceProvider services, CustomerSettings customer, CancellationToken cancellationToken)
    {
        _report.Heading($"Customer {customer.Name}, configuration version {customer.Version}");
        if (!CanStart(services))
        {
            return _report.Finish();
        }

        _report.Ok("customer folder");
        var connectors = customer.Connectors.Where(connector => connectorId is null || connector.Id == connectorId).ToList();
        if (connectorId is not null && connectors.Count == 0)
        {
            _report.Problem($"there is no connector '{connectorId}'. The connectors are: {string.Join(", ", customer.Connectors.Select(connector => connector.Id))}");
        }
        else if (connectors.Count == 0)
        {
            _report.Note("no connectors");
        }

        foreach (var connector in connectors)
        {
            if (customer.Sources.TurnedOff.Contains(connector.SourceId))
            {
                ReportTurnedOff(connector);
                continue;
            }

            var isConnected = await CheckConnectorAsync(services, connector, cancellationToken);
            if (connectorId is not null && isConnected && connector.TestQuestions.Count > 0)
            {
                await AskTestQuestionsAsync(services, connector, cancellationToken);
            }
        }

        return _report.Finish();
    }

    /// <summary>The checks the API makes when it starts, such as two sources with the same id.</summary>
    private bool CanStart(IServiceProvider services)
    {
        try
        {
            services.GetRequiredService<IStartupValidator>().Validate();
            services.CheckAnswerSources();
            return true;
        }
        catch (Exception exception) when (exception is OptionsValidationException or AggregateException or InvalidOperationException)
        {
            _report.Problem(exception.Message);
            return false;
        }
    }

    /// <summary>Nothing reaches such a system. That is fine, unless it is the one that was to be checked.</summary>
    private void ReportTurnedOff(ConnectorDefinition connector)
    {
        _report.Heading($"Connector {connector.Id} ({connector.Source.Label})");
        const string TurnedOff = "turned off in customer.json, so it was not checked";
        if (connectorId is null)
        {
            _report.Note(TurnedOff);
        }
        else
        {
            _report.Problem(TurnedOff);
        }
    }

    /// <returns>Whether the system can be asked.</returns>
    private async Task<bool> CheckConnectorAsync(IServiceProvider services, ConnectorDefinition connector, CancellationToken cancellationToken)
    {
        // Without a user name or a query, which may hold a secret.
        var address = connector.Url.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
        _report.Heading($"Connector {connector.Id} ({connector.Source.Label}) at {address}");

        await services.GetRequiredService<ConnectorRegistry>().ConnectAsync(connector.Id, cancellationToken);
        var status = StatusOf(services, connector);
        if (status.Connected)
        {
            _report.Ok("connected");
            foreach (var tool in status.Tools)
            {
                CheckTool(connector, tool);
            }
        }
        else
        {
            _report.Problem($"not connected: {Explain(status.Failure)}");
        }

        if (connector.Source.Words.Data.Count == 0)
        {
            _report.Note("no words for its data in its file (source.dataWords), so a user is asked more often whether a message goes on from the one before it");
        }

        if (connector.TestQuestions.Count == 0)
        {
            _report.Note("no test questions in its file");
        }
        else if (!status.Connected)
        {
            _report.Note($"{connector.TestQuestions.Count} test question(s) not asked");
        }
        else if (connectorId is null)
        {
            _report.Note($"{connector.TestQuestions.Count} test question(s) not asked. Ask them with: {Name} {connector.Id}");
        }

        return status.Connected;
    }

    private void CheckTool(ConnectorDefinition connector, ConnectorToolStatus tool)
    {
        if (tool.Active)
        {
            _report.Ok($"tool {tool.Name}");
            return;
        }

        var line = $"tool {tool.Name}: {tool.Reason}{(tool.Sha256 is { } sha256 ? $" sha256: {sha256}" : string.Empty)}";
        if (connector.AsksFor(tool.Name))
        {
            _report.Problem(line);
        }
        else
        {
            _report.Note(line); // The file does not ask for it.
        }
    }

    private async Task AskTestQuestionsAsync(IServiceProvider services, ConnectorDefinition connector, CancellationToken cancellationToken)
    {
        _report.Heading($"Test questions for {connector.Id}, asked to {services.GetRequiredService<ChatOptions>().DefaultModel}");
        foreach (var test in connector.TestQuestions)
        {
            TriedQuestion tried;
            try
            {
                // Its own scope, as every request has.
                await using var scope = services.CreateAsyncScope();
                tried = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new TryQuestionQuery(test.Question), cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Whatever it is, such as a model or a database that is down, the next question may still say something.
                _report.Problem($"\"{test.Question}\" could not be asked: {exception.Message}");
                continue;
            }

            Judge(connector, test, tried, StatusOf(services, connector));
        }
    }

    private void Judge(ConnectorDefinition connector, ConnectorTestQuestion test, TriedQuestion tried, ConnectorStatus status)
    {
        if (tried.HintFailure is { } hintFailure)
        {
            _report.Note($"the documents could not be searched, so the source was chosen without them: {hintFailure.Message}");
        }

        // The model may call a tool twice; the call that comes closest counts.
        var call = tried.ToolCalls.Where(made => made.Name == test.Tool).MinBy(made => test.Mistakes(made.Arguments).Count);
        if (tried.Source.Value != connector.Id)
        {
            _report.Problem($"\"{test.Question}\": answered from {tried.Label}, expected {connector.Source.Label}");
        }
        else if (call is null)
        {
            var called = tried.ToolCalls.Count == 0 ? "no tool was called" : $"called {string.Join(", ", tried.ToolCalls.Select(made => made.Name))}";
            _report.Problem($"\"{test.Question}\": {called}, expected {test.Tool}");
        }
        else if (test.Mistakes(call.Arguments) is { Count: > 0 } mistakes)
        {
            _report.Problem($"\"{test.Question}\": {test.Tool}: {string.Join("; ", mistakes)}");
        }
        else if (!call.Succeeded)
        {
            var reason = status.Connected ? "The system refused it, or no word list knows a word of the question." : Explain(status.Failure);
            _report.Problem($"\"{test.Question}\": the call of {test.Tool} failed. {reason}");
        }
        else
        {
            _report.Ok($"\"{test.Question}\" -> {Describe(call)}, {call.RecordCount} record(s)");
            if (test.Additions(call.Arguments) is { Count: > 0 } additions)
            {
                _report.Note($"the model added what the question does not ask for: {string.Join(", ", additions)}");
            }

            if (tried.LeftOut.Count > 0)
            {
                _report.Note($"left out, as the question does not mention it: {string.Join(", ", tried.LeftOut)}");
            }
        }
    }

    private static ConnectorStatus StatusOf(IServiceProvider services, ConnectorDefinition connector) =>
        services.GetRequiredService<ConnectorRegistry>().Statuses.First(status => status.Id == connector.Id);

    private static string Describe(MessageToolCall call)
    {
        var filledIn = call.Arguments.Where(argument => !ToolParameters.IsNothing(argument.Value)).Select(argument => $"{argument.Key}: {argument.Value}");
        return string.Join(", ", filledIn) is { Length: > 0 } arguments ? $"{call.Name} ({arguments})" : call.Name;
    }

    /// <summary>What went wrong, with the technical reason behind it when there is one.</summary>
    private static string Explain(RemoteToolServerException? failure) => failure switch
    {
        null => "The system was not tried.",
        { InnerException: { } cause } => $"{failure.Message} {cause.Message}",
        _ => failure.Message,
    };
}
