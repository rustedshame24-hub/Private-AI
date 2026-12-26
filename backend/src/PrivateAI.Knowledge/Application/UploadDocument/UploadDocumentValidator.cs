using PrivateAI.Knowledge.Domain;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.Knowledge.Application.UploadDocument;

/// <summary>
/// The rules a file name can break, checked before a single byte of the file is read. The size is checked by the
/// handler while it reads the file.
/// </summary>
public sealed class UploadDocumentValidator : IInputValidator<UploadDocumentCommand>
{
    /// <summary>The request field that holds the file.</summary>
    internal const string FileField = "file";

    public InvalidInput? Validate(UploadDocumentCommand message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var fileName = UploadText.CleanFileName(message.FileName);
        if (fileName.Length == 0)
        {
            return new InvalidInput(FileField, "File name is missing.");
        }

        if (fileName.Length > KnowledgeDocument.MaxFileNameLength)
        {
            return new InvalidInput(FileField, $"File name must be at most {KnowledgeDocument.MaxFileNameLength} characters.");
        }

        return DocumentFileTypes.TryGetKind(fileName, out _)
            ? null
            : new InvalidInput(FileField, $"File type is not supported. Upload one of: {DocumentFileTypes.SupportedExtensions}.");
    }
}
