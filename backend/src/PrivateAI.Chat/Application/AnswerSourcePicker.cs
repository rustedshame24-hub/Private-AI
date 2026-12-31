using System.Text;
using System.Text.Json;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>
/// The answer source of a question, how it was decided, and what the picker round cost; <c>null</c> stats when the
/// request named the source, so no round ran.
/// </summary>
public sealed record AnswerSourcePick(SourceId Source, AnswerSourceChosenBy ChosenBy, GenerationStats? Stats);

/// <summary>What the answer source picker is asked about one message.</summary>
/// <param name="Previous">The answer source of the conversation's previous answer; <c>null</c> for a first message.</param>
/// <param name="Hints">What the sources found for the message, one line each (<see cref="SourceHint.PickerLine"/>).</param>
public sealed record PickerQuestion(string Message, SourceId? Previous, IReadOnlyList<string> Hints);

/// <summary>
/// Chooses the answer source of a question in a round before the answer that is not shown: the model gets the
/// message, the previous answer source, the sources' descriptions and what they found for the message, and may only
/// reply <c>{"sumber": "..."}</c> with one of the offered ones (docs/arsitektur/03-hasil-ukur.md ("Pemilih sumber
/// jawaban"); the closest passage is step 4c, section 3.9). Every system registered by a connector file is one more
/// choice, named by its id and described by its file (docs/arsitektur/03-hasil-ukur.md ("Connector MCP"), section 7).
/// </summary>
/// <remarks>
/// Measured on 128 questions with these instructions, at temperature 0: llama3.1:8b chose right 98% of the time,
/// qwen3:8b 97%, in 0.6 and 0.8 seconds on average. With the closest passage (2026-12-24, 228 questions, llama3.1:8b):
/// 98% against 95% without it, and every document question right (14 of 21 without it), in 0.7 seconds including
/// the search. The examples are not questions of that dataset, so the result is not learnt by heart. Change a source's
/// part only with the explicit <c>AnswerSourcePickerQualityTests</c> run before and after.
/// </remarks>
public sealed class AnswerSourcePicker(IChatModel chatModel, ChatOptions options, AnswerSources sources)
{
    private const string Field = "sumber";

    /// <summary>
    /// The start of a message is enough to tell its source; a whole pasted text (up to <see cref="ChatOptions.MaxMessageLength"/>)
    /// next to the instructions could outgrow the context window.
    /// </summary>
    private const int MaxMessageCharacters = 1000;

    /// <summary>
    /// Asks the model for the answer source of a message. An unusable reply is not an error: the previous answer
    /// source is kept (plain chat when it is no longer registered), or plain chat for a first message
    /// (<see cref="AnswerSourceChosenBy.Fallback"/>).
    /// </summary>
    /// <param name="model">The model that answers, which also chooses.</param>
    /// <exception cref="ChatModelException">The model failed; the fallback is only for a reply that cannot be read.</exception>
    public async Task<AnswerSourcePick> PickAsync(PickerQuestion question, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(question.Message);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        var offered = await sources.OfferedAsync(cancellationToken);
        var request = new ChatRequest(
            model,
            [
                new ChatTurn(ChatRole.System, PickerInstructions.Write(Field, offered, sources.All)),
                new ChatTurn(ChatRole.User, Question(question)),
            ],
            options.ContextWindowTokens,
            tools: null,
            options.ThinkFor(model),
            temperature: 0,
            new ChatReplyChoice(Field, [.. offered.Select(source => source.Guide.Name)]));

        var reply = new StringBuilder();
        GenerationStats? stats = null;
        await foreach (var update in chatModel.StreamReplyAsync(request, cancellationToken))
        {
            if (update is ChatTextDelta delta)
            {
                reply.Append(delta.Text);
            }
            else if (update is ChatCompleted completed)
            {
                stats = completed.Stats;
                break;
            }
        }

        if (stats is null)
        {
            throw new ChatModelException(ChatModelError.Failed, "The model ended the answer source round without finishing it.");
        }

        return Read(reply.ToString(), offered) is { } chosen
            ? new AnswerSourcePick(chosen.Info.Id, AnswerSourceChosenBy.Picker, stats)
            : new AnswerSourcePick((sources.Find(question.Previous) ?? sources.PlainChat).Info.Id, AnswerSourceChosenBy.Fallback, stats);
    }

    private string Question(PickerQuestion question)
    {
        var text = question.Message.Trim();
        if (text.Length > MaxMessageCharacters)
        {
            text = text[..MaxMessageCharacters];
        }

        var previous = question.Previous is { } source ? sources.Find(source)?.Guide.Name ?? source.Value : ChatPrompts.Picker["first message"];
        return ChatPrompts.Picker.Write(
            "question",
            ("previous", previous),
            ("hints", string.Concat(question.Hints.Select(hint => $"{hint}\n"))),
            ("message", text));
    }

    /// <summary>The source the reply names, if it is a JSON object naming one of <paramref name="offered"/>.</summary>
    private static IAnswerSource? Read(string reply, IReadOnlyList<IAnswerSource> offered)
    {
        try
        {
            using var json = JsonDocument.Parse(reply);
            if (json.RootElement.ValueKind != JsonValueKind.Object
                || !json.RootElement.TryGetProperty(Field, out var value)
                || value.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var name = value.GetString();
            return offered.FirstOrDefault(source => source.Guide.Name == name);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
