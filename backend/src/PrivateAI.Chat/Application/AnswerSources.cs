using PrivateAI.Chat.Application.Sources;
using PrivateAI.Chat.Application.WriteReply;
using PrivateAI.Chat.Domain;
using PrivateAI.SharedKernel.Charts;
using PrivateAI.SharedKernel.Chat;
using PrivateAI.SharedKernel.Tables;
using PrivateAI.SharedKernel.Tools;

namespace PrivateAI.Chat.Application;

/// <summary>
/// Every answer source, in the order the picker names them. The chat reaches a source only through here and knows none
/// of them by name, except plain chat, which answers when no other source does.
/// </summary>
/// <remarks>One per request: which sources are offered is asked once and kept.</remarks>
public sealed class AnswerSources
{
    private readonly Dictionary<SourceId, string> _labels;
    private readonly Dictionary<SourceId, ILookupView> _lookups;
    private IReadOnlyList<IAnswerSource>? _offered;

    /// <exception cref="InvalidOperationException">Two sources share an id or a picker name, or plain chat is missing.</exception>
    public AnswerSources(IEnumerable<IAnswerSource> sources, AnswerSourceSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var registered = sources.OrderBy(source => source.Guide.Order).ToList();
        RefuseDuplicates(registered, "id", source => source.Info.Id.Value);
        RefuseDuplicates(registered, "picker name", source => source.Guide.Name);
        _labels = registered.ToDictionary(
            source => source.Info.Id, source => settings.Labels.GetValueOrDefault(source.Info.Id, source.Info.Label));
        _lookups = registered.Where(source => source.Lookups is not null).ToDictionary(source => source.Info.Id, source => source.Lookups!);
        All = [.. registered.Where(source => !settings.TurnedOff.Contains(source.Info.Id))];
        PlainChat = All.OfType<ChatSource>().SingleOrDefault()
            ?? throw new InvalidOperationException("Plain chat is not registered: nothing would answer when no other source does.");
    }

    /// <summary>The sources that can be asked. One the customer turned off is not here, as if it were not registered.</summary>
    public IReadOnlyList<IAnswerSource> All { get; }

    /// <summary>Answers when no other source does.</summary>
    public IAnswerSource PlainChat { get; }

    public IAnswerSource? Find(SourceId? id) => id is null ? null : All.FirstOrDefault(source => source.Info.Id == id);

    /// <summary>
    /// The name to show for a source, also for one that is turned off: its id when it is no longer registered, and
    /// <c>null</c> without one.
    /// </summary>
    public string? LabelOf(SourceId? id) => id is null ? null : _labels.GetValueOrDefault(id, id.Value);

    /// <summary>
    /// How the user is shown a tool call: in the words of its source, also of one that is turned off, and as it was called when the
    /// source is no longer registered.
    /// </summary>
    /// <param name="askedOn">The user's date when it was asked.</param>
    /// <param name="table">The table that goes with it, while its rows are still at hand; <c>null</c> for the one that was saved.</param>
    public ShownToolCall Show(SourceId? source, MessageToolCall toolCall, DateOnly askedOn, DataTable? table = null)
    {
        ArgumentNullException.ThrowIfNull(toolCall);

        var view = source is null ? null : _lookups.GetValueOrDefault(source);
        var shown = table ?? toolCall.Table;
        var lookup = new Lookup(toolCall.Name, toolCall.Arguments, toolCall.Succeeded, toolCall.RecordCount, askedOn);
        return new ShownToolCall(
            toolCall,
            view is null ? LookupText.AsCalled(lookup) : view.Describe(lookup),
            toolCall.Chart is { } chart ? ChartColors.Of(chart, value => view?.PlaceOf(value)) : null,
            shown,
            shown is null && TableChoice.HasRowsNotKept(toolCall, view));
    }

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

    /// <summary>Those of them that the picker may choose for this message (<see cref="IAnswerSource.IsMeantBy"/>).</summary>
    /// <param name="previous">The source of the previous reply, which a message may always go on with.</param>
    public async Task<IReadOnlyList<IAnswerSource>> OfferedForAsync(string message, SourceId? previous, CancellationToken cancellationToken) =>
        [.. (await OfferedAsync(cancellationToken)).Where(source => source.Info.Id == previous || source.IsMeantBy(message) != false)];

    private static void RefuseDuplicates(List<IAnswerSource> sources, string what, Func<IAnswerSource, string> value)
    {
        if (sources.GroupBy(value, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } same)
        {
            throw new InvalidOperationException(
                $"The answer sources {string.Join(" and ", same.Select(source => $"'{source.Info.Label}'"))} have the same {what} '{same.Key}'. Each needs its own.");
        }
    }
}
