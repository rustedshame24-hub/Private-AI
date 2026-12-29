using Mediator;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>A file the user wants to add to the knowledge base.</summary>
/// <param name="FileName">Name of the file on the user's computer, as the browser sent it. Untrusted.</param>
/// <param name="Content">The file's bytes. Read at most once, and never past the size limit.</param>
/// <param name="ReplacesId">The document this file is a newer version of; <c>null</c> for a document of its own.</param>
/// <param name="KeepBoth">
/// The user knows a document has the same file name and wants this one next to it. Without it such an upload is refused, because
/// two versions of a rule that are both in force give the wrong answer half of the time.
/// </param>
public sealed record UploadDocumentCommand(string? FileName, Stream Content, Guid? ReplacesId = null, bool KeepBoth = false)
    : ICommand<Validated<UploadDocumentOutcome>>;
