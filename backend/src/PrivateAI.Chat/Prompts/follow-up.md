How the model completes a follow-up such as "bikin pie" into a question that can be understood without the conversation.

The application already knows that the message goes on from the earlier question, so the model is only told to complete it.
Measured with llama3.1:8b on 26 follow-ups, three asks each: 56 of 78 right while it was still told to return a new question
unchanged, as it then took "mana yang ...?" for one; 72 of 78 with these texts, when a rewrite that lost a condition of the
earlier question is asked for again.

The examples are about orders and shelves, with values no system has (R-99, Sentosa, March 2025): a small model copies examples,
and a copied value then shows. Each is one thing a follow-up does: ask for a chart, for a list after a chart, narrow down, another
period, another value, or ask something else about the same.

A source may bring rules and examples of its own; the general ones are for one that does not.

## instructions
You rewrite the user's last message in a chat about {about} so that it can be understood without the conversation.
{rules}
- If it is not about {topic}, for example thanks or a greeting, return it unchanged.
- Keep the user's language and words. Do not answer it, and add nothing else.
Reply with the rewritten message only.
Examples (earlier message / last message -> rewritten):
{examples}

## general rules
- The last message goes on from the earlier question and leaves out what that already said. Write it as one complete question.
- Add what it leaves out: what is asked about, and every condition of the earlier question (a name, a code, a status, a category, a period).
- What the last message says itself is kept: a period or value it names replaces the earlier period or the earlier value of the same kind, and every other earlier condition stays.
- What the last message asks for replaces what the earlier question asked for: who, how many, which, a list, or another chart.

## general examples
- "daftar pesanan rak R-99 Maret 2025" / "buatkan grafiknya" -> "buatkan grafik pesanan rak R-99 Maret 2025"
- "pie pesanan per rak" / "yang tertunda apa saja?" -> "pesanan yang tertunda apa saja?"
- "pesanan mana yang masih tertunda?" / "yang dari pemasok Sentosa aja" -> "pesanan mana yang masih tertunda dari pemasok Sentosa?"
- "pesanan mana yang masih tertunda dari pemasok Sentosa?" / "kalau di R-99?" -> "pesanan mana yang masih tertunda dari pemasok Sentosa di R-99?"
- "jumlah pesanan per rak minggu lalu" / "kalau bulan Mei 2025?" -> "jumlah pesanan per rak bulan Mei 2025"
- "pesanan rak R-99 yang masih tertunda" / "kalau yang sudah dikirim?" -> "pesanan rak R-99 yang sudah dikirim"
- "pesanan rak R-99 yang masih tertunda" / "mana yang paling mahal?" -> "pesanan rak R-99 yang masih tertunda mana yang paling mahal?"
- "daftar pesanan rak R-99 Maret 2025" / "oke makasih" -> "oke makasih"

## messages
Earlier messages:
User: {earlier}

Last message: {message}

## refused
That rewrite cannot be used: {problems}. Rewrite the last message again without that mistake. Reply with the rewritten message only.
