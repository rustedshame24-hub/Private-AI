using PrivateAI.Memory.Application;
using PrivateAI.QualityTests.Chat;
using PrivateAI.TestSupport;

namespace PrivateAI.UnitTests.Application.EarlierConversations;

/// <summary>Which messages refer to an earlier conversation, and what they ask about it.</summary>
public sealed class EarlierTalkTests
{
    [Theory]
    [InlineData("dulu kita pernah bahas PC untuk AI, rekomendasimu apa?")]
    [InlineData("yang kemarin kita bahas soal shift itu apa ya ?")]
    [InlineData("waktu itu kamu sarankan pola kerja apa buat operator yang kecapekan?")]
    [InlineData("dulu aku pernah cerita soal mesin press yang macet")]
    [InlineData("anggaran pelatihan yang pernah kubilang jadinya berapa?")]
    [InlineData("siapa sopir ke Cirebon yang kemarin aku sebut?")]
    [InlineData("percakapan kita soal 5S kemarin, contohnya apa aja?")]
    [InlineData("bulan lalu aku tanya soal siapa yang telat, bisa buka lagi percakapannya?")]
    [InlineData("kmrn km rekomendasiin laptop apa?")]
    [InlineData("Kemarin kita ngobrolin apa aja?")]
    [InlineData("rumus yang pernah kamu ajarin apa?")]
    [InlineData("yang kamu kasih kemarin apa?")]
    [InlineData("yang kita diskusikan soal forklift itu gimana?")]
    [InlineData("kemarin solusimu apa aja?")]
    [InlineData("aku kemarin nanya apa aja?")]
    [InlineData("sarung tangan yang kata kamu aman waktu itu apa?")]
    [InlineData("kemarin kita bahas catatan rapat vendor, isinya apa?")]
    public void A_message_that_says_who_talked_and_when_is_about_a_conversation(string message) => Assert.True(EarlierTalk.IsMeantBy(message));

    /// <summary>The model chooses for these: some are about a conversation, and others about the company's data or a meeting.</summary>
    [Theory]
    [InlineData("kartu grafis yang waktu itu kupilih apa ya?")]
    [InlineData("minggu lalu aku minta kerangka presentasi, isinya apa saja?")]
    [InlineData("jadinya outing kita diputuskan ke mana waktu itu?")]
    [InlineData("vendor kemasan mana yang akhirnya kita pilih?")]
    [InlineData("dulu kita hitung butuh berapa titik?")]
    [InlineData("kemarin kita kirim berapa truk?")]
    [InlineData("aku mau tanya siapa yang telat kemarin")]
    [InlineData("kamu bisa cek absensi kemarin?")]
    [InlineData("coba kamu cek dulu absensinya")]
    [InlineData("bisa kamu sebutkan siapa yang cuti minggu lalu?")]
    [InlineData("berapa karyawan kita yang sakit minggu lalu?")]
    [InlineData("rapat kemarin kita bahas apa aja?")]
    [InlineData("kemarin yang kita bahas di rapat apa aja?")]
    [InlineData("kita mau bahas absensi minggu lalu, siapa aja yang telat?")]
    [InlineData("apa yang harus dibahas di rapat minggu lalu?")]
    public void A_message_that_may_also_be_about_something_else_is_left_to_the_model(string message) => Assert.Null(EarlierTalk.IsMeantBy(message));

    /// <summary>For these the picker is asked exactly what it was asked before there was such a source.</summary>
    [Theory]
    [InlineData("siapa yang terlambat kemarin?")]
    [InlineData("PC apa yang kamu sarankan untuk AI?")]
    [InlineData("rekomendasi laptop untuk kantor")]
    [InlineData("apa yang harus dibahas di rapat pagi?")]
    [InlineData("jelaskan konsep 5S")]
    [InlineData("work order yang dibuat kemarin mana aja?")]
    [InlineData("aku mau cuti minggu depan, aturannya gimana?")]
    [InlineData("jawabanmu sebelumnya kurang jelas")]
    [InlineData("jumlah tamu kemarin berapa?")]
    [InlineData("bikin pie")]
    [InlineData("halo")]
    public void Any_other_message_is_not(string message) => Assert.False(EarlierTalk.IsMeantBy(message));

    /// <summary>
    /// The 282 questions the picker is measured with, and the thirty conversations about data. It is asked about them word for
    /// word as before, so its result cannot have changed.
    /// </summary>
    [Fact]
    public void None_of_the_questions_about_other_things_is()
    {
        var taken = AnswerSourcePickerDataset.Cases.Select(question => question.Message)
            .Concat(ContextConversations.All.SelectMany(conversation => conversation.Messages).Select(message => message.Text))
            .Where(message => EarlierTalk.IsMeantBy(message) != false);

        Assert.Equal(282, AnswerSourcePickerDataset.Cases.Count);
        Assert.Empty(taken);
    }

    /// <summary>The questions the real models are measured with, so that a change of the words is noticed without them.</summary>
    [Fact]
    public void All_of_the_questions_it_is_measured_with_are_at_least_offered()
    {
        var missed = EarlierConversationsDataset.All.Concat(EarlierConversationsDataset.Pasted).SelectMany(earlier => earlier.Asked)
            .Concat(EarlierConversationsDataset.NeverDiscussed.Select(question => question.Asked))
            .Where(message => EarlierTalk.IsMeantBy(message) == false);

        Assert.Empty(missed);
    }

    /// <summary>The model may still choose the right source for these, and the words must leave it that choice.</summary>
    [Fact]
    public void None_of_the_questions_that_only_look_like_it_is_taken_from_the_model() =>
        Assert.DoesNotContain(EarlierConversationsDataset.AboutOtherThings, question => EarlierTalk.IsMeantBy(question.Asked) == true);

    /// <summary>The words that refer are in every such question, and make one that was never talked about look like one that was.</summary>
    [Theory]
    [InlineData("dulu kita pernah bahas PC untuk AI, rekomendasimu apa?", "PC AI")]
    [InlineData("kita pernah bahas M-17, masalahnya apa?", "M-17 masalahnya")]
    [InlineData("minggu lalu aku minta cuti dua minggu, suratnya gimana?", "cuti dua minggu suratnya")]
    [InlineData("kartu grafis yang waktu itu kupilih apa ya?", "kartu grafis")]
    [InlineData("Waktu Itu Kamu nyaranin QR apa barcode biasa buat rak?", "QR barcode biasa rak")]
    public void The_topic_is_what_is_left_without_them(string message, string topic) => Assert.Equal(topic, EarlierTalk.TopicOf(message));

    [Theory]
    [InlineData("kemarin kita bahas apa aja?")]
    [InlineData("minggu lalu kita ngobrol apa?")]
    [InlineData("percakapan kita sebelumnya")]
    [InlineData("aku kemarin nanya apa aja?")]
    public void A_message_that_names_no_topic_has_none(string message) => Assert.Equal("", EarlierTalk.TopicOf(message));
}
