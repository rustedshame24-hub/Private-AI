using PrivateAI.Chat.Application;
using PrivateAI.Chat.Application.Sources;
using PrivateAI.SharedKernel.Chat;

namespace PrivateAI.UnitTests.Application;

/// <summary>The registry of answer sources: their order, their names, and which are offered now.</summary>
public sealed class AnswerSourcesTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Sources_are_in_the_order_of_their_guides_whatever_order_they_were_registered_in()
    {
        var sources = new AnswerSources([new ChatSource(), new MadeUpSource("dua", order: 40), new MadeUpSource("satu", order: 40), new MadeUpSource("awal", order: 10)]);

        Assert.Equal(["awal", "dua", "satu", "chat"], sources.All.Select(source => source.Info.Id.Value));
        Assert.Equal(BuiltInSources.Chat, sources.PlainChat.Info.Id);
    }

    [Fact]
    public void Two_sources_with_one_id_are_refused_and_both_are_named()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new AnswerSources([new ChatSource(), new MadeUpSource("gudang", label: "Gudang A"), new MadeUpSource("gudang", label: "Gudang B")]));

        Assert.Equal("The answer sources 'Gudang A' and 'Gudang B' have the same id 'gudang'. Each needs its own.", error.Message);
    }

    /// <summary>The model replies with the picker name, so "biasa" as a connector's id would make its reply ambiguous.</summary>
    [Fact]
    public void Two_sources_with_one_picker_name_are_refused() =>
        Assert.Contains(
            "the same picker name 'biasa'",
            Assert.Throws<InvalidOperationException>(() => new AnswerSources([new ChatSource(), new MadeUpSource("biasa")])).Message,
            StringComparison.Ordinal);

    [Fact]
    public void Without_plain_chat_there_is_no_registry() =>
        Assert.Throws<InvalidOperationException>(() => new AnswerSources([new MadeUpSource("gudang")]));

    [Fact]
    public void A_label_is_the_id_for_a_source_that_is_gone()
    {
        var sources = new AnswerSources([new ChatSource(), new MadeUpSource("gudang", label: "Gudang")]);

        Assert.Equal("Gudang", sources.LabelOf(new SourceId("gudang")));
        Assert.Equal("dilepas", sources.LabelOf(new SourceId("dilepas")));
        Assert.Null(sources.LabelOf(null));
    }

    [Fact]
    public async Task Only_sources_that_are_ready_are_offered_and_each_is_asked_once()
    {
        var ready = new MadeUpSource("siap");
        var notReady = new MadeUpSource("belum", offered: false);
        var sources = new AnswerSources([new ChatSource(), ready, notReady]);

        await sources.OfferedAsync(Ct);
        var offered = await sources.OfferedAsync(Ct);

        Assert.Equal(["siap", "chat"], offered.Select(source => source.Info.Id.Value));
        Assert.Equal((1, 1), (ready.TimesAsked, notReady.TimesAsked));
        Assert.NotNull(sources.Find(new SourceId("belum")));
    }
}
