using PrivateAI.Sources.Querying;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Reads what a catalog says about counting its rows: conditions, different ones among them, charts, and what is written per group.</summary>
/// <param name="columns">The columns of the rows.</param>
internal sealed class RestCountingReader(CatalogContent catalog, OrderedDictionary<string, ColumnContent?> columns, Action<string, string> refuse)
{
    private const string Yes = "ya";
    private const string No = "tidak";

    private OrderedDictionary<string, FieldContent?> Fields => catalog.Fields!;

    public void Check()
    {
        CheckConditions();
        if (catalog.Distinct is { } distinct)
        {
            CheckDistinct(distinct);
        }

        if (catalog.Charts is { } charts)
        {
            CheckCharts(charts);
        }

        CheckGroupDetail();
        CheckLine();
    }

    public static RestCatalog WithCounting(RestCatalog built, CatalogContent catalog)
    {
        ArgumentNullException.ThrowIfNull(built);

        return built with
        {
            Conditions =
            [
                .. (catalog.Conditions ?? []).Select(condition =>
                    new RestCondition(condition.Key.Trim(), condition.Value!.Field!, condition.Value.Value!.Trim(), Trimmed(condition.Value.Words))),
            ],
            Distinct = catalog.Distinct is { } distinct
                ? new RestDistinct(distinct.Noun!.Trim(), distinct.Column!, Template(distinct.Name), Trimmed(distinct.Words), distinct.PerDayWhenNarrowed ?? false)
                : null,
            Charts = catalog.Charts is { } charts
                ? new RestCharts(
                    charts.SplitBy,
                    charts.SplitNote?.Trim(),
                    [.. (charts.NarrowedBy ?? []).OfType<string>()],
                    charts.FoldsSmallSlices ?? false,
                    charts.PieShows is { } pie ? new RestPieShows(pie.Per!, pie.Counts!, pie.Note!.Trim()) : null)
                : null,
            GroupDetail = [.. (catalog.GroupDetail ?? []).Select(detail => new RestGroupDetail(detail!.Condition!, detail.Lists ?? false, detail.With))],
        };
    }

