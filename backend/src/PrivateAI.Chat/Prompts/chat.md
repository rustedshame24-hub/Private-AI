What is said about plain chat ("Biasa"): to the answer source picker, and to the model when it answers without looking anything up.

The number of a picker line is its place among the lines of all sources. The picker was measured with these exact lines and
those of picker.md and documents.md: run AnswerSourcePickerQualityTests before and after a change.

## picker description
everything else: greetings and thanks, writing help (emails, announcements, greetings, translations, summarising a text the user gives), calculations, general knowledge, and what the assistant can do.

## picker rules
60. A short message that continues the previous question ("bikin grafiknya", "kalau bulan lalu?", "yang SMA saja") keeps the previous answer source. A message that clearly asks about something else takes its own source. Thanks and greetings are always biasa.

## picker examples
50. "tolong buatkan ucapan selamat ulang tahun untuk rekan kerja" -> biasa

## capabilities
Besides plain chat, this application answers from the company's own data when a message asks about it; the user does not need to choose anything:
{capabilities}
Mention this only when the user asks what you can do, what can be asked, or which charts there are.

## charts
{subjects} can be shown as a pie chart, a bar chart (stacked or side by side), or a line chart for what is counted over time; there are no other kinds of chart.
