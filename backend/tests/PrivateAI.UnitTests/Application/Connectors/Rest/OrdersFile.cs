using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>
/// A REST connector file for data that is asked for by period, with every key such a file can have: orders fetched per month,
/// their monthly counts for long periods, and the goods they are for. <see cref="WarehouseFile"/> has the keys of a plain list.
/// </summary>
internal static class OrdersFile
{
    public const string Name = "pesanan.json";

    public const string Complete = """
        {
          "id": "pesanan",
          "type": "rest",
          "url": "http://localhost:5097/",
          "source": {
            "label": "Pesanan", "system": "sistem gudang", "description": "the orders of the warehouse, day by day.", "dataWords": ["pesanan", "order"], "everything": "semua pesanan"
          },
          "data": {
            "orders": {
              "path": "api/pesanan",
              "rows": "items",
              "period": { "column": "tanggal", "fromParameter": "mulai", "toParameter": "akhir", "per": "month", "skipsFetchDay": true },
              "columns": {
                "nomor": "text", "kode": "text", "nama": "text", "rak": "text", "tanggal": "date", "dikirim": "time", "diterima": "time",
                "status": { "type": "text", "oneOf": ["Selesai", "Tertunda", "Batal"] }
              },
              "required": ["nomor", "kode", "nama", "rak", "tanggal", "status"]
            },
            "monthly": {
              "path": "api/pesanan/rekap",
              "period": { "column": "bulan", "fromParameter": "mulai", "toParameter": "akhir", "per": "month" },
              "columns": { "bulan": "month", "rak": "text", "status": { "type": "text", "oneOf": ["Selesai", "Tertunda", "Batal"] }, "jumlah": "number" },
              "required": ["bulan", "rak", "status", "jumlah"]
            },
            "goods": {
              "path": "api/barang",
              "columns": { "kode": "text", "asal": "text", "tglBeli": "date" },
              "required": ["kode"]
            }
          },
          "catalog": {
            "data": "orders",
            "subject": "orders",
            "noun": "pesanan",
            "item": "order",
            "items": "orders",
            "system": "the warehouse system",
            "listNote": "(terlambat = sent after {terlambat.limit})",
            "name": "{nama}",
            "identify": "{nama} ({kode}) {tanggal}",
            "order": ["tanggal", "nomor"],
            "missing": "tidak tercatat",
            "line": [
              { "text": "{tanggal}: {nama} ({kode}, {rak}) {status}" },
              { "text": "terlambat", "when": ["terlambat"], "separator": ", " },
              { "text": "dikirim {dikirim}", "else": "jam kirim {dikirim}", "when": ["selesai", "dikirim"] }
            ],
            "limits": { "rows": 40, "chartCategories": 40, "tokensPerRow": 40 },
            "asksForAll": ["semua pesanan"],
            "itemField": "barang",
            "period": { "field": "tanggal", "from": "dari", "to": "sampai", "maxMonths": 24 },
            "join": { "data": "goods", "on": "kode" },
            "rollup": {
              "fromMonths": 4,
              "data": "monthly",
              "weight": "jumlah",
              "item": "order",
              "items": "orders",
              "identify": "{bulan} {rak} {status}: {jumlah} pesanan",
              "order": ["bulan", "rak", "status"],
              "countedFrom": "orders per month, shelf and status",
              "onlyCounts": "the orders per bulan, rak and status",
              "fields": { "rak": "rak", "status": "status", "bulan": "bulan" }
            },
            "distinct": {
              "noun": "barang", "column": "kode", "name": "{nama} ({kode})", "words": ["jumlah barang", "berapa barang"], "perDayWhenNarrowed": true
            },
            "conditions": {
              "selesai": { "field": "status", "value": "Selesai", "words": ["beres"] },
              "belum selesai": { "field": "status", "value": "belum selesai", "words": ["menggantung"] },
              "terlambat": { "field": "terlambat", "value": "ya", "words": ["telat"] },
              "tanpa jam terima": { "field": "tanpa_jam_terima", "value": "ya" }
            },
            "charts": {
              "splitBy": "status",
              "splitNote": "A pie chart of all orders can only be split by status or by shelf, so the split by status was drawn.",
              "narrowedBy": ["status", "terlambat", "tanpa_jam_terima"],
              "foldsSmallSlices": true,
              "pieShows": { "per": "rak", "counts": "selesai", "note": "The pie chart shows the orders that are done per shelf." }
            },
            "groupDetail": [
              { "condition": "selesai" },
              { "condition": "terlambat", "lists": true, "with": "jam_kirim" }
            ],
            "fields": {
              "barang": {
                "kind": "text", "label": "barang", "column": "nama", "codeColumn": "kode", "several": true, "groupLabel": "{nama} ({kode})",
                "description": "Item number or name, as the user wrote it."
              },
              "rak": { "kind": "category", "label": "rak", "column": "rak", "description": "Shelf, as the user wrote it." },
              "tanggal": { "kind": "date", "label": "tanggal", "column": "tanggal", "words": ["tgl"], "perDay": true },
              "status": {
                "kind": "category", "label": "status", "column": "status", "ladder": ["Selesai", "Tertunda", "Batal"],
                "dropsPrefix": ["yang", "status"], "aliases": { "belum selesai": ["Tertunda", "Batal"], "beres": ["Selesai"] },
                "everyValue": ["semua status"], "description": "Only orders with this status."
              },
              "terlambat": {
                "kind": "after", "label": "terlambat", "column": "dikirim", "limit": "15:00", "onlyWhere": { "status": "Selesai" },
                "words": ["telat"], "description": "ya for only the orders sent late."
              },
              "tanpa_jam_terima": { "kind": "missing", "label": "tanpa jam terima", "column": "diterima", "onlyWhere": { "status": "Selesai" } },
              "jam_kirim": { "kind": "timeOfDay", "label": "jam kirim", "column": "dikirim" },
              "menit_terlambat": { "kind": "minutesPast", "label": "menit terlambat", "flag": "terlambat", "unit": "menit" },
              "hari": {
                "kind": "weekday", "label": "hari", "column": "tanggal", "names": ["Senin", "Selasa", "Rabu", "Kamis", "Jumat", "Sabtu", "Minggu"]
              },
              "minggu": { "kind": "weekOf", "label": "minggu", "column": "tanggal" },
              "bulan": { "kind": "monthOf", "label": "bulan", "column": "tanggal" },
              "asal": { "kind": "category", "label": "asal", "from": "goods", "column": "asal", "description": "Where the goods are from." },
              "umur": { "kind": "yearsSince", "label": "umur", "from": "goods", "column": "tglBeli", "unit": "tahun" }
            }
          },
          "tools": {
            "list": { "name": "daftar_pesanan", "description": "List the orders.", "arguments": { "urut": "What to sort by." } },
            "count": { "name": "jumlah_pesanan", "description": "Count the orders.", "arguments": { "per": "What to count by.", "jenis": "Chart type." } },
            "help": {
              "name": "bantuan_pesanan", "description": "List what can be asked.", "text": "prompts/pesanan-help.md",
              "answer": {
                "asked": "The user asked what can be asked about the orders", "tag": "orders_help", "rules": [{ "text": "Answer from this list only." }]
              }
            }
          },
          "texts": {
            "instructions": "prompts/pesanan-instructions.md",
            "answer": {
              "asked": "The warehouse system was asked for its orders", "tag": "orders_data",
              "rules": [
                { "text": "Answer only from this data." },
                { "text": "Give every group listed.", "when": "groups" },
                { "text": "Say that the chart is split by status.", "when": "chartSplit" }
              ]
            },
            "followUp": {
              "about": "the orders", "topic": "orders",
              "keeps": ["belum selesai", "selesai", "tertunda", "terlambat"],
              "aboutEveryone": { "words": ["siapa", "apa saja"], "neverAdds": "item number" }
            }
          }
        }
        """;

    public const string Help = "What can be asked about the orders.";

    /// <summary>Every date the instructions can name.</summary>
    public const string Instructions =
        "Today is {today} ({weekday}) of {year}, yesterday was {yesterday}. Last week: {lastWeek.first} to {lastWeek.last}. " +
        "This month: {thisMonth.first} to {thisMonth.last}, its first week ends on {thisMonth.day7}. Last month: {lastMonth.first} to {lastMonth.last}.";

    public static string? Text(string path) => path switch
    {
        "prompts/pesanan-instructions.md" => Instructions + "\n",
        "prompts/pesanan-help.md" => Help + "\n",
        _ => null,
    };

    public static RestConnectorDefinition Read(string json = Complete) => RestConnectorReader.Read(Name, json, Text);

    /// <summary>The complete file with one part written differently; the part must be there exactly once.</summary>
    public static string With(string original, string replacement)
    {
        Assert.Equal(2, Complete.Split(original).Length);
        return Complete.Replace(original, replacement, StringComparison.Ordinal);
    }
}
