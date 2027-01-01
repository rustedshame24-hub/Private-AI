import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { chartCsv, chartFileName, chartSvg, type ExportPalette } from "./chart-export.ts";
import type { ChartDto, ToolCallDto } from "./api-types.ts";

const statusPie: ChartDto = {
  kind: "pie",
  title: "Jumlah hari per status",
  categories: ["Hadir", "Sakit", "Cuti"],
  series: [{ name: "Hari", values: [79, 2, 3] }],
};

const perEmployee: ChartDto = {
  kind: "bar",
  title: "Jumlah hari per karyawan",
  categories: ["Budi Santoso (K-001)", "Siti Aminah (K-002)"],
  series: [
    { name: "Hadir", values: [14, 12] },
    { name: "Sakit", values: [0, 2] },
    { name: "Cuti", values: [0, 0] },
  ],
};

const chartCall = (args: Record<string, string>): ToolCallDto => ({
  name: "grafik_absensi",
  arguments: args,
  succeeded: true,
  recordCount: 84,
  chart: null,
});

describe("chartCsv", () => {
  it("writes a pie as one row per slice with its count and share, separated by semicolons for Indonesian Excel", () => {
    assert.equal(chartCsv(statusPie), "Status;Hari;Persen (%)\r\nHadir;79;94\r\nSakit;2;2\r\nCuti;3;4\r\n");
  });

  it("writes stacked bars as one row per bar, a column per series and the total", () => {
    assert.equal(
      chartCsv(perEmployee),
      "Karyawan;Hadir;Sakit;Cuti;Total\r\nBudi Santoso (K-001);14;0;0;14\r\nSiti Aminah (K-002);12;2;0;14\r\n",
    );
  });

  it("quotes a value that holds the separator, a quote or a line break", () => {
    const csv = chartCsv({ ...perEmployee, categories: ['Gudang; Utara', 'Tim "A"'] });

    assert.match(csv, /\r\n"Gudang; Utara";14;0;0;14\r\n/);
    assert.match(csv, /\r\n"Tim ""A""";12;2;0;14\r\n/);
  });

  it("stops Excel from running a name from the HR system as a formula (CSV injection)", () => {
    const csv = chartCsv({ ...perEmployee, categories: ['=HYPERLINK("http://x")', "+62 Tim"] });
    const more = chartCsv({ ...perEmployee, categories: ["-Gudang", "@Produksi"] });

    assert.match(csv, /\r\n"'=HYPERLINK\(""http:\/\/x""\)";14/);
    assert.match(csv, /\r\n'\+62 Tim;12/);
    assert.match(more, /\r\n'-Gudang;14/);
    assert.match(more, /\r\n'@Produksi;12/);
  });

  it("also guards a name that starts with a tab or a carriage return, which Excel strips before reading a formula", () => {
    const csv = chartCsv({ ...perEmployee, categories: ["\t=1+1", "\r=1+1"] });

    assert.match(csv, /\r\n'\t=1\+1;14/);
    assert.match(csv, /\r\n"'\r=1\+1";12/);
  });
});

describe("chartFileName", () => {
  it("names the file after the chart and the period that was asked for", () => {
    assert.equal(
      chartFileName(statusPie, chartCall({ dari: "2026-12-01", sampai: "2026-12-31" }), "png"),
      "grafik-jumlah-hari-per-status-2026-12-01-sd-2026-12-31.png",
    );
  });

  it("uses one date for a single day and leaves out dates the model wrote in another format", () => {
    assert.equal(chartFileName(perEmployee, chartCall({ dari: "2026-12-07" }), "csv"), "grafik-jumlah-hari-per-karyawan-2026-12-07.csv");
    assert.equal(chartFileName(perEmployee, chartCall({ dari: "kemarin" }), "csv"), "grafik-jumlah-hari-per-karyawan.csv");
  });

  it("still gives a clean name when the title has no letters or digits", () => {
    assert.equal(chartFileName({ ...perEmployee, title: "???" }, chartCall({}), "csv"), "grafik.csv");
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

  it("colors a pie of departments with the palette's slots in order, and a folded rest gray", () => {
    const departments: ChartDto = {
      kind: "pie",
      title: "Jumlah hari hadir per departemen",
      categories: ["A", "B", "C", "D", "E", "F", "Lainnya (2 departemen)"],
      series: [{ name: "Hadir", values: [1, 1, 1, 1, 1, 1, 2] }],
    };
    const fills = [...chartSvg(departments, "", palette).matchAll(/<path d="[^"]+" fill="(#[0-9a-f]{6})"/g)].map((match) => match[1]);

    assert.deepEqual(fills, [...palette.series, palette.other]);
  });

  it("draws a standalone pie with title, subtitle, a slice per value and a legend with counts and shares", () => {
    const svg = chartSvg(statusPie, "Grafik absensi semua karyawan, 1–31 Des 2026", palette);

    assert.match(svg, /^<svg xmlns="http:\/\/www\.w3\.org\/2000\/svg" width="720" height="\d+"/);
    assert.match(svg, /<rect width="100%" height="100%" fill="#ffffff"\/>/);
    assert.match(svg, />Jumlah hari per status<\/text>/);
    assert.match(svg, />Grafik absensi semua karyawan, 1–31 Des 2026<\/text>/);
    assert.equal(svg.match(/<path /g)?.length, 3);
    assert.match(svg, />Hadir 79 \(94%\)<\/text>/);
    assert.match(svg, />Cuti 3 \(4%\)<\/text>/);
    assert.ok(svg.includes('fill="#f47230"'), "Sakit keeps its orange");
  });

  it("draws stacked bars with a legend, a label and a total per bar, and leaves out zero parts", () => {
    const svg = chartSvg(perEmployee, "", palette);

    assert.match(svg, />Budi Santoso \(K-001\)<\/text>/);
    assert.match(svg, />14<\/text>/);
    assert.match(svg, />Sakit<\/text>/);
    // Parts: Budi Hadir; Siti Hadir + Sakit. The last part of each bar is a path, rounded at its data end (as on
    // screen); the others, the background and the three legend swatches are rects.
    assert.equal(svg.match(/<rect /g)?.length, 1 + 3 + 1);
    assert.equal(svg.match(/<path /g)?.length, 2);
  });

  it("draws bars of one status in that status's color", () => {
    const sickDays: ChartDto = {
      kind: "bar",
      title: "Jumlah hari sakit per karyawan",
      categories: ["Budi Santoso (K-001)", "Siti Aminah (K-002)"],
      series: [{ name: "Sakit", values: [1, 2] }],
    };
    const fills = [...chartSvg(sickDays, "", palette).matchAll(/<path d="[^"]+" fill="(#[0-9a-f]{6})"/g)].map((match) => match[1]);

    assert.deepEqual(fills, ["#f47230", "#f47230"]);
  });

  it("rounds only the data end of a bar, not where it starts", () => {
    const svg = chartSvg({ ...perEmployee, categories: ["Budi"], series: [{ name: "Hadir", values: [5] }] }, "", palette);
    const bar = /<path d="([^"]+)"/.exec(svg)![1];

    // Two arcs, both on the right: the path starts on the left edge and comes back to it straight, so that side is square.
    assert.equal(bar.match(/A/g)?.length, 2);
    assert.match(bar, /^M([\d.]+) [\d.]+ H.* H\1 Z$/);
  });

  it("grows taller with every bar", () => {
    const height = (svg: string) => Number(/height="(\d+)"/.exec(svg)![1]);
    const more = { ...perEmployee, categories: ["A", "B", "C", "D"], series: [{ name: "Hadir", values: [1, 2, 3, 4] }] };

    assert.ok(height(chartSvg(more, "", palette)) > height(chartSvg(perEmployee, "", palette)));
  });

  it("escapes names from the HR system, so they cannot break or inject into the drawing", () => {
    const svg = chartSvg({ ...perEmployee, categories: ["Tim <b>&</b>", "Siti"] }, "", palette);

    assert.ok(svg.includes(">Tim &lt;b&gt;&amp;&lt;/b&gt;</text>"));
    assert.ok(!svg.includes("<b>"));
  });
});
