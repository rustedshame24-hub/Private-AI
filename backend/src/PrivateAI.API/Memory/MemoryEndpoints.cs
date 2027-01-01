using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Memory.Application.ChangeNote;
using PrivateAI.Memory.Application.DeleteAllNotes;
using PrivateAI.Memory.Application.DeleteNote;
using PrivateAI.Memory.Application.IgnoreProposal;
using PrivateAI.Memory.Application.ListNotes;
using PrivateAI.Memory.Application.ProposeNote;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.Memory.Application.TurnMemoryOnOrOff;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Memory;

/// <summary>/api/memories: what the user wants to be remembered, and whether it is used.</summary>
internal static class MemoryEndpoints
{
    public static IEndpointRouteBuilder MapMemoryEndpoints(this IEndpointRouteBuilder app)
    {
        var memories = app.MapGroup("/api/memories").WithTags("Memory");

        memories.MapGet("/", ListAsync)
            .WithName("ListMemories")
            .WithSummary("Everything that is remembered of the user, and whether it is used");

        memories.MapPost("/", SaveAsync)
            .WithName("SaveMemory")
            .WithSummary("Remember something")
            .WithDescription("It is saved also when an earlier note is about nearly the same (mayReplace): delete that one when the user says it is replaced.");

        memories.MapPut("/{id:guid}", ChangeAsync)
            .WithName("ChangeMemory")
            .WithSummary("Change a note");

        memories.MapDelete("/{id:guid}", DeleteAsync)
            .WithName("DeleteMemory")
            .WithSummary("Forget a note for good");

        memories.MapDelete("/", DeleteAllAsync)
            .WithName("DeleteAllMemories")
            .WithSummary("Forget every note for good");

        memories.MapPut("/settings", TurnAsync)
            .WithName("TurnMemoryOnOrOff")
            .WithSummary("Use notes and earlier conversations or not; nothing is deleted");

        memories.MapPost("/proposals", ProposeAsync)
            .WithName("ProposeMemory")
            .WithSummary("Ask whether the user just said something worth remembering")
            .WithDescription(
                "For a reply that was just finished. The model is asked only when the message tells something about the user and was answered " +
                "by the model itself. 204 when there is nothing to propose, and when a next reply begins meanwhile. Nothing is remembered " +
                "until the user saves it: POST /api/memories with proposalId.")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        memories.MapDelete("/proposals/{id:guid}", IgnoreAsync)
            .WithName("IgnoreMemoryProposal")
            .WithSummary("Do not remember this, and do not propose it again");

        return app;
    }

    private static async Task<Ok<MemoriesResponse>> ListAsync(ISender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(MemoriesResponse.From(await sender.Send(new ListNotesQuery(), cancellationToken)));

    private static async Task<Results<Created<MemorySavedResponse>, ValidationProblem>> SaveAsync(
        SaveMemoryRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new SaveNoteCommand(request.Text, request.Kind, request.ValidUntil, request.ConversationId, request.ProposalId), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Created((string?)null, MemorySavedResponse.From(result.Value));
    }

    private static async Task<Results<Ok<MemoryNoteResponse>, ValidationProblem, ProblemHttpResult>> ChangeAsync(
        Guid id, ChangeMemoryRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ChangeNoteCommand(id, request.Text, request.Kind, request.ValidUntil), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return result.Value is { } note ? TypedResults.Ok(MemoryNoteResponse.From(note)) : NotFound(id);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new DeleteNoteCommand(id), cancellationToken) ? TypedResults.NoContent() : NotFound(id);

    private static async Task<NoContent> DeleteAllAsync(ISender sender, CancellationToken cancellationToken)
    {
        await sender.Send(new DeleteAllNotesCommand(), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<NoContent> TurnAsync(MemorySettingsRequest request, ISender sender, CancellationToken cancellationToken)
    {
        await sender.Send(new TurnMemoryOnOrOffCommand(request.IsOn), cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MemoryProposalResponse>, NoContent>> ProposeAsync(
        ProposeMemoryRequest request, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new ProposeNoteCommand(request.ConversationId, request.ReplyId), cancellationToken) is { } proposal
            ? TypedResults.Ok(MemoryProposalResponse.From(proposal))
            : TypedResults.NoContent();

    private static async Task<Results<NoContent, ProblemHttpResult>> IgnoreAsync(Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new IgnoreProposalCommand(id), cancellationToken) ? TypedResults.NoContent() : NotFound(id, "Proposal");

    private static ProblemHttpResult NotFound(Guid id, string what = "Note") =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: $"{what} not found",
            detail: $"{what} {id} does not exist (anymore).",
            extensions: new Dictionary<string, object?> { ["code"] = $"{what}NotFound" });
}
