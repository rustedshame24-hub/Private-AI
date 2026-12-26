using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Every answer source, in the order the picker names them. The chat reaches a source only through here and knows none
/// of them by name, except plain chat, which answers when no other source does.
/// </summary>
/// <remarks>One per request: which sources are offered is asked once and kept.</remarks>
public sealed class AnswerSources
{
    private IReadOnlyList<IAnswerSource>? _offered;

    /// <exception cref="InvalidOperationException">Two sources share an id or a picker name, or plain chat is missing.</exception>
    public AnswerSources(IEnumerable<IAnswerSource> sources)
    {
        All = [.. sources.OrderBy(source => source.Guide.Order)];
        RefuseDuplicates("id", source => source.Info.Id.Value);
        RefuseDuplicates("picker name", source => source.Guide.Name);
        PlainChat = All.OfType<ChatSource>().SingleOrDefault()
            ?? throw new InvalidOperationException("Plain chat is not registered: nothing would answer when no other source does.");
    }

    public IReadOnlyList<IAnswerSource> All { get; }

    /// <summary>Answers when no other source does.</summary>
    public IAnswerSource PlainChat { get; }

    public IAnswerSource? Find(SourceId? id) => id is null ? null : All.FirstOrDefault(source => source.Info.Id == id);

    /// <summary>The name to show for a source: its id when it is no longer registered, and <c>null</c> without one.</summary>
    public string? LabelOf(SourceId? id) => Find(id)?.Info.Label ?? id?.Value;

    /// <summary>The sources the picker may choose from now.</summary>
    public async Task<IReadOnlyList<IAnswerSource>> OfferedAsync(CancellationToken cancellationToken)
    {
        if (_offered is null)
        {
            var offered = new List<IAnswerSource>();
            foreach (var source in All)
            {
                if (await source.IsOfferedAsync(cancellationToken))
                {
                    offered.Add(source);
                }
            }

            _offered = offered;
        }

        return _offered;
    }

    private void RefuseDuplicates(string what, Func<IAnswerSource, string> value)
    {
        if (All.GroupBy(value, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } same)
        {
            throw new InvalidOperationException(
                $"The answer sources {string.Join(" and ", same.Select(source => $"'{source.Info.Label}'"))} have the same {what} '{same.Key}'. Each needs its own.");
        }
    }
}
