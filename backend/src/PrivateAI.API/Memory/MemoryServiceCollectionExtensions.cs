using Microsoft.Extensions.Options;
using PrivateAI.Memory.Application;
using PrivateAI.Memory.Application.ChangeNote;
using PrivateAI.Memory.Application.SaveNote;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Memory;

internal static class MemoryServiceCollectionExtensions
{
    /// <summary>
    /// Registers what is remembered: the answer sources "Percakapan lama" and "Ingatan", and the use cases for notes, with their settings. The index of
    /// conversations comes with the RAG adapter, and the notes with the database.
    /// </summary>
    public static IServiceCollection AddMemory(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MemoryOptions>()
            .Bind(configuration.GetSection(MemoryOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<MemoryOptions>>().Value);
        services.AddScoped<ConversationSearch>();
        services.AddScoped<IAnswerSource, EarlierConversationsSource>();
        services.AddScoped<IAnswerSource, NotesSource>();
        services.AddScoped<NoteVectors>();
        services.AddScoped<IRememberedNotes, NotesForReplies>();
        services.AddSingleton<IInputValidator<SaveNoteCommand>, SaveNoteValidator>();
        services.AddSingleton<IInputValidator<ChangeNoteCommand>, ChangeNoteValidator>();
        return services;
    }
}
