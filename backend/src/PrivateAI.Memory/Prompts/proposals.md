What the model is asked about something a user said of themselves, to propose it to be remembered. It is not asked whether it is worth
remembering: llama3.1:8b then says "no" to nearly everything, or takes a doubt or a thank-you for a fact. Asked what it is about it says
that well, in its own words, and code reads from them whether it lasts (KindOfProposal). It is given as something that
was said, in quotes: without them qwen3:8b answers the user instead. An instruction to only label it has llama3.1:8b propose too much.
The examples are sent as turns of a conversation, in this order. After any change run ProposalsQualityTests (docs/arsitektur/03-hasil-ukur.md, R5d).

## question
A user said something to an assistant. What is it about?

## message
They said: "{text}"

## examples
aku teknisi listrik di pabrik kertas => their work
aku mau nanya sesuatu => a question now
aku alergi udang => their health
aku lagi capek => a feeling now
kami jadinya beli pompa merek Ebara => a choice that was made
aku masih bingung soal itu => a doubt now
timku ada 5 orang => their team
besok aku cuti => tomorrow only
jawab aku selalu pakai bahasa Jawa => how they always want to be answered
aku suka jawabanmu yang tadi => about one answer
aku lagi kuliah malam jurusan teknik => their study
tadi aku salah kirim file => today only
mobil kantor kami diesel => what they use at work
aku pengen tahu sejarah kopi => a question now
istriku vegetarian => their family
sepupuku suka main bola => somebody else
trims, penjelasanmu membantu => about one answer
aku masih menimbang sewa atau beli gedung => a doubt now
menurutku saran pertama lebih bagus => about one answer
kami pakai truk sewaan buat kirim barang => what they use at work
aku ingin paham cara kerja turbin => a question now
aku lebih nyaman dijawab pakai daftar => how they always want to be answered
kita pakai cara yang pertama aja => about one answer
direkturku baru pulang dari Jepang => somebody else
