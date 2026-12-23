import type { ChartDto } from "./api-types.ts";

// Drawing logic for the charts under attendance answers, kept free of React so it can be tested.
// The numbers always come from the API; nothing here computes data, only shapes and shares.

const whole = new Intl.NumberFormat("id-ID", { maximumFractionDigits: 0 });

// Color follows the entity, never its position: Hadir is always slot 1, also in a chart that lists it last.
// The slots are the first six categorical colors of the validated palette (globals.css), in its fixed order: that
// order keeps neighbours apart, also for color blindness, and the sixth (green) next to the first (blue) where a
// pie closes. Past the sixth comes gray, which only passes next to the sixth and the first: a pie with more
// departments folds the rest into one last "Lainnya" slice (QueryResultChart.cs).
const statusSlots: Record<string, number> = { Hadir: 1, Sakit: 2, Cuti: 3 };
export const SlotCount = 6;

/** Palette slot (1–6) of a status, slice or series, or null past the sixth: never a cycled or generated hue. */
export function chartSlot(name: string, index: number): number | null {
  // Own keys only: statusSlots["constructor"] is Object's constructor, not a slot.
  return (isStatus(name) ? statusSlots[name] : null) ?? (index < SlotCount ? index + 1 : null);
}

function isStatus(name: string): boolean {
  return Object.hasOwn(statusSlots, name);
}

/** CSS color of a status, slice or series; other names take the slots in order. */
export function chartColor(name: string, index: number): string {
  const slot = chartSlot(name, index);
  return slot === null ? "var(--chart-other)" : `var(--chart-${slot})`;
}

/** Whole percents of the total that add up to exactly 100 (largest remainder); all zero when the total is 0. */
export function shares(values: number[]): number[] {
  const total = values.reduce((sum, value) => sum + value, 0);
  if (total === 0) {
    return values.map(() => 0);
  }

  const exact = values.map((value) => (value * 100) / total);
  const rounded = exact.map(Math.floor);
  const missing = 100 - rounded.reduce((sum, value) => sum + value, 0);
  const byRemainder = exact
    .map((value, index) => ({ index, remainder: value - Math.floor(value) }))
    .sort((a, b) => b.remainder - a.remainder || a.index - b.index);
  for (const { index } of byRemainder.slice(0, missing)) {
    rounded[index] += 1;
  }
  return rounded;
}

export interface PieSlice {
  /** Position of the value (and so of its category and color). */
  index: number;
  /** SVG path in a square of 2 × radius; null for a lone value, drawn as a full circle (an arc cannot close on itself). */
  path: string | null;
}

/** One slice per non-zero value, from twelve o'clock clockwise. */
export function pieSlices(values: number[], radius: number): PieSlice[] {
  const total = values.reduce((sum, value) => sum + value, 0);
  const drawn = values.map((value, index) => ({ value, index })).filter((slice) => slice.value > 0);
  if (drawn.length === 1) {
    return [{ index: drawn[0].index, path: null }];
  }

  const point = (fraction: number) => {
    const angle = fraction * 2 * Math.PI;
    return `${round(radius + radius * Math.sin(angle))} ${round(radius - radius * Math.cos(angle))}`;
  };

  let start = 0;
  return drawn.map(({ value, index }) => {
    const end = start + value / total;
    const largeArc = end - start > 0.5 ? 1 : 0;
    const path = `M ${radius} ${radius} L ${point(start)} A ${radius} ${radius} 0 ${largeArc} 1 ${point(end)} Z`;
    start = end;
    return { index, path };
  });
}

export interface BarSegment {
  /** Position of the series, for its color. */
  series: number;
  name: string;
  value: number;
  /** Width as a percent of the longest bar, so every bar shares one scale. */
  percent: number;
}

export interface BarRow {
  category: string;
  total: number;
  /** The non-zero parts, in series order. */
  segments: BarSegment[];
}

/**
 * The name and position a bar part takes its color from (see chartColor). Stacked parts and bars of one status
 * ("Jumlah hari sakit per karyawan") follow their series, so a status keeps its color; otherwise each bar follows
 * its own category (days per status).
 */
export function barColorKey(chart: ChartDto, segment: BarSegment, row: number): { name: string; index: number } {
  return chart.series.length > 1 || isStatus(segment.name)
    ? { name: segment.name, index: segment.series }
    : { name: chart.categories[row], index: row };
}

/** A row per category: its total and its stacked parts, scaled to the longest bar. */
export function barRows(chart: ChartDto): BarRow[] {
  const totals = chart.categories.map((_, row) => chart.series.reduce((sum, series) => sum + series.values[row], 0));
  const longest = Math.max(1, ...totals);
  return chart.categories.map((category, row) => ({
    category,
    total: totals[row],
    segments: chart.series
      .map((series, index) => ({ series: index, name: series.name, value: series.values[row], percent: (series.values[row] * 100) / longest }))
      .filter((segment) => segment.value > 0),
  }));
}

/** The chart in one sentence, for screen readers: a pie with every slice, a bar chart with each total. */
export function describeChart(chart: ChartDto): string {
  if (chart.kind === "pie") {
    const values = chart.series[0].values;
    const percents = shares(values);
    const slices = chart.categories.map((category, index) => `${category} ${whole.format(values[index])} (${percents[index]}%)`);
    return `Diagram lingkaran, ${chart.title}: ${slices.join(", ")}.`;
  }

  const bars = barRows(chart).map((row) => `${row.category} ${whole.format(row.total)}`);
  return `Diagram batang, ${chart.title}: ${bars.join(", ")}. Rinciannya ada di tabel angka.`;
}

/** Header of the table's first column: what the chart is split by ("Jumlah hari per karyawan" -> "Karyawan"). */
export function groupLabel(chart: ChartDto): string {
  const split = / per (.+)$/.exec(chart.title)?.[1];
  return split ? split[0].toUpperCase() + split.slice(1) : "Kategori";
}

function round(value: number): number {
  // Two decimals are plenty for a 100px drawing, and keep the paths stable; "+ 0" turns -0 into 0.
  return Math.round(value * 100) / 100 + 0;
}
