namespace PrivateAI.Domain.Conversations;

/// <summary>Derives a short, single-line conversation title from the user's first message.</summary>
internal static class ConversationTitle
{
    private const char Ellipsis = '…';

    public static string FromFirstMessage(string message, int maxLength)
    {
        var singleLine = string.Join(' ', message.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (singleLine.Length <= maxLength)
        {
            return singleLine;
        }

        var cut = singleLine[..(maxLength - 1)];
        var lastSpace = cut.LastIndexOf(' ');

        // End on a whole word, unless that would throw away more than half of the title.
        if (lastSpace > maxLength / 2)
        {
            cut = cut[..lastSpace];
        }

        return cut + Ellipsis;
    }
}
