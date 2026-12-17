using System.Diagnostics;
using Microsoft.AspNetCore.Http.HttpResults;
using PrivateAI.API.Contracts;
using PrivateAI.Application.Knowledge;

namespace PrivateAI.API.Endpoints;

/// <summary>/api/knowledge: upload, list, delete and search the documents the AI may answer from.</summary>
internal static class KnowledgeEndpoints
{
    private const string FileField = "file";
    private const int DefaultListLimit = 50;
    private const int MaxListLimit = 200;

    public static IEndpointRouteBuilder MapKnowledgeEndpoints(this IEndpointRouteBuilder app)
    {
        var knowledge = app.MapGroup("/api/knowledge").WithTags("Knowledge");

        knowledge.MapPost("/documents", UploadAsync)
            .AddEndpointFilter<AllowedOriginFilter>()
            .WithName("UploadDocument")
            .WithSummary("Upload a PDF, DOCX, TXT or Markdown file (multipart/form-data, field 'file')")
            .WithDescription(
                "Answers 202 as soon as the text is extracted and stored; the document is 'processing' until the " +
                "background worker has indexed it, then 'ready' (or 'failed' with a reason). Poll the list to follow it.")
            // Besides documenting the form, this makes routing answer 415 to any other content type.
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<KnowledgeDocumentResponse>(StatusCodes.Status202Accepted)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status415UnsupportedMediaType)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        knowledge.MapGet("/documents", ListAsync)
            .WithName("ListDocuments")
            .WithSummary($"List documents with their status, newest upload first (limit 1-{MaxListLimit}, default {DefaultListLimit})");

        knowledge.MapDelete("/documents/{id:guid}", DeleteAsync)
            .WithName("DeleteDocument")
            .WithSummary("Delete a document, its text and its search index entries")
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        knowledge.MapPost("/search", SearchAsync)
            .WithName("SearchKnowledge")
            .WithSummary("Find the passages that best answer a question, with their sources")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    /// <summary>
    /// Reads the form itself instead of binding an IFormFile parameter, so <see cref="AllowedOriginFilter"/>
    /// runs before a single byte of the body is read.
    /// </summary>
    private static async Task<IResult> UploadAsync(HttpRequest request, UploadDocumentHandler handler, CancellationToken cancellationToken)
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

        await using var content = file.OpenReadStream();
        var outcome = await handler.UploadAsync(new UploadDocumentCommand(file.FileName, content), cancellationToken);
        return outcome switch
        {
            DocumentAccepted accepted => TypedResults.Accepted((string?)null, KnowledgeDocumentResponse.From(accepted.Document)),
            InvalidUpload invalid => TypedResults.ValidationProblem(new Dictionary<string, string[]> { [invalid.Field] = [invalid.Error] }),
            UnreadableDocument unreadable => TypedResults.Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "The document cannot be read",
                detail: unreadable.Reason,
                extensions: new Dictionary<string, object?> { ["code"] = "UnreadableDocument" }),
            DuplicateDocument duplicate => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "This file is already in the knowledge base",
                detail: $"The same content was uploaded as '{duplicate.Existing.FileName}'. Delete that document first to upload it again.",
                extensions: new Dictionary<string, object?>
                {
                    ["code"] = "DuplicateDocument",
                    ["documentId"] = duplicate.Existing.Id,
                    ["fileName"] = duplicate.Existing.FileName,
                    ["status"] = KnowledgeDocumentResponse.StatusName(duplicate.Existing.Status),
                }),
            _ => throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    private static async Task<Results<Ok<IReadOnlyList<KnowledgeDocumentResponse>>, ValidationProblem>> ListAsync(
        IKnowledgeDocumentRepository repository, int? limit, CancellationToken cancellationToken)
    {
        var take = limit ?? DefaultListLimit;
        if (take is < 1 or > MaxListLimit)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["limit"] = [$"limit must be between 1 and {MaxListLimit}."],
            });
        }

        var documents = await repository.ListAsync(take, cancellationToken);
        return TypedResults.Ok<IReadOnlyList<KnowledgeDocumentResponse>>([.. documents.Select(KnowledgeDocumentResponse.From)]);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        Guid id, DeleteDocumentHandler handler, CancellationToken cancellationToken) =>
        await handler.DeleteAsync(id, cancellationToken)
            ? TypedResults.NoContent()
            : TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound,
                title: "Document not found",
                detail: $"Document {id} does not exist.");

    private static async Task<Results<Ok<SearchKnowledgeResponse>, ValidationProblem>> SearchAsync(
        SearchKnowledgeRequest request, SearchKnowledgeHandler handler, CancellationToken cancellationToken)
    {
        var outcome = await handler.SearchAsync(new SearchKnowledgeQuery(request.Query, request.Limit), cancellationToken);
        return outcome switch
        {
            KnowledgeSearchCompleted completed =>
                TypedResults.Ok(new SearchKnowledgeResponse([.. completed.Results.Select(KnowledgeSearchResultResponse.From)])),
            InvalidSearchInput invalid =>
                TypedResults.ValidationProblem(new Dictionary<string, string[]> { [invalid.Field] = [invalid.Error] }),
            _ => throw new UnreachableException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    private static ValidationProblem FileError(string error) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [FileField] = [error] });
}
