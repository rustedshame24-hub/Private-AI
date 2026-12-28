using PrivateAI.Sources.Connectors.Rest;

namespace PrivateAI.UnitTests.Application.Connectors.Rest;

/// <summary>A REST connector file with every key in it, for a system that has nothing to do with the ones of the demo customer.</summary>
internal static class WarehouseFile
{
    public const string Name = "gudang.json";

    public const string Instructions = "Today is {today} ({weekday}). You can look up the goods with daftar_barang and jumlah_barang.";
    public const string Help = "What can be asked about the goods: their name, shelf and age.";

    public const string Complete = """
        {
          // Comments are allowed: a connector file is written by hand.
          "id": "gudang",
          "type": "rest",
          "url": "http://localhost:5096/",
          "timeoutSeconds": 15,
          "retries": 2,
          "failuresBeforePause": 5,
          "pauseSeconds": 60,
          "auth": { "type": "apiKey", "header": "X-Api-Key" },
          "source": {
            "label": "Gudang",
            "system": "sistem gudang",
            "about": "Barang di gudang.",
            "name": "barang",
            "order": 25,
            "description": "the goods in the warehouse: name, shelf and age.",
            "examples": ["barang apa saja di rak A?", "berapa barang per rak?"],
            "exampleLines": [{ "order": 60, "text": "previous answer source barang, \"yang di rak B saja\" -> barang" }],
            "rules": [{ "order": 30, "text": "How many goods there are is barang; how many were sold is pesanan.", "onlyWith": ["pesanan"] }],
            "capability": { "order": 35, "text": "Goods (barang): name, shelf and age.", "charts": "goods" }
          },
          "data": {
            "barang": {
              "path": "api/barang",
              "rows": "items",
              "paging": { "pageParameter": "page", "sizeParameter": "pageSize", "rowsPerPage": 50 },
              "columns": { "kode": "text", "nama": "text", "rak": "text", "catatan": "text", "tglBeli": "date" },
              "required": ["kode", "nama"]
            }
          },
          "catalog": {
            "data": "barang",
            "noun": "barang",
            "item": "item",
            "items": "items",
            "system": "the warehouse system",
            "listNote": "(kode is the item's number)",
            "name": "{nama}",
            "identify": "{nama}, kode {kode}",
            "order": ["kode"],
            "missing": "tidak tercatat",
            "line": [
              { "text": "{nama} ({kode}), rak {rak}" },
              { "text": "umur {umur} tahun (dibeli {tglBeli})", "else": "dibeli {tglBeli}" }
            ],
            "limits": { "rows": 20, "chartCategories": 40, "tokensPerRow": 75 },
            "wordLists": { "request": ["data", "daftar"], "other": ["pesanan"] },
            "asksForAll": ["semua barang", "barang"],
            "itemField": "barang",
            "fields": {
              "barang": {
                "kind": "text", "label": "barang", "column": "nama", "codeColumn": "kode", "words": ["nama barang", "produk"], "several": true,
                "ignoresAny": ["request"], "description": "Item number or name, exactly as the user wrote it."
              },
              "rak": {
                "kind": "category", "label": "rak", "column": "rak", "words": ["lokasi"], "ladder": ["A", "B"], "dropsPrefix": ["rak"],
                "description": "Shelf, as the user wrote it."
              },
              "catatan": { "kind": "text", "label": "catatan", "column": "catatan", "ignoresOnly": ["request", "other"] },
              "umur": {
                "kind": "yearsSince", "label": "umur", "column": "tglBeli", "words": ["usia"], "unit": "tahun", "groupSize": 5, "firstGroup": 0,
                "explain": "whole years on {today}", "superlatives": ["tertua", "termuda"], "description": "Age in whole years."
              },
              "tahun_beli": { "kind": "yearOf", "label": "tahun beli", "column": "tglBeli" },
              "tanggal_beli": { "kind": "date", "label": "tanggal beli", "column": "tglBeli", "words": ["dibeli"] },
              "ulang_tahun_beli": { "kind": "anniversary", "label": "ulang tahun beli", "column": "tglBeli", "turns": "ke-{years}" }
            }
          },
          "tools": {
            "list": {
              "name": "daftar_barang", "description": "List the goods.",
              "arguments": { "urut": "What to sort by.", "teratas": "How many to list." }
            },
            "count": {
              "name": "jumlah_barang", "description": "Count the goods per group.",
              "arguments": { "per": "What to count by: rak or umur.", "hitung": "What to work out instead.", "jenis": "Chart type: pie, bar." }
            },
            "help": {
              "name": "bantuan_barang", "description": "List what can be asked.", "text": "prompts/gudang-help.md",
              "lines": [{ "text": "- Orders are asked in a separate message.", "onlyWith": ["pesanan"] }]
            }
          },
          "texts": {
            "instructions": "prompts/gudang-instructions.md",
            "answer": {
              "asked": "The warehouse system was asked for its goods to answer the user's question",
              "tag": "goods_data",
              "chartCounts": "goods or orders",
              "rules": [
                { "text": "Answer only from this data." },
                { "text": "Say that orders can be asked in a separate message.", "onlyWith": ["pesanan"] },
                { "text": "Say that orders are not available.", "onlyWithout": ["pesanan"] },
                { "text": "Name every item listed.", "when": "list" },
                { "text": "Give every group listed.", "when": "count" }
              ]
            },
            "followUp": {
              "about": "the goods in the warehouse", "topic": "goods", "rules": ["Keep the shelf."],
              "examples": ["\"barang di rak A?\" / \"yang di rak B?\" -> \"barang di rak B?\""]
            }
          },
          "testQuestions": [
            { "question": "barang di rak A?", "tool": "daftar_barang", "arguments": { "rak": "A" } }
          ],
        }
        """;

    /// <summary>The customer folder's text files, as the reader asks for them.</summary>
    public static string? Text(string path) => path switch
    {
        "prompts/gudang-instructions.md" => Instructions + "\r\n",
        "prompts/gudang-help.md" => Help + "\n",
        "prompts/gudang-kosong.md" => " \n",
        _ => null,
    };

    /// <summary>A row as the system gives it.</summary>
    public static RestRow Item(string code, string name, string shelf, DateOnly? bought = null, string? note = null)
    {
        var texts = new Dictionary<string, string> { ["kode"] = code, ["nama"] = name, ["rak"] = shelf };
        if (note is not null)
        {
            texts.Add("catatan", note);
        }

        return new RestRow(texts, bought is { } day ? new Dictionary<string, DateOnly> { ["tglBeli"] = day } : new Dictionary<string, DateOnly>());
    }

    public static RestConnectorDefinition Read(string json = Complete) => RestConnectorReader.Read(Name, json, Text);

    /// <summary>The complete file with one part written differently; the part must be there exactly once.</summary>
    public static string With(string original, string replacement)
    {
        Assert.Equal(2, Complete.Split(original).Length);
        return Complete.Replace(original, replacement, StringComparison.Ordinal);
    }
}
