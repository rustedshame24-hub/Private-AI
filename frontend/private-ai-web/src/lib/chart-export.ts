import type { ChartDto, ToolCallDto } from "./api-types.ts";
import { barColor, barGroups, barRows, chartTitle, formatValue, groupLabel, hasColor, lineDrawing, pieSlices, shares } from "./chart.ts";

// Files the user downloads from a chart: its numbers as CSV and a picture of it as a standalone SVG (turned into a
// PNG by the browser, see download.ts). Pure functions, so they are tested without a browser.

// ";" because Excel set to Indonesian uses the decimal comma, and then reads "," as part of a number.
const Separator = ";";
const LineEnd = "\r\n";

// A cell starting with one of these is run as a formula by Excel (OWASP "CSV injection"). Names come from a connected
// system, so they are not trusted: such a cell is prefixed with ' to keep it plain text.
const FormulaStart = /^[=+\-@\t\r]/;
const NeedsQuotes = /[";\r\n]/;

/** The chart's numbers as CSV, the same table as "Lihat angka": a row per slice or bar. */
export function chartCsv(chart: ChartDto): string {
  const stacked = chart.series.length > 1;
  const percents = chart.kind === "pie" ? shares(chart.series[0].values) : null;
  // Bare numbers, so Excel can count with them: what they are is said over them.
  const unit = stacked || chart.unit === null || percents ? "" : ` (${chart.unit})`;
  const number = (value: number) => (chart.isTimeOfDay ? formatValue(chart, value) : String(value));
  const header = [groupLabel(chart), ...chart.series.map((series) => `${series.name}${unit}`), ...(stacked ? ["Total"] : []), ...(percents ? ["Persen (%)"] : [])];
  const rows = chart.categories.map((category, row) => [
    category,
    ...chart.series.map((series) => number(series.values[row])),
    ...(stacked ? [String(chart.series.reduce((sum, series) => sum + series.values[row], 0))] : []),
    ...(percents ? [String(percents[row])] : []),
  ]);
  return [header, ...rows].map((fields) => fields.map(csvField).join(Separator) + LineEnd).join("");
}

function csvField(value: string): string {
  const plain = FormulaStart.test(value) ? `'${value}` : value;
  return NeedsQuotes.test(plain) ? `"${plain.replaceAll('"', '""')}"` : plain;
}

/** e.g. "grafik-jumlah-kiriman-per-status-2026-12-01-sd-2026-12-31.png": the chart and the days it is about. */
export function chartFileName(chart: ChartDto, call: ToolCallDto, extension: "png" | "csv"): string {
  const slug = chart.title
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-|-$/g, "");
  const days = [...new Set([call.from, call.to].filter((day) => day !== null))];
  return `${["grafik", slug, days.join("-sd-")].filter(Boolean).join("-")}.${extension}`;
}

/** Concrete colors for a file, which cannot read the page's CSS variables. */
export interface ExportPalette {
  background: string;
  ink: string;
  muted: string;
  /** The palette's colors by their place, from 1, as in chart.ts. */
  series: readonly [string, string, string, string, string, string];
  other: string;
}

/**
 * Always light on white: a downloaded chart is pasted into documents and printed, whatever the app's theme. The
 * slots are the dataviz palette's first six, which it validates on white; the inks are the app's light ones.
 */
export const LightExportPalette: ExportPalette = {
  background: "#ffffff",
  ink: "#1e2925",
  muted: "#56655e",
  series: ["#257de0", "#f47230", "#00b894", "#f2a600", "#ee7fac", "#008a17"],
  other: "#9aa5a0",
};

const Width = 720;
const Padding = 24;
const TitleY = 40;
const SubtitleY = 64;
const PieRadius = 110;
const LegendRowHeight = 28;
const Swatch = 12;
const BarRowHeight = 28;
const BarHeight = 16;
const LabelWidth = 200;
const TotalWidth = 50;
const SegmentGap = 2;
const BarEndRadius = 4;
const MaxLabelLength = 28;
const FooterHeight = 40;

/** What a picture of a chart says besides the chart itself, as it is read away from the conversation. */
export interface ChartAbout {
  /** What was looked up, and for which days. */
  subtitle: string;
  /** The system the numbers come from; null when that is not known. */
  system: string | null;
}

