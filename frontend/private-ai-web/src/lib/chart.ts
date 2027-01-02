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

export interface GroupedBarValue {
  /** Position of the series, for its color. */
  series: number;
  name: string;
  value: number;
  /** Width as a percent of the longest bar, so every bar shares one scale. */
  percent: number;
}

export interface BarGroup {
  category: string;
  /** One per series, also at zero: a bar that is not there would look forgotten. */
  bars: GroupedBarValue[];
}

/** A group per category with its bars side by side, scaled to the longest one. */
export function barGroups(chart: ChartDto): BarGroup[] {
  const longest = Math.max(1, ...chart.series.flatMap((series) => series.values));
  return chart.categories.map((category, row) => ({
    category,
    bars: chart.series.map((series, index) => ({
      series: index,
      name: series.name,
      value: series.values[row],
      percent: (series.values[row] * 100) / longest,
    })),
  }));
}

const RoundSteps = [1, 2, 2.5, 5, 10];
const MinuteSteps = [5, 10, 15, 30, 60, 120, 240];
const MostSteps = 4;

/** Round numbers for the axis of a line chart, from below the lowest value to above the highest. */
export function valueTicks(chart: ChartDto): number[] {
  const values = chart.series.flatMap((series) => series.values);
  const highest = Math.max(...values);
  // Counted from zero, so twice as much is twice as high. Not for a time of day: nobody compares it with midnight.
  const lowest = chart.isTimeOfDay ? Math.min(...values) : 0;
  const step = chart.isTimeOfDay ? minuteStep(lowest, highest) : roundStep(highest);
  const first = Math.floor(lowest / step) * step;
  const count = Math.max(1, Math.ceil((highest - first) / step));
  return Array.from({ length: count + 1 }, (_, index) => first + index * step);
}

function roundStep(highest: number): number {
  const size = 10 ** Math.floor(Math.log10(Math.max(1, highest / MostSteps)));
  const steps = RoundSteps.map((step) => step * size).filter(Number.isInteger);
  return steps.find((step) => step * MostSteps >= highest) ?? steps[steps.length - 1];
}

function minuteStep(lowest: number, highest: number): number {
  const fits = (step: number) => Math.ceil(highest / step) - Math.floor(lowest / step) <= MostSteps;
  return MinuteSteps.find(fits) ?? MinuteSteps[MinuteSteps.length - 1];
}

const dayMonth = new Intl.DateTimeFormat("id-ID", { day: "numeric", month: "short", timeZone: "UTC" });
const monthYear = new Intl.DateTimeFormat("id-ID", { month: "short", year: "numeric", timeZone: "UTC" });

/** A point in time short enough for an axis: "1 Des", "7–13 Des", "Des 2026"; anything else as it is. */
export function axisLabel(category: string): string {
  const [, from, to] = /^(\d{4}-\d{2}-\d{2})(?:\D+(\d{4}-\d{2}-\d{2}))?$/.exec(category) ?? [];
  if (from) {
    const [first, last] = [new Date(from), new Date(to ?? from)];
    if (from === (to ?? from)) {
      return dayMonth.format(first);
    }
    return first.getUTCMonth() === last.getUTCMonth()
      ? `${first.getUTCDate()}–${dayMonth.format(last)}`
      : `${dayMonth.format(first)} – ${dayMonth.format(last)}`;
  }
  return /^\d{4}-\d{2}$/.test(category) ? monthYear.format(new Date(`${category}-01`)) : category;
}

export interface LinePoint {
  x: number;
  y: number;
}

export interface LineDrawing {
  /** Where the lines are, inside the room for the axes. */
  plot: { left: number; right: number; top: number; bottom: number };
  ticks: { y: number; text: string }[];
  /** The points that are named below the plot: as many as there is room for. */
  labels: { x: number; text: string; anchor: "start" | "middle" | "end" }[];
  lines: { name: string; color: number | null; path: string; points: LinePoint[] }[];
}

const AxisCharacter = 6.5; // width of a character at the size of the axis
const AxisGap = 8;
const LabelGap = 14;
const PlotTop = 18;
const PlotRight = 16;
const PlotBottom = 24;

