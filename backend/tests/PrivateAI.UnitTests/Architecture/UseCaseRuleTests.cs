using System.Reflection;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PrivateAI.API;
using PrivateAI.API.Knowledge;
using PrivateAI.API.Learning;
using PrivateAI.API.Memory;
using PrivateAI.API.Pipeline;
using PrivateAI.SharedKernel.Messaging;
using PrivateAI.UnitTests.Api;

namespace PrivateAI.UnitTests.Architecture;

/// <summary>
/// Every use case is one message with one handler, reached through the mediator, so what the pipeline does applies to
/// all of them (ADR-0023). A message without a handler, or with two, already stops the build.
/// </summary>
public sealed class UseCaseRuleTests
{
    private static readonly Assembly Api = typeof(UseCasePipelineServiceCollectionExtensions).Assembly;

    private static readonly Assembly[] Modules =
        [
            .. new[]
            {
                "PrivateAI.Chat", "PrivateAI.Chat.Contracts", "PrivateAI.Knowledge", "PrivateAI.Knowledge.Contracts", "PrivateAI.Learning", "PrivateAI.Memory", "PrivateAI.Sources",
            }.Select(Assembly.Load),
        ];

    /// <summary>The services an endpoint may take.</summary>
    private static readonly Type[] EndpointServices = [typeof(ISender), typeof(ILoggerFactory)];

    /// <summary>What the API registers for the use cases: handlers, shared services, settings and validators.</summary>
    private static readonly IServiceCollection UseCaseServices = RegisterUseCases();

    /// <summary>A handler, repository, shared service, registry or settings object in an endpoint would skip the pipeline.</summary>
    [Fact]
    public void Endpoints_reach_the_modules_only_through_the_mediator()
    {
        var parameters = Api.GetTypes()
            .Where(type => type.Name.EndsWith("Endpoints", StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .SelectMany(method => method.GetParameters())
            .ToList();

        var violations = parameters
            .Where(parameter => IsService(parameter.ParameterType) && !EndpointServices.Contains(parameter.ParameterType))
            .Select(parameter => $"{parameter.Member.DeclaringType!.Name}.{parameter.Member.Name}: {parameter.ParameterType.Name}");

        Assert.True(parameters.Count(parameter => parameter.ParameterType == typeof(ISender)) >= 10, "The endpoint handlers were not found.");
        Assert.Empty(violations);
    }

    /// <summary>An unregistered validator would fail every request of its message; better to know it here.</summary>
    [Fact]
    public void Every_validator_is_registered()
    {
        var registered = UseCaseServices
            .Where(service => IsValidator(service.ServiceType))
            .Select(service => (service.ServiceType, service.ImplementationType))
            .ToHashSet();

        var validators = Modules
            .SelectMany(module => module.GetTypes())
            .SelectMany(type => type.GetInterfaces().Where(IsValidator).Select(contract => (contract, (Type?)type)))
            .ToList();

        Assert.Equal(12, validators.Count);
        Assert.Empty(validators.Except(registered));
    }

    /// <summary>
    /// A message has a validator exactly when it answers with <see cref="Validated{T}"/>: without the second the
    /// refusal has nowhere to go, and without the first the pipeline cannot run.
    /// </summary>
    [Fact]
    public void A_message_has_input_rules_exactly_when_its_response_can_refuse_input()
    {
        var types = Modules.SelectMany(module => module.GetTypes()).ToList();
        var checkedMessages = types
            .SelectMany(type => type.GetInterfaces().Where(IsValidator).Select(contract => contract.GenericTypeArguments[0].Name))
            .Order();
        var refusingMessages = types
            .Where(type => type.IsAssignableTo(typeof(IMessage)) && !type.IsAbstract)
            .Where(type => type.GetInterfaces().Any(contract =>
                contract.IsGenericType && contract.GenericTypeArguments[0].IsAssignableTo(typeof(IValidated))))
            .Select(type => type.Name)
            .Order();

        Assert.Equal(refusingMessages, checkedMessages);
    }

    /// <summary>Repositories find, add and delete; when a command's changes are written is up to its unit of work.</summary>
    [Fact]
    public void Repositories_do_not_save()
    {
        var repositories = Modules
            .SelectMany(module => module.GetTypes())
            .Where(type => type.IsInterface && type.Name.EndsWith("Repository", StringComparison.Ordinal))
            .ToList();

        var saving = repositories
            .SelectMany(type => type.GetMethods())
            .Where(method => method.Name.StartsWith("Save", StringComparison.Ordinal))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}");

        Assert.Equal(14, repositories.Count);
        Assert.Empty(saving);
    }

    /// <summary>A query that saves, or a shared service that saves halfway through a command, would be hard to notice.</summary>
    [Fact]
    public void Only_command_handlers_take_a_unit_of_work()
    {
        var holders = Modules
            .SelectMany(module => module.GetTypes())
            .Where(type => type.GetConstructors()
                .SelectMany(constructor => constructor.GetParameters())
                .Any(parameter => parameter.ParameterType.Name.EndsWith("UnitOfWork", StringComparison.Ordinal)))
            .ToList();

        Assert.NotEmpty(holders);
        Assert.Empty(holders.Where(type => !type.GetInterfaces().Any(IsCommandHandler)).Select(type => type.Name));
    }

    private static bool IsCommandHandler(Type type) =>
        type.IsGenericType
        && (type.GetGenericTypeDefinition() == typeof(ICommandHandler<,>)
            || type.GetGenericTypeDefinition() == typeof(IStreamCommandHandler<,>));

    private static bool IsValidator(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IInputValidator<>);

    /// <summary>Registered by the API, or a port of a module, which an adapter registers.</summary>
    private static bool IsService(Type type) =>
        UseCaseServices.Any(service => service.ServiceType == type) || (type.IsInterface && Modules.Contains(type.Assembly));

    private static IServiceCollection RegisterUseCases()
    {
        var builder = WebApplication.CreateSlimBuilder();
        return builder.Services
            .AddUseCasePipeline()
            .AddChatUseCases(builder.Configuration, SomeCustomer.Settings)
            .AddKnowledgeUseCases(builder.Configuration)
            .AddLearningUseCases()
            .AddMemory(builder.Configuration);
    }
}
