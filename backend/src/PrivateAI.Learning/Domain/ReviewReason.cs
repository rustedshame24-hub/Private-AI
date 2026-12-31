namespace PrivateAI.Learning.Domain;

/// <summary>Why an answer is to be looked at: the user said so, or code recognised something.</summary>
public enum ReviewReason
{
    /// <summary>The user rated the answer wrong.</summary>
    RatedWrong,

    /// <summary>No document answers the question, or one of its codes is in none.</summary>
    NotFound,

    /// <summary>A tool the model called did not work.</summary>
    ToolFailed,

    /// <summary>The answer has a number or a citation that is not in its passages.</summary>
    NeedsCheck,

    /// <summary>There is no answer, because something did not work.</summary>
    NoAnswer,
}
