import { describe, it } from "node:test";
import assert from "node:assert/strict";
import {
  axisLabel,
  barColor,
  barGroups,
  barRows,
  chartColor,
  chartTitle,
  describeChart,
  formatValue,
  groupLabel,
  isDrawn,
  lineDrawing,
  nearestPoint,
  pieSlices,
  shares,
  valueTicks,
} from "./chart.ts";
import type { ChartDto } from "./api-types.ts";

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

const perDay = (chart: Partial<ChartDto>): ChartDto => ({
  ...plain,
  kind: "line",
  title: "Jumlah kiriman per tanggal",
  categories: ["2026-12-01", "2026-12-02", "2026-12-03"],
  series: [{ name: "Kiriman", values: [3, 0, 12], color: 1 }],
  categoryColors: [1, 2, 3],
  unit: "kiriman",
  ...chart,
});

describe("barGroups", () => {
  it("scales every bar to the longest single one, and keeps a zero so that no bar seems forgotten", () => {
    const groups = barGroups({ ...perDriver, kind: "groupedBar" });

    assert.deepEqual(
      groups.map((group) => [group.category, group.bars.map((bar) => [bar.name, bar.value, Math.round(bar.percent)])]),
      [
        ["Budi (S-1)", [["Sampai", 14, 100], ["Hilang", 0, 0], ["Kembali", 0, 0]]],
        ["Siti (S-2)", [["Sampai", 11, 79], ["Hilang", 2, 14], ["Kembali", 1, 7]]],
      ],
    );
  });
});

describe("valueTicks", () => {
  const ticks = (values: number[], chart: Partial<ChartDto> = {}) => valueTicks(perDay({ series: [{ name: "Kiriman", values, color: 1 }], ...chart }));

  it("starts at zero and goes up in round whole steps, past the highest value", () => {
    assert.deepEqual(ticks([3, 0, 12]), [0, 5, 10, 15]);
    assert.deepEqual(ticks([1320, 400, 90]), [0, 500, 1000, 1500]);
    assert.deepEqual(ticks([1, 2, 1]), [0, 1, 2]);
    assert.deepEqual(ticks([0, 0, 0]), [0, 1]);
    assert.deepEqual(ticks([100, 33, 50], { unit: "%" }), [0, 25, 50, 75, 100]);
  });

  it("starts near the lowest time of day, as midnight says nothing about when people come in", () => {
    assert.deepEqual(ticks([473, 478, 491], { isTimeOfDay: true }), [470, 480, 490, 500]);
    assert.deepEqual(ticks([480, 480, 480], { isTimeOfDay: true }), [480, 485]);
  });
});

describe("axisLabel", () => {
  it("writes a day, a week and a month short, and anything else as it is", () => {
    assert.equal(axisLabel("2026-12-01"), "1 Des");
    assert.equal(axisLabel("2026-12-07 s/d 2026-12-13"), "7–13 Des");
    assert.equal(axisLabel("2026-11-30 s/d 2026-12-06"), "30 Nov – 6 Des");
    assert.equal(axisLabel("2026-12"), "Des 2026");
    assert.equal(axisLabel("2026"), "2026");
    assert.equal(axisLabel("Senin"), "Senin");
  });
});

describe("lineDrawing", () => {
  const size = { width: 400, height: 200 };

  it("spreads the points evenly and puts higher values higher", () => {
    const { lines, plot } = lineDrawing(perDay({}), size);
    const [line] = lines;

    assert.deepEqual(line.points.map((point) => point.x), [plot.left, (plot.left + plot.right) / 2, plot.right]);
    assert.equal(line.points[1].y, plot.bottom);
    assert.ok(line.points[2].y < line.points[0].y && line.points[2].y > plot.top);
    assert.match(line.path, /^M [\d.]+ [\d.]+ L [\d.]+ [\d.]+ L [\d.]+ [\d.]+$/);
  });

  it("draws a line per series in the color the API gave it", () => {
    const { lines } = lineDrawing(
      perDay({
        series: [
          { name: "Sampai", values: [3, 2, 4], color: 1 },
          { name: "Hilang", values: [0, 1, 0], color: 2 },
        ],
      }),
      size,
    );

    assert.deepEqual(lines.map((line) => [line.name, line.color]), [["Sampai", 1], ["Hilang", 2]]);
  });

  it("names as many points as there is room for, always the first and the last", () => {
    const days = Array.from({ length: 31 }, (_, index) => `2026-12-${String(index + 1).padStart(2, "0")}`);
    const { labels } = lineDrawing(perDay({ categories: days, series: [{ name: "Kiriman", values: days.map(() => 1), color: 1 }] }), size);

    assert.equal(labels[0].text, "1 Des");
    assert.equal(labels.at(-1)!.text, "31 Des");
    assert.ok(labels.length >= 4 && labels.length <= 8, `${labels.length} labels`);
    const gaps = labels.slice(1).map((label, index) => label.x - labels[index].x);
    assert.ok(Math.min(...gaps) >= 45, `closest ${Math.min(...gaps)}`);
  });

  it("finds the point nearest to the pointer", () => {
    const { plot, lines } = lineDrawing(perDay({}), size);

    assert.equal(nearestPoint(lines[0].points, plot.left - 50), 0);
    assert.equal(nearestPoint(lines[0].points, lines[0].points[1].x + 10), 1);
    assert.equal(nearestPoint(lines[0].points, 9999), 2);
  });
});

describe("isDrawn", () => {
  it("is so for the kinds this page knows; any other is shown as its numbers", () => {
    assert.deepEqual(["pie", "bar", "line", "groupedBar"].map(isDrawn), [true, true, true, true]);
    assert.deepEqual(["heatmap", "constructor", ""].map(isDrawn), [false, false, false]);
  });
});

describe("describeChart", () => {
  it("reads a line out with where each series starts, ends and is highest", () => {
    assert.equal(
      describeChart(perDay({})),
      "Diagram garis, Jumlah kiriman per tanggal, 2026-12-01 sampai 2026-12-03: Kiriman dari 3 ke 12, tertinggi 12 di 2026-12-03. Rinciannya ada di tabel angka.",
    );
  });

  it("reads bars side by side out one by one", () => {
    assert.equal(
      describeChart({ ...perDriver, kind: "groupedBar" }),
      "Diagram batang berdampingan, Jumlah kiriman per sopir dan status: " +
        "Budi (S-1) Sampai 14, Hilang 0, Kembali 0; Siti (S-2) Sampai 11, Hilang 2, Kembali 1.",
    );
  });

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
