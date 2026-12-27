using System.Diagnostics;
using PrivateAI.SharedKernel.Diagnostics;

namespace PrivateAI.UnitTests.SharedKernel;

/// <summary>One id for everything that is done for one question, also for what other systems are asked.</summary>
public sealed class CurrentTraceTests
{
    [Fact]
    public void Work_has_an_id_of_its_own_until_it_ends()
    {
        string? first, second;
        using (CurrentTrace.Begin("first work"))
        {
            first = CurrentTrace.Id;
        }

        using (CurrentTrace.Begin("second work"))
        {
            second = CurrentTrace.Id;
        }

        Assert.Matches("^[0-9a-f]{32}$", first);
        Assert.Matches("^[0-9a-f]{32}$", second);
        Assert.NotEqual(first, second);
        Assert.Null(CurrentTrace.Id);
    }

    [Fact]
    public async Task Everything_done_within_the_work_has_the_same_id()
    {
        using var work = CurrentTrace.Begin("work");
        var id = CurrentTrace.Id;

        string? later = null;
        await Task.Run(async () =>
        {
            await Task.Yield();
            later = CurrentTrace.Id;
        }, TestContext.Current.CancellationToken);

        Assert.Equal(id, later);
    }

    /// <summary>.NET hands the id on to other systems in the header "traceparent", which only has room for this form.</summary>
    [Fact]
    public void An_id_in_the_older_form_is_not_used()
    {
        using var older = new Activity("older").SetIdFormat(ActivityIdFormat.Hierarchical).Start();

        Assert.Null(CurrentTrace.Id);
    }
}
