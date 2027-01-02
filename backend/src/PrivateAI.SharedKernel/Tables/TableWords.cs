using PrivateAI.SharedKernel.Questions;

namespace PrivateAI.SharedKernel.Tables;

/// <summary>Reads from the user's words whether they want a table. The word says it by itself, so the model is not asked.</summary>
public static class TableWords
{
    private static readonly HashSet<string> Names = new(StringComparer.Ordinal) { "tabel", "table", "tabelnya" };

    /// <summary><c>true</c> for "bikin tabel", <c>false</c> for "jangan pakai tabel", <c>null</c> when nothing is said about one.</summary>
    public static bool? Asked(string text)
    {
        var words = new QuestionText(text);
        var places = Enumerable.Range(0, words.Length).Where(index => Names.Contains(words[index])).ToList();
        return places.Count == 0 ? null : places.Exists(place => !Denials.IsDenied(words, place));
    }
}
