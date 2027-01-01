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
}
