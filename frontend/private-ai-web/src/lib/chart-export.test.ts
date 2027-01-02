import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { chartCsv, chartFileName, chartSvg, type ExportPalette } from "./chart-export.ts";
import type { ChartDto, ToolCallDto } from "./api-types.ts";

// A made-up system: this UI knows no status, unit or tool of any real one.
const plain = { unit: null, isTimeOfDay: false, note: null };

const statusPie: ChartDto = {
  ...plain,
  kind: "pie",
  title: "Jumlah kiriman per status",
  categories: ["Sampai", "Hilang", "Kembali"],
  series: [{ name: "Kiriman", values: [79, 2, 3], color: 1 }],
  categoryColors: [1, 2, 3],
  unit: "kiriman",
};

const perDriver: ChartDto = {
  ...plain,
  kind: "bar",
  title: "Jumlah kiriman per sopir dan status",
  categories: ["Budi (S-1)", "Siti (S-2)"],
  series: [
    { name: "Sampai", values: [14, 12], color: 1 },
    { name: "Hilang", values: [0, 2], color: 2 },
    { name: "Kembali", values: [0, 0], color: 3 },
  ],
  categoryColors: [1, 2],
  unit: "kiriman",
};

const averages = (chart: Partial<ChartDto>): ChartDto => ({
  ...plain,
  kind: "bar",
  title: "Lama jalan per kota",
  categories: ["Bekasi", "Bogor"],
  series: [{ name: "Lama jalan", values: [478, 1020], color: 1 }],
  categoryColors: [1, 2],
  ...chart,
});

const chartCall = (from: string | null, to: string | null): ToolCallDto => ({
  name: "hitung_kiriman",
  arguments: {},
  succeeded: true,
  recordCount: 84,
  chart: null,
  description: "Jumlah kiriman per status: 84 kiriman",
  from,
  to,
  keyNumber: null,
  table: null, canFetchRows: false,
});

