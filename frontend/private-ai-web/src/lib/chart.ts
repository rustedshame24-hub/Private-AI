import type { ChartDto } from "./api-types.ts";

// Drawing logic for the charts under a reply, kept free of React so it can be tested. The numbers, their unit and which color
// stands for what always come from the API; nothing here computes data, only shapes and shares.

const whole = new Intl.NumberFormat("id-ID", { maximumFractionDigits: 0 });

/**
 * The colors a chart can have: the first six categorical ones of the validated palette (globals.css), in its fixed order. That
 * order keeps neighbours apart, also for color blindness, and the sixth (green) next to the first (blue) where a pie closes.
 */
export const ColorCount = 6;

/** CSS color of a place in the palette, from 1; gray for what has none: never a cycled or generated hue. */
export function chartColor(place: number | null): string {
  return hasColor(place) ? `var(--chart-${place})` : "var(--chart-other)";
}

/** Whether a place the API gave is one this palette has. */
export function hasColor(place: number | null): place is number {
  return place !== null && place >= 1 && place <= ColorCount;
}

const Percent = "%";
const And = " dan ";
const MinutesPerHour = 60;

/** A value as it is written: "1.320", "94%", or "07:58" for a time of day, the way the replies write it. */
export function formatValue(chart: ChartDto, value: number): string {
  if (chart.isTimeOfDay) {
    return [Math.floor(value / MinutesPerHour), value % MinutesPerHour].map((part) => String(part).padStart(2, "0")).join(":");
  }
  return chart.unit === Percent ? `${whole.format(value)}${Percent}` : whole.format(value);
}

/** The title with what the numbers are, unless it or the numbers say that already: "Lama jalan per kota (menit)". */
export function chartTitle(chart: ChartDto): string {
  const said = chart.unit === null || chart.unit === Percent || chart.title.toLowerCase().includes(chart.unit.toLowerCase());
  return said ? chart.title : `${chart.title} (${chart.unit})`;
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

/** The place of a bar part's color: stacked parts follow their series, and bars of one series each their own category. */
export function barColor(chart: ChartDto, segment: BarSegment, row: number): number | null {
  return chart.series.length > 1 ? chart.series[segment.series].color : chart.categoryColors[row];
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
    const slices = chart.categories.map((category, index) => `${category} ${formatValue(chart, values[index])} (${percents[index]}%)`);
    return `Diagram lingkaran, ${chartTitle(chart)}: ${slices.join(", ")}.`;
  }

  const bars = barRows(chart).map((row) => `${row.category} ${formatValue(chart, row.total)}`);
  return `Diagram batang, ${chartTitle(chart)}: ${bars.join(", ")}. Rinciannya ada di tabel angka.`;
}

/**
 * Header of the table's first column: what the chart is split by, from "Jumlah kiriman per kota" to "Kota". Of two, the second is
 * the parts of the bars, which have columns of their own.
 */
export function groupLabel(chart: ChartDto): string {
  const split = / per (.+)$/.exec(chart.title)?.[1];
  if (!split) {
    return "Kategori";
  }
  const first = chart.series.length > 1 && split.includes(And) ? split.slice(0, split.lastIndexOf(And)) : split;
  return first[0].toUpperCase() + first.slice(1);
}

function round(value: number): number {
  // Two decimals are plenty for a 100px drawing, and keep the paths stable; "+ 0" turns -0 into 0.
  return Math.round(value * 100) / 100 + 0;
}
