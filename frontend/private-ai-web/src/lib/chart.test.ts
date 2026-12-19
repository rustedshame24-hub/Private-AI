import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { barColorKey, barRows, chartColor, describeChart, groupLabel, pieSlices, shares } from "./chart.ts";
import type { ChartDto } from "./api-types.ts";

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
    { name: "Hadir", values: [14, 11] },
    { name: "Sakit", values: [0, 2] },
    { name: "Cuti", values: [0, 1] },
  ],
};

describe("chartColor", () => {
  it("gives each attendance status the same color in every chart, whatever its position", () => {
    assert.equal(chartColor("Hadir", 2), "var(--chart-1)");
    assert.equal(chartColor("Sakit", 0), "var(--chart-2)");
    assert.equal(chartColor("Cuti", 1), "var(--chart-3)");
  });

  it("colors other names, such as departments, by position in the palette's fixed order, and anything past the sixth gray instead of cycling", () => {
    assert.equal(chartColor("Gudang", 0), "var(--chart-1)");
    assert.equal(chartColor("Produksi", 3), "var(--chart-4)");
    assert.equal(chartColor("Quality Control", 5), "var(--chart-6)");
    assert.equal(chartColor("Lainnya (2 departemen)", 6), "var(--chart-other)");
  });

  it("does not take names built into every JavaScript object, such as 'constructor', for a status", () => {
    assert.equal(chartColor("constructor", 0), "var(--chart-1)");
    assert.equal(chartColor("toString", 6), "var(--chart-other)");
  });
});

describe("barColorKey", () => {
  const colorOf = (chart: ChartDto) =>
    barRows(chart).map((row, rowIndex) => row.segments.map((segment) => {
      const key = barColorKey(chart, segment, rowIndex);
      return chartColor(key.name, key.index);
    }));

  it("colors stacked bars by their series, so each status keeps its color", () => {
    assert.deepEqual(colorOf(perEmployee), [["var(--chart-1)"], ["var(--chart-1)", "var(--chart-2)", "var(--chart-3)"]]);
  });

  it("colors bars of one status in that status's color, however many bars there are", () => {
    const sickDays: ChartDto = {
      kind: "bar",
      title: "Jumlah hari sakit per karyawan",
      categories: ["A", "B", "C", "D", "E", "F", "G"],
      series: [{ name: "Sakit", values: [1, 1, 1, 1, 1, 1, 1] }],
    };

    assert.deepEqual(colorOf(sickDays), Array(7).fill(["var(--chart-2)"]));
  });

  it("colors days per status by each bar's status", () => {
    assert.deepEqual(colorOf({ ...statusPie, kind: "bar" }), [["var(--chart-1)"], ["var(--chart-2)"], ["var(--chart-3)"]]);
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
    const rows = barRows(perEmployee);

    assert.deepEqual(rows[0], {
      category: "Budi Santoso (K-001)",
      total: 14,
      segments: [{ series: 0, name: "Hadir", value: 14, percent: 100 }],
    });
    assert.deepEqual(
      rows[1].segments.map((segment) => [segment.name, segment.value, Math.round(segment.percent)]),
      [
        ["Hadir", 11, 79],
        ["Sakit", 2, 14],
        ["Cuti", 1, 7],
      ],
    );
  });

  it("keeps an all-zero row with no segments", () => {
    const rows = barRows({ ...perEmployee, series: [{ name: "Hadir", values: [0, 0] }] });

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
    assert.equal(describeChart(statusPie), "Diagram lingkaran, Jumlah hari per status: Hadir 79 (94%), Sakit 2 (2%), Cuti 3 (4%).");
  });

  it("reads a bar chart out with each bar's total", () => {
    assert.equal(
      describeChart(perEmployee),
      "Diagram batang, Jumlah hari per karyawan: Budi Santoso (K-001) 14, Siti Aminah (K-002) 14. Rinciannya ada di tabel angka.",
    );
  });
});

describe("groupLabel", () => {
  it("names the first table column after what the chart is split by", () => {
    assert.equal(groupLabel(perEmployee), "Karyawan");
    assert.equal(groupLabel({ ...statusPie, title: "Jumlah karyawan per tanggal" }), "Tanggal");
  });

  it("falls back to a generic name for a title without 'per'", () => {
    assert.equal(groupLabel({ ...statusPie, title: "Absensi" }), "Kategori");
  });
});