describe("chartCsv", () => {
  it("writes a pie as one row per slice with its count and share, separated by semicolons for Indonesian Excel", () => {
    assert.equal(chartCsv(statusPie), "Status;Kiriman;Persen (%)\r\nSampai;79;94\r\nHilang;2;2\r\nKembali;3;4\r\n");
  });

  it("writes stacked bars as one row per bar, a column per series and the total", () => {
    assert.equal(
      chartCsv(perDriver),
      "Sopir;Sampai;Hilang;Kembali;Total\r\nBudi (S-1);14;0;0;14\r\nSiti (S-2);12;2;0;14\r\n",
    );
  });

  it("quotes a value that holds the separator, a quote or a line break", () => {
    const csv = chartCsv({ ...perDriver, categories: ['Gudang; Utara', 'Tim "A"'] });

    assert.match(csv, /\r\n"Gudang; Utara";14;0;0;14\r\n/);
    assert.match(csv, /\r\n"Tim ""A""";12;2;0;14\r\n/);
  });

  it("stops Excel from running a name from a system as a formula (CSV injection)", () => {
    const csv = chartCsv({ ...perDriver, categories: ['=HYPERLINK("http://x")', "+62 Tim"] });
    const more = chartCsv({ ...perDriver, categories: ["-Gudang", "@Produksi"] });

    assert.match(csv, /\r\n"'=HYPERLINK\(""http:\/\/x""\)";14/);
    assert.match(csv, /\r\n'\+62 Tim;12/);
    assert.match(more, /\r\n'-Gudang;14/);
    assert.match(more, /\r\n'@Produksi;12/);
  });

  it("says the unit over the numbers, and writes times of day as times", () => {
    assert.equal(chartCsv(averages({ unit: "menit" })), "Kota;Lama jalan (menit)\r\nBekasi;478\r\nBogor;1020\r\n");
    assert.equal(chartCsv(averages({ unit: "%" })), "Kota;Lama jalan (%)\r\nBekasi;478\r\nBogor;1020\r\n");
    assert.equal(chartCsv(averages({ isTimeOfDay: true })), "Kota;Lama jalan\r\nBekasi;07:58\r\nBogor;17:00\r\n");
  });

  it("also guards a name that starts with a tab or a carriage return, which Excel strips before reading a formula", () => {
    const csv = chartCsv({ ...perDriver, categories: ["\t=1+1", "\r=1+1"] });

    assert.match(csv, /\r\n'\t=1\+1;14/);
    assert.match(csv, /\r\n"'\r=1\+1";12/);
  });
});

describe("chartFileName", () => {
  it("names the file after the chart and the days it is about", () => {
    assert.equal(
      chartFileName(statusPie, chartCall("2026-12-01", "2026-12-31"), "png"),
      "grafik-jumlah-kiriman-per-status-2026-12-01-sd-2026-12-31.png",
    );
  });

  it("uses one date for a single day and none without a period", () => {
    assert.equal(chartFileName(perDriver, chartCall("2026-12-07", "2026-12-07"), "csv"), "grafik-jumlah-kiriman-per-sopir-dan-status-2026-12-07.csv");
    assert.equal(chartFileName(perDriver, chartCall(null, null), "csv"), "grafik-jumlah-kiriman-per-sopir-dan-status.csv");
  });

  it("still gives a clean name when the title has no letters or digits", () => {
    assert.equal(chartFileName({ ...perDriver, title: "???" }, chartCall(null, null), "csv"), "grafik.csv");
  });
});

describe("chartSvg", () => {
  const palette: ExportPalette = {
    background: "#ffffff",
    ink: "#1e2925",
    muted: "#56655e",
    series: ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17"],
    other: "#9aa5a0",
  };

  const about = (subtitle: string, system: string | null = null) => ({ subtitle, system });
  const fillsOf = (chart: ChartDto) =>
    [...chartSvg(chart, about(""), palette).matchAll(/<path d="[^"]+" fill="(#[0-9a-f]{6})"/g)].map((match) => match[1]);

  it("takes the colors from the API, and gray for what has none", () => {
    const cities: ChartDto = {
      ...statusPie,
      title: "Jumlah kiriman per kota",
      categories: ["A", "B", "C", "D", "E", "F", "Lainnya (2 kota)"],
      series: [{ name: "Kiriman", values: [1, 1, 1, 1, 1, 1, 2], color: 1 }],
      categoryColors: [6, 5, 4, 3, 2, 1, null],
    };

    assert.deepEqual(fillsOf(cities), [...palette.series.toReversed(), palette.other]);
  });

  it("draws a standalone pie with title, subtitle, a slice per value and a legend with counts and shares", () => {
    const svg = chartSvg(statusPie, about("Jumlah kiriman per status, 1–31 Des 2026: 84 kiriman"), palette);

    assert.match(svg, /^<svg xmlns="http:\/\/www\.w3\.org\/2000\/svg" width="720" height="\d+"/);
    assert.match(svg, /<rect width="100%" height="100%" fill="#ffffff"\/>/);
    assert.match(svg, />Jumlah kiriman per status<\/text>/);
    assert.match(svg, />Jumlah kiriman per status, 1–31 Des 2026: 84 kiriman<\/text>/);
    assert.equal(svg.match(/<path /g)?.length, 3);
    assert.match(svg, />Sampai 79 \(94%\)<\/text>/);
    assert.match(svg, />Kembali 3 \(4%\)<\/text>/);
    assert.ok(svg.includes('fill="#f47230"'), "Hilang keeps its orange");
  });

  it("draws stacked bars with a legend, a label and a total per bar, and leaves out zero parts", () => {
    const svg = chartSvg(perDriver, about(""), palette);

    assert.match(svg, />Budi \(S-1\)<\/text>/);
    assert.match(svg, />14<\/text>/);
    assert.match(svg, />Hilang<\/text>/);
    // Parts: Budi Sampai; Siti Sampai + Hilang. The last part of each bar is a path, rounded at its data end (as on
    // screen); the others, the background and the three legend swatches are rects.
    assert.equal(svg.match(/<rect /g)?.length, 1 + 3 + 1);
    assert.equal(svg.match(/<path /g)?.length, 2);
  });

  it("draws bars of one series in the color of each bar", () => {
    const lost: ChartDto = { ...averages({}), series: [{ name: "Hilang", values: [1, 2], color: 2 }], categoryColors: [2, 2] };

    assert.deepEqual(fillsOf(lost), ["#f47230", "#f47230"]);
  });

  it("names the system the numbers come from", () => {
    assert.match(chartSvg(statusPie, about("", "Sistem Kirim <1>"), palette), />Sumber: Sistem Kirim &lt;1&gt;, diolah Private AI<\/text>/);
    assert.match(chartSvg(statusPie, about(""), palette), />Diolah Private AI<\/text>/);
  });

  it("writes the unit in the title and the values as on screen", () => {
    const minutes = chartSvg(averages({ unit: "menit" }), about(""), palette);
    const times = chartSvg(averages({ isTimeOfDay: true }), about(""), palette);

    assert.match(minutes, />Lama jalan per kota \(menit\)<\/text>/);
    assert.match(minutes, />1\.020<\/text>/);
    assert.match(times, />07:58<\/text>/);
  });

  it("rounds only the data end of a bar, not where it starts", () => {
    const svg = chartSvg({ ...perDriver, categories: ["Budi"], series: [{ name: "Sampai", values: [5], color: 1 }] }, about(""), palette);
    const bar = /<path d="([^"]+)"/.exec(svg)![1];

    // Two arcs, both on the right: the path starts on the left edge and comes back to it straight, so that side is square.
    assert.equal(bar.match(/A/g)?.length, 2);
    assert.match(bar, /^M([\d.]+) [\d.]+ H.* H\1 Z$/);
  });

  it("draws a line per series with a legend, an axis and a mark at each point", () => {
    const perDay: ChartDto = {
      ...perDriver,
      kind: "line",
      title: "Jumlah kiriman per tanggal dan status",
      categories: ["2026-12-01", "2026-12-02"],
    };
    const svg = chartSvg(perDay, about(""), palette);

    assert.deepEqual([...svg.matchAll(/<path d="[^"]+" fill="none" stroke="(#[0-9a-f]{6})"/g)].map((match) => match[1]), palette.series.slice(0, 3));
    assert.equal(svg.match(/<circle /g)?.length, 6);
    assert.match(svg, />1 Des<\/text>/);
    assert.match(svg, />15<\/text>/);
    assert.match(svg, />Hilang<\/text>/);
  });

  it("draws bars side by side with a value at each, also at zero", () => {
    const svg = chartSvg({ ...perDriver, kind: "groupedBar" }, about(""), palette);

    assert.equal(svg.match(/<path /g)?.length, 3); // three values above zero
    assert.equal(svg.match(/>0<\/text>/g)?.length, 3);
    assert.match(svg, />Sampai<\/text>/);
  });

  it("grows taller with every bar", () => {
    const height = (svg: string) => Number(/height="(\d+)"/.exec(svg)![1]);
    const more = { ...perDriver, categories: ["A", "B", "C", "D"], series: [{ name: "Sampai", values: [1, 2, 3, 4], color: 1 }] };

    assert.ok(height(chartSvg(more, about(""), palette)) > height(chartSvg(perDriver, about(""), palette)));
  });

  it("escapes names from a system, so they cannot break or inject into the drawing", () => {
    const svg = chartSvg({ ...perDriver, categories: ["Tim <b>&</b>", "Siti"] }, about(""), palette);

    assert.ok(svg.includes(">Tim &lt;b&gt;&amp;&lt;/b&gt;</text>"));
    assert.ok(!svg.includes("<b>"));
  });
});
