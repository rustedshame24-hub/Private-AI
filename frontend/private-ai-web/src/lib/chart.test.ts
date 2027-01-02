import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { barColor, barRows, chartColor, chartTitle, describeChart, formatValue, groupLabel, pieSlices, shares } from "./chart.ts";
import type { ChartDto } from "./api-types.ts";

// A made-up system: this UI knows no status, unit or tool of any real one.
const plain = { unit: null, isTimeOfDay: false };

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
    { name: "Sampai", values: [14, 11], color: 1 },
    { name: "Hilang", values: [0, 2], color: 2 },
    { name: "Kembali", values: [0, 1], color: 3 },
  ],
  categoryColors: [1, 2],
  unit: "kiriman",
};

const averages = (chart: Partial<ChartDto>): ChartDto => ({
  ...plain,
  kind: "bar",
  title: "Lama jalan per kota",
  categories: ["Bekasi", "Bogor"],
  series: [{ name: "Lama jalan", values: [478, 1320], color: 1 }],
  categoryColors: [1, 2],
  ...chart,
});

describe("chartColor", () => {
  it("is the color of a place in the palette, and gray without one or past the last", () => {
    assert.equal(chartColor(1), "var(--chart-1)");
    assert.equal(chartColor(6), "var(--chart-6)");
    assert.equal(chartColor(null), "var(--chart-other)");
    assert.equal(chartColor(7), "var(--chart-other)");
    assert.equal(chartColor(0), "var(--chart-other)");
  });
});

describe("barColor", () => {
  const colorsOf = (chart: ChartDto) =>
    barRows(chart).map((row, rowIndex) => row.segments.map((segment) => barColor(chart, segment, rowIndex)));

  it("colors stacked bars by their series, as the API says", () => {
    assert.deepEqual(colorsOf({ ...perDriver, categoryColors: [5, 6] }), [[1], [1, 2, 3]]);
  });

  it("colors bars of one series by their category, as the API says", () => {
    assert.deepEqual(colorsOf({ ...statusPie, kind: "bar", categoryColors: [4, null, 2] }), [[4], [null], [2]]);
  });
});

describe("formatValue", () => {
  it("writes whole numbers the Indonesian way, without the unit, which the title has", () => {
    assert.equal(formatValue(averages({ unit: "menit" }), 1320), "1.320");
  });

  it("writes a percentage and a time of day as what they are", () => {
    assert.equal(formatValue(averages({ unit: "%" }), 94), "94%");
    assert.equal(formatValue(averages({ isTimeOfDay: true }), 478), "07:58");
    assert.equal(formatValue(averages({ isTimeOfDay: true }), 1020), "17:00");
  });
});

describe("chartTitle", () => {
  it("adds the unit, unless the title or the numbers say it", () => {
    assert.equal(chartTitle(averages({ unit: "menit" })), "Lama jalan per kota (menit)");
    assert.equal(chartTitle(averages({ unit: "%" })), "Lama jalan per kota");
    assert.equal(chartTitle(averages({})), "Lama jalan per kota");
    assert.equal(chartTitle(statusPie), "Jumlah kiriman per status");
    assert.equal(chartTitle(averages({ title: "Kiriman per kota", unit: "kiriman" })), "Kiriman per kota");
  });
});

describe("shares", () => {
  it("rounds to whole percents that still add up to 100", () => {
    assert.deepEqual(shares([79, 2, 3]), [94, 2, 4]);
    assert.deepEqual(shares([1, 1, 1]), [34, 33, 33]);
  });

  it("is all zero for nothing", () => {
    assert.deepEqual(shares([0, 0]), [0, 0]);
  });
});

describe("pieSlices", () => {
  it("starts at twelve o'clock and goes clockwise, one slice per non-zero value", () => {
    const slices = pieSlices([1, 0, 1], 50);

    assert.deepEqual(
      slices.map((slice) => slice.index),
      [0, 2],
    );
    assert.equal(slices[0].path, "M 50 50 L 50 0 A 50 50 0 0 1 50 100 Z");
    assert.equal(slices[1].path, "M 50 50 L 50 100 A 50 50 0 0 1 50 0 Z");
  });

  it("uses the long way round for a slice over half the pie", () => {
    const [big] = pieSlices([3, 1], 50);

    assert.equal(big.path, "M 50 50 L 50 0 A 50 50 0 1 1 0 50 Z");
  });

  it("draws a lone value as a full circle, which an arc cannot", () => {
    assert.deepEqual(pieSlices([0, 5, 0], 50), [{ index: 1, path: null }]);
  });

  it("draws nothing when every value is zero", () => {
    assert.deepEqual(pieSlices([0, 0], 50), []);
  });
});

describe("barRows", () => {
  it("scales every bar to the longest one and leaves zero parts out", () => {
    const rows = barRows(perDriver);

    assert.deepEqual(rows[0], {
      category: "Budi (S-1)",
      total: 14,
      segments: [{ series: 0, name: "Sampai", value: 14, percent: 100 }],
    });
    assert.deepEqual(
      rows[1].segments.map((segment) => [segment.name, segment.value, Math.round(segment.percent)]),
      [
        ["Sampai", 11, 79],
        ["Hilang", 2, 14],
        ["Kembali", 1, 7],
      ],
    );
  });

  it("keeps an all-zero row with no segments", () => {
    const rows = barRows({ ...perDriver, series: [{ name: "Sampai", values: [0, 0], color: 1 }] });

    assert.deepEqual(
      rows.map((row) => [row.total, row.segments.length]),
      [
        [0, 0],
        [0, 0],
      ],
    );
  });
});

describe("describeChart", () => {
  it("reads a pie out with every slice's count and share", () => {
    assert.equal(describeChart(statusPie), "Diagram lingkaran, Jumlah kiriman per status: Sampai 79 (94%), Hilang 2 (2%), Kembali 3 (4%).");
  });

  it("reads a bar chart out with each bar's total", () => {
    assert.equal(
      describeChart(perDriver),
      "Diagram batang, Jumlah kiriman per sopir dan status: Budi (S-1) 14, Siti (S-2) 14. Rinciannya ada di tabel angka.",
    );
  });

  it("says the unit and writes the values as on screen", () => {
    assert.equal(
      describeChart(averages({ unit: "menit" })),
      "Diagram batang, Lama jalan per kota (menit): Bekasi 478, Bogor 1.320. Rinciannya ada di tabel angka.",
    );
  });
});

describe("groupLabel", () => {
  it("names the first table column after what the chart is split by", () => {
    assert.equal(groupLabel(perDriver), "Sopir"); // the parts of its bars have columns of their own
    assert.equal(groupLabel({ ...statusPie, title: "Jumlah kiriman per tanggal" }), "Tanggal");
  });

  it("falls back to a generic name for a title without 'per'", () => {
    assert.equal(groupLabel({ ...statusPie, title: "Kiriman" }), "Kategori");
  });
});
