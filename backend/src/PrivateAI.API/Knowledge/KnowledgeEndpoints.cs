using System.Diagnostics;
using System.Globalization;
using Mediator;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.Knowledge.Application;
using PrivateAI.Knowledge.Application.DeleteDocument;
using PrivateAI.Knowledge.Application.GetIndexStatus;
using PrivateAI.Knowledge.Application.ListDocuments;
using PrivateAI.Knowledge.Application.SearchKnowledge;
using PrivateAI.Knowledge.Application.UploadDocument;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Knowledge;

/// <summary>/api/knowledge: upload, list, delete and search the documents the AI may answer from.</summary>
internal static class KnowledgeEndpoints
{
    private const string FileField = "file";
    private const string ReplacesField = "replaces";
    private const string KeepBothField = "keepBoth";

    public static IEndpointRouteBuilder MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        var knowledge = app.MapGroup("/api/knowledge").WithTags("Knowledge");

        knowledge.MapPost("/documents", UploadAsync)
            .AddEndpointFilter<AllowedOriginFilter>()
            .WithName("UploadDocument")
            .WithSummary($"Upload a PDF, DOCX, TXT or Markdown file (multipart/form-data, field '{FileField}')")
            .WithDescription(
                "Answers 202 as soon as the text is extracted and stored; the document is 'processing' until the " +
                "background worker has indexed it, then 'ready' (or 'failed' with a reason). Poll the list to follow it. " +
                $"For a newer version of a ready document, send that document's id in the field '{ReplacesField}': it is searched " +
                "until the new one is ready, and is 'replaced' from then on. A file with the name of a document in force is " +
                $"refused with 409 and code SameFileName, unless it says which it is: '{ReplacesField}', or '{KeepBothField}' = true " +
                "for a document of its own.")
            // Besides documenting the form, this makes routing answer 415 to any other content type.
            .Accepts<UploadDocumentForm>("multipart/form-data")
            .Produces<KnowledgeDocumentResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        knowledge.MapGet("/documents", ListAsync)
            .WithName("ListDocuments")
            .WithSummary($"List documents with their status, newest upload first (limit 1-{ListLimit.Max}, default {ListLimit.Default})");

        knowledge.MapDelete("/documents/{id:guid}", DeleteAsync)
            .WithName("DeleteDocument")
            .WithSummary("Delete a document: hidden at once, then its search index entries and its text are removed in the background");

        knowledge.MapPost("/search", SearchAsync)
            .WithName("SearchKnowledge")
            .WithSummary("Find the passages that best answer a question, with their sources")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        knowledge.MapGet("/index", GetIndexAsync)
            .WithName("GetKnowledgeIndex")
            .WithSummary("Whether the documents can be searched, and how far the index is when it is being built again");

        return app;
    }

    /// <summary>
    /// Reads the form itself instead of binding an IFormFile parameter, so <see cref="AllowedOriginFilter"/>
    /// runs before a single byte of the body is read.
    /// </summary>
    private static async Task<IResult> UploadAsync(HttpRequest request, ISender sender, CancellationToken cancellationToken)
    {
        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException)
        {
            return FileError("The request is not a valid multipart form.");
        }

        if (form.Files.Count != 1 || form.Files.GetFile(FileField) is not { } file)
        {
            return FileError($"Send exactly one file in the '{FileField}' field.");
        }

        if (!TryRead(form, ReplacesField, out Guid? replacesId))
        {
            return new InvalidInput(ReplacesField, "Send the id of the document this file is a newer version of.").ToValidationProblem();
        }

        if (!TryRead(form, KeepBothField, out bool? keepBoth))
        {
            return new InvalidInput(KeepBothField, "Send true or false.").ToValidationProblem();
        }

        await using var content = file.OpenReadStream();
        var result = await sender.Send(
            new UploadDocumentCommand(file.FileName, content, replacesId, keepBoth ?? false), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return result.Value switch
        {
            DocumentAccepted accepted => TypedResults.Accepted((string?)null, KnowledgeDocumentResponse.From(accepted.Document)),
            UnreadableDocument unreadable => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "The document cannot be read",
                detail: unreadable.Reason,
                extensions: new Dictionary<string, object?> { ["code"] = "UnreadableDocument" }),
            DuplicateDocument duplicate => Conflict(
                "DuplicateDocument",
                duplicate.Existing,
                "This file is already in the knowledge base",
                $"The same content was uploaded as '{duplicate.Existing.FileName}'. Delete that document first to upload it again."),
            SameFileName same => Conflict(
                "SameFileName",
                same.Existing,
                "A document with this name is already in the knowledge base",
                $"Send '{ReplacesField}' with its id when this is a newer version of it, or '{KeepBothField}' = true to keep both."),
            DocumentNotReplaceable unavailable => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This document cannot get a newer version",
                detail: $"Document {unavailable.DocumentId} is not ready, was deleted or replaced, or is already getting a newer version.",
                extensions: new Dictionary<string, object?> { ["code"] = "DocumentNotReplaceable", ["documentId"] = unavailable.DocumentId }),
            var outcome => throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    /// <summary>An optional field of the form: <c>false</c> when it is there with a value that cannot be read.</summary>
    private static bool TryRead<T>(IFormCollection form, string field, out T? value) where T : struct, IParsable<T>
    {
        var text = form[field].ToString();
        var read = T.TryParse(text, CultureInfo.InvariantCulture, out var parsed);
        value = read ? parsed : null;
        return read || text.Length == 0;
    }

    /// <summary>409 with the document that is in the way, so the UI can say which one it is and offer what to do.</summary>
    private static ProblemHttpResult Conflict(string code, KnowledgeDocumentSummary existing, string title, string detail) =>
        TypedResults.Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: title,
            detail: detail,
            extensions: new Dictionary<string, object?>
            {
                ["code"] = code,
                ["documentId"] = existing.Id,
                ["fileName"] = existing.FileName,
                ["status"] = KnowledgeDocumentResponse.StatusName(existing.Status),
                ["version"] = existing.Version,
                ["uploadedAt"] = existing.UploadedAt,
            });

    private static async Task<Results<Ok<IReadOnlyList<KnowledgeDocumentResponse>>, ValidationProblem>> ListAsync(
        ISender sender, int? limit, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new ListDocumentsQuery(limit), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Ok<IReadOnlyList<KnowledgeDocumentResponse>>([.. result.Value.Select(KnowledgeDocumentResponse.From)]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, ISender sender, CancellationToken cancellationToken) =>
        await sender.Send(new DeleteDocumentCommand(id), cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Document not found",
                detail: $"Document {id} does not exist.");

    private static async Task<Results<Ok<SearchKnowledgeResponse>, ValidationProblem>> SearchAsync(
        SearchKnowledgeRequest request, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new SearchKnowledgeQuery(request.Query, request.Limit), cancellationToken);
        if (result.Invalid is { } invalid)
        {
            return invalid.ToValidationProblem();
        }

        return TypedResults.Ok(new SearchKnowledgeResponse([.. result.Value.Select(KnowledgeSearchResultResponse.From)]));
    }

    private static async Task<Ok<KnowledgeIndexResponse>> GetIndexAsync(ISender sender, CancellationToken cancellationToken) =>
        TypedResults.Ok(KnowledgeIndexResponse.From(await sender.Send(new GetIndexStatusQuery(), cancellationToken)));

    private static ValidationProblem FileError(string error) => new InvalidInput(FileField, error).ToValidationProblem();
}
