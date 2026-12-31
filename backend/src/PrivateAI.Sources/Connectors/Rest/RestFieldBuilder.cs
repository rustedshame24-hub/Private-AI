using System.Globalization;
using PrivateAI.SharedKernel.Prompts;
using static PrivateAI.Sources.Connectors.Rest.RestFileText;

namespace PrivateAI.Sources.Connectors.Rest;

/// <summary>Turns 'catalog.fields' of a file that <see cref="RestFieldReader"/> found no mistakes in into the fields they describe.</summary>
/// <param name="lists">Every list of the file, for what is known about a column.</param>
internal sealed class RestFieldBuilder(CatalogContent catalog, OrderedDictionary<string, DataContent?> lists)
{
    public const string TimeFormat = "HH:mm";

    public IReadOnlyList<RestField> Build() => [.. catalog.Fields!.Select(field => Build(field.Key, field.Value!))];

    private RestField Build(string name, FieldContent field)
    {
        var (label, column, words, description, from) = (field.Label!.Trim(), field.Column!, Trimmed(field.Words), field.Description?.Trim(), field.From);
        return field.Kind switch
        {
            RestFieldReader.Text => new RestTextField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
                CodeColumn = field.CodeColumn,
                Several = field.Several ?? false,
                IgnoresAny = Listed(field.IgnoresAny),
                IgnoresOnly = Listed(field.IgnoresOnly),
                GroupLabel = Optional(field.GroupLabel),
            },
            RestFieldReader.Category => new RestCategoryField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
                Ladder = Trimmed(field.Ladder),
                DropsPrefix = Trimmed(field.DropsPrefix),
                Aliases = (field.Aliases ?? []).ToDictionary(alias => alias.Key.Trim(), alias => Trimmed(alias.Value), StringComparer.Ordinal),
                EveryValue = Trimmed(field.EveryValue),
                KnownValues = Trimmed(lists[from ?? catalog.Data!]!.Columns![column]!.OneOf),
            },
            RestFieldReader.Date => new RestDateField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from, PerDay = field.PerDay ?? false,
            },
            RestFieldReader.YearsSince => new RestYearsSinceField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
                Unit = field.Unit!.Trim(),
                GroupSize = field.GroupSize ?? 1,
                FirstGroup = field.FirstGroup,
                Explain = Optional(field.Explain),
                Superlatives = Trimmed(field.Superlatives),
            },
            RestFieldReader.YearOf => new RestYearOfField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
            },
            RestFieldReader.Anniversary => new RestAnniversaryField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from, Turns = Template(field.Turns),
            },
            RestFieldReader.After => new RestAfterField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
                Limit = TimeOnly.ParseExact(field.Limit!, TimeFormat, CultureInfo.InvariantCulture),
                OnlyWhere = OnlyWhere(field),
            },
            RestFieldReader.Missing => new RestMissingField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from, OnlyWhere = OnlyWhere(field),
            },
            RestFieldReader.TimeOfDay => new RestTimeOfDayField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
            },
            RestFieldReader.MinutesPast => MinutesPast((RestAfterField)Build(field.Flag!, catalog.Fields![field.Flag!]!)),
            RestFieldReader.Weekday => new RestWeekdayField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from, Names = Trimmed(field.Names),
            },
            RestFieldReader.WeekOf => new RestWeekOfField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
            },
            RestFieldReader.MonthOf => new RestMonthOfField
            {
                Name = name, Label = label, Column = column, Words = words, Description = description, From = from,
            },
            _ => throw new InvalidOperationException($"The kind '{field.Kind}' was checked but cannot be built."),
        };

        RestMinutesPastField MinutesPast(RestAfterField after) => new()
        {
            Name = name, Label = label, Column = after.Column, Words = words, Description = description, From = after.From,
            After = after,
            Unit = field.Unit!.Trim(),
        };
    }

    private IReadOnlyList<string> Listed(List<string?>? names) => [.. (names ?? []).SelectMany(name => Trimmed(catalog.WordLists![name!]))];

    private static TextTemplate? Optional(string? text) => text is null ? null : Template(text);

    private static RestOnlyWhere? OnlyWhere(FieldContent field) =>
        field.OnlyWhere?.Select(where => new RestOnlyWhere(where.Key, where.Value!.Trim())).Single();
}
