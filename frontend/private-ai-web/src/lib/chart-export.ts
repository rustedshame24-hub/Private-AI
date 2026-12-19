import type { ChartDto, ToolCallDto } from "./api-types.ts";
import { barColorKey, barRows, chartSlot, groupLabel, pieSlices, shares } from "./chart.ts";

// Files the user downloads from a chart: its numbers as CSV and a picture of it as a standalone SVG (turned into a
// PNG by the browser, see download.ts). Pure functions, so they are tested without a browser.

// ";" because Excel set to Indonesian uses the decimal comma, and then reads "," as part of a number.
const Separator = ";";
const LineEnd = "\r\n";

// A cell starting with one of these is run as a formula by Excel (OWASP "CSV injection"). Names come from the HR
// system, so they are not trusted: such a cell is prefixed with ' to keep it plain text.
const FormulaStart = /^[=+\-@\t\r]/;
const NeedsQuotes = /[";\r\n]/;

/** The chart's numbers as CSV, the same table as "Lihat angka": a row per slice or bar. */
export function chartCsv(chart: ChartDto): string {
  const stacked = chart.series.length > 1;
  const percents = chart.kind === "pie" ? shares(chart.series[0].values) : null;
  const header = [groupLabel(chart), ...chart.series.map((series) => series.name), ...(stacked ? ["Total"] : []), ...(percents ? ["Persen (%)"] : [])];
  const rows = chart.categories.map((category, row) => [
    category,
    ...chart.series.map((series) => String(series.values[row])),
    ...(stacked ? [String(chart.series.reduce((sum, series) => sum + series.values[row], 0))] : []),
    ...(percents ? [String(percents[row])] : []),
  ]);
  return [header, ...rows].map((fields) => fields.map(csvField).join(Separator) + LineEnd).join("");
}

function csvField(value: string): string {
  const plain = FormulaStart.test(value) ? `'${value}` : value;
  return NeedsQuotes.test(plain) ? `"${plain.replaceAll('"', '""')}"` : plain;
}

const IsoDay = /^\d{4}-\d{2}-\d{2}$/;

/** e.g. "grafik-jumlah-hari-per-status-2026-12-01-sd-2026-12-31.png": the chart and the period the model asked for. */
export function chartFileName(chart: ChartDto, call: ToolCallDto, extension: "png" | "csv"): string {
  const slug = chart.title
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-|-$/g, "");
  const days = [...new Set([call.arguments.dari, call.arguments.sampai].map((day) => day?.trim()).filter((day) => day && IsoDay.test(day)))];
  return `${["grafik", slug, days.join("-sd-")].filter(Boolean).join("-")}.${extension}`;
}

/** Concrete colors for a file, which cannot read the page's CSS variables. */
export interface ExportPalette {
  background: string;
  ink: string;
  muted: string;
  /** The palette's slots 1–6 in order (Hadir, Sakit, Cuti are 1–3), as in chart.ts. */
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

/** The chart as a standalone SVG for the PNG download: title, period, the drawing and every number. */
export function chartSvg(chart: ChartDto, subtitle: string, palette: ExportPalette): string {
  const top = subtitle ? SubtitleY + 24 : SubtitleY;
  const color = (name: string, index: number) => {
    const slot = chartSlot(name, index);
    return slot === null ? palette.other : palette.series[slot - 1];
  };
  const body = chart.kind === "pie" ? pieBody(chart, top, palette, color) : barBody(chart, top, palette, color);
  const height = body.bottom + FooterHeight;

  return [
    `<svg xmlns="http://www.w3.org/2000/svg" width="${Width}" height="${height}" viewBox="0 0 ${Width} ${height}" font-family="Segoe UI, system-ui, sans-serif">`,
    `<rect width="100%" height="100%" fill="${palette.background}"/>`,
    text(Padding, TitleY, chart.title, { size: 18, weight: 600, fill: palette.ink }),
    subtitle ? text(Padding, SubtitleY, subtitle, { size: 13, fill: palette.muted }) : "",
    body.markup,
    text(Padding, height - 16, "Sumber: sistem HR, diolah Private AI", { size: 11, fill: palette.muted }),
    "</svg>",
  ].join("");
}

type ColorOf = (name: string, index: number) => string;

function pieBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const values = chart.series[0].values;
  const percents = shares(values);
  // The 2px stroke in the background color is the gap between slices.
  const slices = pieSlices(values, PieRadius)
    .map(({ index, path }) => {
      const fill = color(chart.categories[index], index);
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
        `<rect x="${legendX}" y="${y - Swatch + 1}" width="${Swatch}" height="${Swatch}" rx="2" fill="${color(category, index)}"/>` +
        text(legendX + Swatch + 8, y, `${category} ${values[index]} (${percents[index]}%)`, { size: 14, fill: palette.ink })
      );
    })
    .join("");
  return { markup: `<g transform="translate(${Padding} ${top})">${slices}</g>${legend}`, bottom: top + PieRadius * 2 + 24 };
}

function barBody(chart: ChartDto, top: number, palette: ExportPalette, color: ColorOf): { markup: string; bottom: number } {
  const stacked = chart.series.length > 1;
  let legend = "";
  let x = Padding;
  if (stacked) {
    for (const [index, series] of chart.series.entries()) {
      legend +=
        `<rect x="${x}" y="${top - Swatch + 1}" width="${Swatch}" height="${Swatch}" rx="2" fill="${color(series.name, index)}"/>` +
        text(x + Swatch + 6, top, series.name, { size: 13, fill: palette.ink });
      x += Swatch + 6 + series.name.length * 8 + 20;
    }
  }

  const rowsTop = stacked ? top + 24 : top;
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
          const key = barColorKey(chart, segment, rowIndex);
          const fill = color(key.name, key.index);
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
        text(round(segmentX) + 8, y + BarHeight - 3, String(row.total), { size: 13, fill: palette.muted })
      );
    })
    .join("");
  return { markup: legend + rows, bottom: rowsTop + chart.categories.length * BarRowHeight };
}

/** The last part of a bar: rounded at the data end only, square where the bar starts, as on screen. */
function roundedEnd(x: number, y: number, width: number, height: number): string {
  const r = round(Math.min(BarEndRadius, width, height / 2));
  const left = round(x);
  const right = round(x + width);
  return `M${left} ${y} H${round(right - r)} A${r} ${r} 0 0 1 ${right} ${y + r} V${round(y + height - r)} A${r} ${r} 0 0 1 ${round(right - r)} ${y + height} H${left} Z`;
}

function text(x: number, y: number, content: string, style: { size: number; fill: string; weight?: number }): string {
  const weight = style.weight ? ` font-weight="${style.weight}"` : "";
  return `<text x="${x}" y="${y}" font-size="${style.size}"${weight} fill="${style.fill}">${escapeXml(content)}</text>`;
}

/** Names come from the HR system: escaped so they can neither break the file nor add markup to it. */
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
