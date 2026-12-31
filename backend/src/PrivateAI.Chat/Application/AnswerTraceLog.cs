namespace PrivateAI.Chat.Application;

/// <summary>Where it is written down that how a question was answered could not be saved.</summary>
public interface IAnswerTraceLog
{
    /// <param name="failure">Why it could not. The user is told why there is no answer instead.</param>
    void NotSaved(Exception failure);
}