/** Where everything of a line chart is in a drawing of this size. */
export function lineDrawing(chart: ChartDto, size: { width: number; height: number }): LineDrawing {
  const values = valueTicks(chart);
  const texts = values.map((value) => formatValue(chart, value));
  const plot = {
    left: Math.ceil(Math.max(...texts.map((text) => text.length)) * AxisCharacter) + AxisGap,
    right: size.width - PlotRight,
    top: PlotTop,
    bottom: size.height - PlotBottom,
  };
  const last = chart.categories.length - 1;
  const xOf = (index: number) => round(plot.left + ((plot.right - plot.left) * index) / Math.max(1, last));
  const [lowest, highest] = [values[0], values[values.length - 1]];
  const yOf = (value: number) => round(plot.bottom - ((plot.bottom - plot.top) * (value - lowest)) / (highest - lowest));

  return {
    plot,
    ticks: values.map((value, index) => ({ y: yOf(value), text: texts[index] })),
    labels: namedPoints(chart.categories.map(axisLabel), xOf),
    lines: chart.series.map((series) => {
      const points = series.values.map((value, index) => ({ x: xOf(index), y: yOf(value) }));
      return { name: series.name, color: series.color, path: `M ${points.map((point) => `${point.x} ${point.y}`).join(" L ")}`, points };
    }),
  };
}

/** The first and the last point, and those in between that stand clear of each other. */
function namedPoints(texts: string[], xOf: (index: number) => number): LineDrawing["labels"] {
  const last = texts.length - 1;
  const needed = Math.max(...texts.map((text) => text.length)) * AxisCharacter + LabelGap;
  const apart = last === 0 ? 0 : (xOf(last) - xOf(0)) / last;
  const every = Math.max(1, Math.ceil(needed / Math.max(apart, 1)));
  return texts
    .map((text, index) => ({ text, index }))
    // The one before the last has to leave room for it, as both the ends are written inwards.
    .filter(({ index }) => index === last || (index % every === 0 && last - index >= every))
    .map(({ text, index }) => ({ x: xOf(index), text, anchor: index === 0 ? "start" : index === last ? "end" : "middle" }));
}

/** The point a pointer at x is about: it never has to hit a line. */
export function nearestPoint(points: LinePoint[], x: number): number {
  return points.reduce((nearest, point, index) => (Math.abs(point.x - x) < Math.abs(points[nearest].x - x) ? index : nearest), 0);
}

const drawn: Record<ChartDto["kind"], true> = { pie: true, bar: true, line: true, groupedBar: true };

/** Whether this page can draw the kind. The API may have one that is newer than the page: its numbers are shown instead. */
export function isDrawn(kind: string): kind is ChartDto["kind"] {
  return Object.hasOwn(drawn, kind);
}

/** The chart in one sentence, for screen readers: a pie with every slice, bars with their values, a line with where it goes. */
export function describeChart(chart: ChartDto): string {
  if (chart.kind === "pie") {
    const values = chart.series[0].values;
    const percents = shares(values);
    const slices = chart.categories.map((category, index) => `${category} ${formatValue(chart, values[index])} (${percents[index]}%)`);
    return `Diagram lingkaran, ${chartTitle(chart)}: ${slices.join(", ")}.`;
  }

  if (chart.kind === "line") {
    const lines = chart.series.map(({ name, values }) => {
      const highest = Math.max(...values);
      const [first, last, top] = [values[0], values[values.length - 1], highest].map((value) => formatValue(chart, value));
      return `${name} dari ${first} ke ${last}, tertinggi ${top} di ${chart.categories[values.indexOf(highest)]}`;
    });
    const period = `${chart.categories[0]} sampai ${chart.categories[chart.categories.length - 1]}`;
    return `Diagram garis, ${chartTitle(chart)}, ${period}: ${lines.join("; ")}. Rinciannya ada di tabel angka.`;
  }

  if (chart.kind === "groupedBar") {
    const groups = barGroups(chart).map(
      (group) => `${group.category} ${group.bars.map((bar) => `${bar.name} ${formatValue(chart, bar.value)}`).join(", ")}`,
    );
    return `Diagram batang berdampingan, ${chartTitle(chart)}: ${groups.join("; ")}.`;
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
