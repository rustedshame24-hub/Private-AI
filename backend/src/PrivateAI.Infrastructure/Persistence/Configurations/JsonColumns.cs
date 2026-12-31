using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace PrivateAI.Infrastructure.Persistence.Configurations;

/// <summary>A list that is written once and only ever read as a whole, as one JSON array. Enums are written by name.</summary>
internal static class JsonColumns
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static ValueConverter<IReadOnlyList<T>, string> AsJson<T>() => new(
        items => JsonSerializer.Serialize(items, Json),
        json => JsonSerializer.Deserialize<List<T>>(json, Json)!);

    /// <summary>Such a list never changes after it is saved, so it is only compared by what is in it.</summary>
    public static ValueComparer<IReadOnlyList<T>> Unchanged<T>() => new(
        (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
        items => items.Count,
        items => items.ToList());
}