/** The chart as a standalone SVG for the PNG download: title, period, the drawing and every number. */
export function chartSvg(chart: ChartDto, { subtitle, system }: ChartAbout, palette: ExportPalette): string {
  const top = subtitle ? SubtitleY + 24 : SubtitleY;
  const color = (place: number | null) => (hasColor(place) ? palette.series[place - 1] : palette.other);
  const body = bodies[chart.kind](chart, top, palette, color);
  const height = body.bottom + FooterHeight;

  return [
    `<svg xmlns="http://www.w3.org/2000/svg" width="${Width}" height="${height}" viewBox="0 0 ${Width} ${height}" font-family="Segoe UI, system-ui, sans-serif">`,
    `<rect width="100%" height="100%" fill="${palette.background}"/>`,
    text(Padding, TitleY, chartTitle(chart), { size: 18, weight: 600, fill: palette.ink }),
    subtitle ? text(Padding, SubtitleY, subtitle, { size: 13, fill: palette.muted }) : "",
    body.markup,
    text(Padding, height - 16, system === null ? "Diolah Private AI" : `Sumber: ${system}, diolah Private AI`, { size: 11, fill: palette.muted }),
    "</svg>",
  ].join("");
}

type ColorOf = (place: number | null) => string;
type Body = (chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf) => { markup: string; bottom: number };

const bodies: Record<ChartDto["kind"], Body> = { pie: pieBody, bar: barBody, line: lineBody, groupedBar: groupedBody };

function pieBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const values = chart.series[0].values;
  const percents = shares(values);
  // The 2px stroke in the background color is the gap between slices.
  const slices = pieSlices(values, PieRadius)
    .map(({ index, path }) => {
      const fill = color(chart.categoryColors[index]);
      return path === null
        ? `<circle cx="${PieRadius}" cy="${PieRadius}" r="${PieRadius}" fill="${fill}"/>`
        : `<path d="${path}" fill="${fill}" stroke="${palette.background}" stroke-width="2" stroke-linejoin="round"/>`;
    })
    .join("");
  const legendX = Padding + PieRadius * 2 + 40;
  const legend = chart.categories
    .map((category, index) => {
      const y = top + 30 + index * LegendRowHeight;
      return (
        `<rect x="${legendX}" y="${y - Swatch + 1}" width="${Swatch}" height="${Swatch}" rx="2" fill="${color(chart.categoryColors[index])}"/>` +
        text(legendX + Swatch + 8, y, `${category} ${formatValue(chart, values[index])} (${percents[index]}%)`, { size: 14, fill: palette.ink })
      );
    })
    .join("");
  return { markup: `<g transform="translate(${Padding} ${top})">${slices}</g>${legend}`, bottom: top + PieRadius * 2 + 24 };
}

function barBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const legend = seriesLegend(chart, top, palette, color);
  const rowsTop = legend ? top + 24 : top;
  const trackX = Padding + LabelWidth + 10;
  const trackWidth = Width - Padding - TotalWidth - trackX;
  const rows = barRows(chart)
    .map((row, rowIndex) => {
      const y = rowsTop + rowIndex * BarRowHeight;
      let segmentX = trackX;
      const segments = row.segments
        .map((segment, index) => {
          const width = (segment.percent / 100) * trackWidth;
          const drawn = Math.max(1, width - (index < row.segments.length - 1 ? SegmentGap : 0));
          const fill = color(barColor(chart, segment, rowIndex));
          const part =
            index === row.segments.length - 1
              ? `<path d="${roundedEnd(segmentX, y, drawn, BarHeight)}" fill="${fill}"/>`
              : `<rect x="${round(segmentX)}" y="${y}" width="${round(drawn)}" height="${BarHeight}" fill="${fill}"/>`;
          segmentX += width;
          return part;
        })
        .join("");
      return (
        text(Padding, y + BarHeight - 3, shorten(row.category), { size: 13, fill: palette.ink }) +
        segments +
        text(round(segmentX) + 8, y + BarHeight - 3, formatValue(chart, row.total), { size: 13, fill: palette.muted })
      );
    })
    .join("");
  return { markup: legend + rows, bottom: rowsTop + chart.categories.length * BarRowHeight };
}

/** The names of the series in a row, each with its color; none for a single series, which the title names. */
function seriesLegend(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): string {
  if (chart.series.length === 1) {
    return "";
  }

  let x = Padding;
  return chart.series
    .map((series) => {
      const entry =
        `<rect x="${x}" y="${top - Swatch + 1}" width="${Swatch}" height="${Swatch}" rx="2" fill="${color(series.color)}"/>` +
        text(x + Swatch + 6, top, series.name, { size: 13, fill: palette.ink });
      x += Swatch + 6 + series.name.length * 8 + 20;
      return entry;
    })
    .join("");
}