    private void CheckConditions()
    {
        var meanings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (label, condition) in catalog.Conditions ?? [])
        {
            var path = $"catalog.conditions.{label}";
            var field = condition?.Field is { } name ? Fields.GetValueOrDefault(name) : null;
            if (string.IsNullOrWhiteSpace(label))
            {
                refuse(path, "must have a name: how the condition is written for the model.");
            }

            if (!RestFieldReader.IsChoice(field))
            {
                refuse($"{path}.field", $"must name a field of the kind '{RestFieldReader.Category}', '{RestFieldReader.After}' or '{RestFieldReader.Missing}'.");
            }
            else
            {
                CheckValue($"{path}.value", condition!.Value, field!);
            }

            CheckList($"{path}.words", condition?.Words, refuse);
            foreach (var (word, where) in (condition?.Words ?? []).OfType<string>().Select(word => (word, $"{path}.words")).Prepend((label, path)))
            {
                if (QueryText.Words(word) is { Length: > 0 } key && !meanings.TryAdd(key, label) && meanings[key] != label)
                {
                    refuse(where, $"has the word '{word}', which also means '{meanings[key]}'.");
                }
            }
        }
    }

    private void CheckValue(string path, string? value, FieldContent field)
    {
        var asked = value?.Trim();
        if (RestFieldReader.IsYesOrNo(field))
        {
            if (asked is not (Yes or No))
            {
                refuse(path, $"must be '{Yes}' or '{No}'.");
            }
        }
        else if (string.IsNullOrEmpty(asked))
        {
            refuse(path, "is required: the value that is counted.");
        }
        else if (RestFieldReader.ValuesOf(field, columns) is { Count: > 0 } known && !known.Contains(asked) && field.Aliases?.ContainsKey(asked) != true)
        {
            refuse(path, $"is '{asked}', which is not a value of the column ({string.Join(", ", known)}) nor one of the field's 'aliases'.");
        }
    }

    private void CheckDistinct(DistinctContent distinct)
    {
        Require("catalog.distinct.noun", distinct.Noun, "what is counted, in the users' language.", refuse);
        if (distinct.Column is null || columns.GetValueOrDefault(distinct.Column)?.Type != RestDataReader.TextType)
        {
            refuse("catalog.distinct.column", $"must name the '{RestDataReader.TextType}' column that tells them apart.");
        }

        CheckTemplate("catalog.distinct.name", distinct.Name, "how one is named, such as \"{nama} ({kode})\"", [.. columns.Keys], refuse);
        CheckList("catalog.distinct.words", distinct.Words, refuse);
        if (distinct.Words is not { Count: > 0 })
        {
            refuse("catalog.distinct.words", "must hold at least one way to ask for the count, such as \"berapa barang\".");
        }

        if (distinct.PerDayWhenNarrowed == true && (catalog.Period is null || catalog.Charts?.NarrowedBy is not { Count: > 0 }))
        {
            refuse("catalog.distinct.perDayWhenNarrowed", "needs 'catalog.period' and 'catalog.charts.narrowedBy': the day, and which filters ask for only some rows.");
        }
    }

    private void CheckCharts(ChartsContent charts)
    {
        if (charts.SplitBy is { } split)
        {
            if (Fields.GetValueOrDefault(split)?.Kind != RestFieldReader.Category)
            {
                refuse("catalog.charts.splitBy", $"must name a field of the kind '{RestFieldReader.Category}'.");
            }

            Require("catalog.charts.splitNote", charts.SplitNote, "what the model is told when a pie is drawn per 'splitBy' instead of as asked.", refuse);
        }
        else if (charts.SplitNote is not null)
        {
            refuse("catalog.charts.splitNote", "needs 'splitBy'.");
        }

        foreach (var name in (charts.NarrowedBy ?? []).Where(name => name is null || !RestFieldReader.IsChoice(Fields.GetValueOrDefault(name))))
        {
            refuse("catalog.charts.narrowedBy", $"names '{name}', which is not a field of the kind '{RestFieldReader.Category}', '{RestFieldReader.After}' or '{RestFieldReader.Missing}'.");
        }

        if (charts.PieShows is not { } pie)
        {
            return;
        }

        if (pie.Per is null || Fields.GetValueOrDefault(pie.Per)?.Kind != RestFieldReader.Category)
        {
            refuse("catalog.charts.pieShows.per", $"must name a field of the kind '{RestFieldReader.Category}'.");
        }

        if (!IsCondition(pie.Counts))
        {
            refuse("catalog.charts.pieShows.counts", $"must be one of 'catalog.conditions': {ConditionNames}.");
        }

        Require("catalog.charts.pieShows.note", pie.Note, "what the model is told with the chart.", refuse);
    }

    private void CheckGroupDetail()
    {
        foreach (var detail in catalog.GroupDetail ?? [])
        {
            if (!IsCondition(detail?.Condition))
            {
                refuse("catalog.groupDetail", $"names '{detail?.Condition}', which is not one of 'catalog.conditions': {ConditionNames}.");
            }

            if (detail?.With is { } with && (detail.Lists != true || !RestFieldReader.IsNumber(Fields.GetValueOrDefault(with))))
            {
                refuse("catalog.groupDetail", $"has 'with': '{with}', which must be a field with a number or a time, and needs 'lists': true.");
            }
        }
    }

    private void CheckLine()
    {
        foreach (var part in catalog.Line ?? [])
        {
            foreach (var name in (part?.When ?? []).Where(name => !IsCondition(name) && (name is null || !columns.ContainsKey(name))))
            {
                refuse("catalog.line", $"has '{name}' in 'when', which is not one of 'catalog.conditions' nor a column.");
            }

            if (part?.Separator is { Length: 0 })
            {
                refuse("catalog.line", "has an empty 'separator'. Leave it out for \"; \".");
            }
        }
    }

    private string ConditionNames => string.Join(", ", catalog.Conditions?.Keys.ToArray() ?? []);

    private bool IsCondition(string? label) => label is not null && catalog.Conditions?.ContainsKey(label) == true;
}
