namespace PrivateAI.SharedKernel.Configuration;

/// <summary>One thing that is wrong with the configuration.</summary>
/// <param name="File">The file it is in; <c>null</c> for a setting.</param>
/// <param name="Line">Counted from 1; <c>null</c> when no line shows it, such as a missing file.</param>
public sealed record ConfigurationProblem(string Message, string? File = null, int? Line = null)
{
    public override string ToString() => (File, Line) switch
    {
        (null, _) => Message,
        (_, null) => $"{File}: {Message}",
        _ => $"{File}, line {Line}: {Message}",
    };
}

/// <summary>The configuration cannot be used, so the application does not start. The message names every problem at once.</summary>
public sealed class InvalidConfigurationException(IReadOnlyList<ConfigurationProblem> problems)
    : Exception($"The configuration cannot be used:{string.Concat(problems.Select(problem => $"\n- {problem}"))}")
{
    public IReadOnlyList<ConfigurationProblem> Problems { get; } = problems;
}
