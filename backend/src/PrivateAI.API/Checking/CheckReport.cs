namespace PrivateAI.API.Checking;

/// <summary>What the <c>check</c> command writes: one line per thing it looked at, and how many problems there were.</summary>
internal sealed class CheckReport(TextWriter output)
{
    /// <summary>The exit code when all is well.</summary>
    public const int Passed = 0;

    public const int Failed = 1;

    private int _problems;
    private bool _hasLines;

    public void Heading(string text)
    {
        if (_hasLines)
        {
            output.WriteLine();
        }

        output.WriteLine(text);
        _hasLines = true;
    }

    public void Ok(string text) => output.WriteLine($"  ok       {text}");

    /// <summary>Worth knowing, but nothing that has to be put right.</summary>
    public void Note(string text) => output.WriteLine($"  note     {text}");

    public void Problem(string text)
    {
        output.WriteLine($"  PROBLEM  {text}");
        _problems++;
    }

    /// <returns>The exit code.</returns>
    public int Finish()
    {
        output.WriteLine();
        output.WriteLine(_problems == 0 ? "No problems found." : $"{_problems} problem(s) found.");
        return _problems == 0 ? Passed : Failed;
    }
}
