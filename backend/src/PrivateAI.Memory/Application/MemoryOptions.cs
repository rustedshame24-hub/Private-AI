using System.ComponentModel.DataAnnotations;

namespace PrivateAI.Memory.Application;

/// <summary>Settings from the "Memory" section of appsettings.json; validated when the API starts.</summary>
public sealed class MemoryOptions
{
    public const string SectionName = "Memory";

    /// <summary>
    /// Similarity (0 to 1) the closest topic of an earlier conversation needs. Below it the application says that nothing was found.
    /// It belongs to the embedding model. Measured with bge-m3 on 43 conversations: the right one scored 0.59 or more for each of 66
    /// questions, and the closest to something never talked about 0.55 or less, though a little more for a line of a summary.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinScore { get; set; } = 0.58;

    /// <summary>
    /// Similarity (0 to 1) from which a note is read for a question. Measured with bge-m3 on 16 notes: 26 of 31 questions got the note
    /// that matters for them, and 1 of 20 general questions got one that does not. From 0.47 it was 28 and 4 to 6, and then the model
    /// brought up a note in an answer about 5S. What may never be missed is a note on how to answer, which is always read.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinNoteScore { get; set; } = 0.50;

    /// <summary>
    /// Similarity (0 to 1) from which a new note may replace an earlier one, which the user is then asked. It cannot tell for sure:
    /// notes that did replace one scored 0.61 to 0.96, and notes about something close by 0.47 to 0.76.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinSameScore { get; set; } = 0.65;

    /// <summary>
    /// Similarity (0 to 1) from which the user said something before, so that it is not proposed again. Measured with bge-m3: the same
    /// in other words scored 0.90 or more in 14 of 16 cases, what changed a note 0.61 to 0.88 (and once 0.96), and something else at most 0.77.
    /// </summary>
    [Range(0.0, 1.0)]
    public double MinKnownScore { get; set; } = 0.89;
}
