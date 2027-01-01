using PrivateAI.API.Description;
using PrivateAI.Learning.Application;
using PrivateAI.Learning.Application.ListAnswersToReview;
using PrivateAI.Learning.Domain;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Learning;

/// <summary>Body of GET /api/reviews.</summary>
/// <param name="Items">The answers still to be looked at, latest question first.</param>
/// <param name="CheckMarks">How often the mark "needs a check" was mistaken so far, whatever the list is filtered by.</param>
internal sealed record ReviewListResponse(IReadOnlyList<ReviewItemResponse> Items, CheckMarksResponse CheckMarks)
{
    public static ReviewListResponse From(AnswersToReview list) =>
        new(
            [.. list.Answers.Select(ReviewItemResponse.From)],
            new CheckMarksResponse(list.CheckMarks.Marked, list.CheckMarks.RatedRight, list.CheckMarks.RatedWrong));
}

/// <param name="Marked">Answers with the mark.</param>
/// <param name="RatedRight">Those the user rated right, so the mark was mistaken.</param>
/// <param name="RatedWrong">Those the user rated wrong.</param>
internal sealed record CheckMarksResponse(int Marked, int RatedRight, int RatedWrong);

/// <summary>A question whose answer is to be looked at. The answer is in GET /api/conversations/{conversationId}.</summary>
/// <param name="ReplyId">The answer; null when there is none.</param>
/// <param name="Source">The id of the answer source; null when none was chosen.</param>
/// <param name="Reasons">Why it is here, at least one: ratedWrong, notFound, toolFailed, needsCheck, noAnswer.</param>
internal sealed record ReviewItemResponse(
    Guid QuestionId,
    Guid ConversationId,
    Guid? ReplyId,
    DateTimeOffset AskedAt,
    string Question,
    string? Source,
    [WordsOf<ReviewReason>] IReadOnlyList<string> Reasons)
{
    public static ReviewItemResponse From(AnswerToReview answer) =>
        new(
            answer.QuestionId,
            answer.ConversationId,
            answer.ReplyId,
            answer.AskedAt,
            answer.Question,
            answer.Source,
            [.. answer.Reasons.Select(EnumCode.Of)]);
}

/// <summary>Body of GET /api/reviews/{questionId}.</summary>
/// <param name="Trace">How the question was answered; null for one asked before that was kept.</param>
/// <param name="GoesOnFrom">The question before it, when it was read as going on from that; else null.</param>
internal sealed record ReviewResponse(ReviewItemResponse Item, TraceResponse? Trace, string? GoesOnFrom)
{
    public static ReviewResponse From(AnswerWithTrace answer) =>
        new(ReviewItemResponse.From(answer.Answer), answer.Trace is null ? null : TraceResponse.From(answer.Trace), answer.GoesOnFrom);
}

/// <summary>How a question was answered, or why it was not.</summary>
/// <param name="TraceId">The id its work was logged with.</param>
/// <param name="Outcome">answered, notFound, askedBack, failed or stopped.</param>
/// <param name="Failure">Why there is no answer, as a code such as Unavailable.</param>
/// <param name="MessageKind">How the message was read: first, new, followUp, otherTopic, unclear or choice.</param>
/// <param name="Question">What it was answered as, when it was completed from the conversation.</param>
/// <param name="ChosenBy">How the source was chosen: picker, request, fallback or conversation.</param>
/// <param name="HintFailure">Why the source was chosen without looking at the documents first, as a code; null when they could be.</param>
/// <param name="Temperature">How freely the model wrote; null for its own setting.</param>
/// <param name="Steps">What was done, in order.</param>
/// <param name="RefusedRewrites">Completed questions the model wrote that could not be used.</param>
internal sealed record TraceResponse(
    string? TraceId,
    string Outcome,
    string? Failure,
    string? MessageKind,
    string? Question,
    string? Source,
    [WordsOf<AnswerSourceChosenBy>] string? ChosenBy,
    string? HintFailure,
    string Model,
    double? Temperature,
    TraceVersionsResponse Versions,
    double DurationSeconds,
    IReadOnlyList<TraceStepResponse> Steps,
    IReadOnlyList<TraceRewriteResponse> RefusedRewrites)
{
    public static TraceResponse From(TraceDetails trace) =>
        new(
            trace.TraceId,
            trace.Outcome,
            trace.Failure,
            trace.MessageKind,
            trace.Question,
            trace.Source,
            trace.ChosenBy,
            trace.HintFailure,
            trace.Model,
            trace.Temperature,
            new TraceVersionsResponse(trace.Versions.Prompts, trace.Versions.Configuration, trace.Versions.Fingerprint, trace.Versions.Build),
            trace.Duration.TotalSeconds,
            [.. trace.Steps.Select(step => new TraceStepResponse(step.Kind, step.Duration.TotalSeconds, step.PromptTokens, step.CompletionTokens))],
            [.. trace.RefusedRewrites.Select(rewrite => new TraceRewriteResponse(rewrite.Text, rewrite.Problems))]);
}

/// <param name="Prompts">Version of the prompts that come with the application.</param>
/// <param name="Configuration">The version the customer's folder gives itself.</param>
/// <param name="Fingerprint">Version of what is in that folder.</param>
/// <param name="Build">The commit the application was built from.</param>
internal sealed record TraceVersionsResponse(string Prompts, string Configuration, string Fingerprint, string Build);

/// <param name="Kind">search, pickSource, prepare, rewrite, chooseTool, runTool or answer.</param>
internal sealed record TraceStepResponse(string Kind, double DurationSeconds, int PromptTokens, int CompletionTokens);

/// <param name="Text">What the model made of the question.</param>
/// <param name="Problems">Why it could not be used, as codes such as lostPeriod.</param>
internal sealed record TraceRewriteResponse(string Text, IReadOnlyList<string> Problems);

/// <summary>Body of PUT /api/reviews/{questionId}/decision.</summary>
/// <param name="Decision">"done" when what was wrong is taken care of, "ignored" when nothing needs to be done.</param>
internal sealed record DecideReviewRequest([Words("done", "ignored")] string? Decision);
