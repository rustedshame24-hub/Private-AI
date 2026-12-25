using Mediator;

namespace PrivateAI.API.Pipeline;

internal static class UseCasePipelineServiceCollectionExtensions
{
    /// <summary>
    /// Registers the mediator, every command and query handler of the modules, and the behaviors around them. The
    /// handlers are found by the mediator's source generator while this project is built: a message without a handler,
    /// or with two, stops the build.
    /// </summary>
    /// <remarks>
    /// The first behavior is the outermost. A behavior is only put around the messages that meet its type
    /// constraints. The generator reads this lambda from the source, so it can hold constants only.
    /// </remarks>
    public static IServiceCollection AddUseCasePipeline(this IServiceCollection services) =>
        services.AddMediator(options =>
        {
            // Not the library's default (singleton): handlers use the request's DbContext.
            options.ServiceLifetime = ServiceLifetime.Scoped;
            options.GenerateTypesAsInternal = true;
            options.PipelineBehaviors = [typeof(LoggingBehavior<,>), typeof(ValidationBehavior<,>)];
            options.StreamPipelineBehaviors = [typeof(LoggingStreamBehavior<,>)];
        });
}
