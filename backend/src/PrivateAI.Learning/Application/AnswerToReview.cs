using PrivateAI.Learning.Domain;

namespace PrivateAI.Learning.Application;

/// <summary>A question whose answer is to be looked at. The answer itself is read with its conversation, which it cannot be judged without.</summary>
/// <param name="QuestionId">The user's message.</param>
/// <param name="ConversationId">The conversation it is in.</param>
/// <param name="ReplyId">The answer; <c>null</c> when there is none.</param>
/// <param name="AskedAt">When it was asked.</param>
/// <param name="Question">The question as the user typed it.</param>
/// <param name="Source">The id of the answer source; <c>null</c> when it ended before one was chosen.</param>
/// <param name="Reasons">Why it is here; at least one.</param>
public sealed record AnswerToReview(
    Guid QuestionId,
    Guid ConversationId,
    Guid? ReplyId,
    DateTimeOffset AskedAt,
    string Question,
    string? Source,
    IReadOnlyList<ReviewReason> Reasons);

/// <summary>The same, with how it was answered.</summary>
/// <param name="Answer">The question and why it is here.</param>
/// <param name="Trace"><c>null</c> for a question asked before traces were kept.</param>
/// <param name="GoesOnFrom">The question before it, in words that say it all, when it was read as going on from that; else <c>null</c>.</param>
public sealed record AnswerWithTrace(AnswerToReview Answer, TraceDetails? Trace, string? GoesOnFrom = null);

/// <summary>
/// How a question was answered, to be shown. The words are those of the Chat module's trace, in camelCase; this module decides
/// nothing by them, so it does not know which there are.
/// </summary>
/// <param name="TraceId">What everything done for the question was logged with.</param>
/// <param name="Outcome">How it ended, such as "answered" or "failed".</param>
/// <param name="Failure">Why there is no answer, as a code.</param>
/// <param name="MessageKind">How the message was read, such as "followUp".</param>
/// <param name="Question">What the message was answered as, when it was completed from the conversation.</param>
/// <param name="Source">The id of the answer source.</param>
/// <param name="ChosenBy">How the source was chosen, such as "picker".</param>
/// <param name="HintFailure">Why the source had to be chosen without looking at the documents first, as a code.</param>
/// <param name="Model">The model that answered.</param>
/// <param name="Temperature">How freely it wrote; <c>null</c> for its own setting.</param>
/// <param name="Versions">What it was answered with, apart from the model.</param>
/// <param name="Duration">How long it took in all.</param>
/// <param name="Steps">What was done, in order.</param>
/// <param name="RefusedRewrites">Completed questions that could not be used.</param>
public sealed record TraceDetails(
    string? TraceId,
    string Outcome,
    string? Failure,
    string? MessageKind,
    string? Question,
    string? Source,
    string? ChosenBy,
    string? HintFailure,
    string Model,
    double? Temperature,
    TraceVersions Versions,
    TimeSpan Duration,
    IReadOnlyList<TraceStep> Steps,
    IReadOnlyList<TraceRewrite> RefusedRewrites);

/// <param name="Prompts">Version of the prompts that come with the application.</param>
/// <param name="Configuration">The version the customer's folder gives itself.</param>
/// <param name="Fingerprint">Version of what is in that folder.</param>
/// <param name="Build">The commit the application was built from.</param>
public sealed record TraceVersions(string Prompts, string Configuration, string Fingerprint, string Build);

/// <param name="Kind">What was done, such as "pickSource".</param>
public sealed record TraceStep(string Kind, TimeSpan Duration, int PromptTokens, int CompletionTokens);

/// <param name="Text">What the model made of the question.</param>
/// <param name="Problems">Why it could not be used, as codes.</param>
public sealed record TraceRewrite(string Text, IReadOnlyList<string> Problems);

/// <summary>
/// How the mark "needs a check" compares with what users think of the answers that have it. It says whether the mark can be
/// trusted enough to refuse an answer by.
/// </summary>
/// <param name="Marked">Answers with the mark.</param>
/// <param name="RatedRight">Those the user rated right, so that the mark was mistaken.</param>
/// <param name="RatedWrong">Those the user rated wrong.</param>
public sealed record CheckMarkTally(int Marked, int RatedRight, int RatedWrong);
