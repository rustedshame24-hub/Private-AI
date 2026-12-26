using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>A file the user wants to add to the knowledge base.</summary>
/// <param name="FileName">Name of the file on the user's computer, as the browser sent it. Untrusted.</param>
/// <param name="Content">The file's bytes. Read at most once, and never past the size limit.</param>
public sealed record UploadDocumentCommand(string? FileName, Stream Content) : ICommand<Validated<UploadDocumentOutcome>>;