const GroupedBarHeight = 12;
const GroupGap = 14;

function groupedBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const legend = seriesLegend(chart, top, palette, color);
  const trackX = Padding + LabelWidth + 10;
  const trackWidth = Width - Padding - TotalWidth - trackX;
  let y = legend ? top + 24 : top;
  let markup = legend;
  for (const group of barGroups(chart)) {
    const height = group.bars.length * (GroupedBarHeight + SegmentGap) - SegmentGap;
    markup += text(Padding, y + height / 2 + 4, shorten(group.category), { size: 13, fill: palette.ink });
    for (const bar of group.bars) {
      const width = (bar.percent / 100) * trackWidth;
      markup +=
        (bar.value > 0 ? `<path d="${roundedEnd(trackX, y, Math.max(1, width), GroupedBarHeight)}" fill="${color(chart.series[bar.series].color)}"/>` : "") +
        text(round(trackX + width) + 8, y + GroupedBarHeight - 2, formatValue(chart, bar.value), { size: 12, fill: palette.muted });
      y += GroupedBarHeight + SegmentGap;
    }
    y += GroupGap;
  }
  return { markup, bottom: y };
}

const LineChartHeight = 280;
const PointRadius = 4;
const MostMarks = 40; // more would hide the line

function lineBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const legend = seriesLegend(chart, top, palette, color);
  const plotTop = legend ? top + 12 : top - 12;
  const { plot, ticks, labels, lines } = lineDrawing(chart, { width: Width - 2 * Padding, height: LineChartHeight });
  const axis = { size: 12, fill: palette.muted };
  const grid = ticks
    .map(
      (tick) =>
        `<line x1="${plot.left}" x2="${plot.right}" y1="${tick.y}" y2="${tick.y}" stroke="${palette.muted}" stroke-opacity="0.25"/>` +
        text(plot.left - 6, tick.y + 4, tick.text, { ...axis, anchor: "end" }),
    )
    .join("");
  const names = labels.map((label) => text(label.x, plot.bottom + 18, label.text, { ...axis, anchor: label.anchor })).join("");
  const drawn = lines
    .map(({ path, points, color: place }) => {
      const marks = points.length > MostMarks ? points.slice(-1) : points;
      return (
        `<path d="${path}" fill="none" stroke="${color(place)}" stroke-width="2" stroke-linejoin="round" stroke-linecap="round"/>` +
        marks
          .map((point) => `<circle cx="${point.x}" cy="${point.y}" r="${PointRadius}" fill="${color(place)}" stroke="${palette.background}" stroke-width="2"/>`)
          .join("")
      );
    })
    .join("");
  return { markup: `${legend}<g transform="translate(${Padding} ${plotTop})">${grid}${names}${drawn}</g>`, bottom: plotTop + LineChartHeight };
}

/** The last part of a bar: rounded at the data end only, square where the bar starts, as on screen. */
function roundedEnd(x: number, y: number, width: number, height: number): string {
  const r = round(Math.min(BarEndRadius, width, height / 2));
  const left = round(x);
  const right = round(x + width);
  return `M${left} ${y} H${round(right - r)} A${r} ${r} 0 0 1 ${right} ${y + r} V${round(y + height - r)} A${r} ${r} 0 0 1 ${round(right - r)} ${y + height} H${left} Z`;
}

function text(x: number, y: number, content: string, style: { size: number; fill: string; weight?: number; anchor?: "start" | "middle" | "end" }): string {
  const weight = style.weight ? ` font-weight="${style.weight}"` : "";
  const anchor = style.anchor && style.anchor !== "start" ? ` text-anchor="${style.anchor}"` : "";
  return `<text x="${x}" y="${y}" font-size="${style.size}"${weight}${anchor} fill="${style.fill}">${escapeXml(content)}</text>`;
}

/** Names come from a connected system: escaped so they can neither break the file nor add markup to it. */
function escapeXml(value: string): string {
  return value.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;").replaceAll('"', "&quot;").replaceAll("'", "&apos;");
}

/** Long names are cut in the picture only; the CSV and the table keep them whole. */
function shorten(label: string): string {
  return label.length > MaxLabelLength ? `${label.slice(0, MaxLabelLength - 1)}…` : label;
}

function round(value: number): number {
  return Math.round(value * 10) / 10;
}
