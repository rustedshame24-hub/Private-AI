using PrivateAI.SharedKernel.Messaging;

namespace PrivateAI.API.Description;

/// <summary>Says which words a text in a contract can be, so that the OpenAPI document names them and the web app gets a type for them.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
internal class WordsAttribute(params string[] words) : Attribute
{
    public IReadOnlyList<string> Words { get; } = words;
}

/// <summary>The words <see cref="EnumCode"/> writes for the values of <typeparamref name="T"/>.</summary>
internal sealed class WordsOfAttribute<T>() : WordsAttribute([.. EnumCode.All<T>()])
    where T : struct, Enum;
