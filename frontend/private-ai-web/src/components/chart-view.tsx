import { useState, type ComponentType } from "react";
import type { ChartDto, ToolCallDto } from "@/lib/api-types";
import { barColor, barGroups, barRows, chartColor, chartTitle, describeChart, formatValue, groupLabel, isDrawn, pieSlices, shares } from "@/lib/chart";
import { chartCsv, chartFileName, chartSvg, LightExportPalette } from "@/lib/chart-export";
import { csvBlob, pngFromSvg, saveFile } from "@/lib/download";
import { LineChart } from "./line-chart";

const PieRadius = 64;
// Room kept at the end of every bar track for its total, so all bars share one scale.
const TotalWidth = "3rem";

interface ChartViewProps {
  chart: ChartDto;
  call: ToolCallDto;
  /** The system the numbers come from, for the picture; null when that is not known. */
  system: string | null;
}

/**
 * A chart of what the API counted, drawn under the lookups of a reply. The numbers are always readable
 * without the colors: in the legend (pie) or at each bar's end, and in the "Lihat angka" table.
 */
export function ChartView({ chart, call, system }: ChartViewProps) {
  // A kind this page does not know is shown as its numbers.
  const Drawing = isDrawn(chart.kind) ? drawings[chart.kind] : null;
  return (
    <figure className="mt-3 mb-4 rounded-lg border border-rule p-4">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-2">
        <figcaption className="text-[0.875rem] font-semibold">{chartTitle(chart)}</figcaption>
        <ChartDownloads chart={chart} call={call} system={system} />
      </div>
      {chart.note && <p className="mt-1 text-[0.8125rem] text-muted">{chart.note}</p>}
      {Drawing && <Drawing chart={chart} />}
      <NumbersTable chart={chart} open={Drawing === null} />
    </figure>
  );
}

const drawings: Record<ChartDto["kind"], ComponentType<{ chart: ChartDto }>> = {
  pie: PieChart,
  bar: BarChart,
  line: LinesChart,
  groupedBar: GroupedBarChart,
};

/** The chart as a picture (PNG) and its numbers as a table for Excel (CSV), both made in the browser. */
function ChartDownloads({ chart, call, system }: ChartViewProps) {
  const [failed, setFailed] = useState(false);
  const button = "rounded-md border border-rule px-2.5 py-1 text-[0.8125rem] text-muted hover:text-ink";

  const downloadPng = async () => {
    setFailed(false);
    try {
      const png = await pngFromSvg(chartSvg(chart, { subtitle: call.description ?? "", system }, LightExportPalette));
      saveFile(png, chartFileName(chart, call, "png"));
    } catch (error) {
      console.error("Could not make the chart's PNG", error);
      setFailed(true);
    }
  };

  return (
    <div className="flex flex-wrap items-center gap-2">
      {isDrawn(chart.kind) && (
        <button type="button" onClick={downloadPng} className={button} aria-label={`Unduh gambar PNG: ${chart.title}`}>
          Unduh PNG
        </button>
      )}
      <button
        type="button"
        onClick={() => saveFile(csvBlob(chartCsv(chart)), chartFileName(chart, call, "csv"))}
        className={button}
        aria-label={`Unduh angka CSV: ${chart.title}`}
      >
        Unduh CSV
      </button>
      {failed && (
        <span role="alert" className="text-[0.8125rem] text-alert">
          Gambar gagal dibuat. Coba Unduh CSV.
        </span>
      )}
    </div>
  );
}

function PieChart({ chart }: { chart: ChartDto }) {
  const values = chart.series[0].values;
  const percents = shares(values);
  const describe = (index: number) => `${chart.categories[index]}: ${formatValue(chart, values[index])} (${percents[index]}%)`;

  return (
    <div className="mt-3 flex flex-wrap items-center gap-x-8 gap-y-4">
      <svg
        width={PieRadius * 2}
        height={PieRadius * 2}
        viewBox={`0 0 ${PieRadius * 2} ${PieRadius * 2}`}
        role="img"
        aria-label={describeChart(chart)}
        className="shrink-0"
      >
        {pieSlices(values, PieRadius).map(({ index, path }) => {
          const fill = chartColor(chart.categoryColors[index]);
          // The 2px stroke in the page color is the gap between slices, not a border.
          return path === null ? (
            <circle key={index} cx={PieRadius} cy={PieRadius} r={PieRadius} fill={fill}>
              <title>{describe(index)}</title>
            </circle>
          ) : (
            <path key={index} d={path} fill={fill} stroke="var(--paper)" strokeWidth={2} strokeLinejoin="round">
              <title>{describe(index)}</title>
            </path>
          );
        })}
      </svg>
      <ul className="space-y-1 text-[0.875rem]">
        {chart.categories.map((category, index) => (
          <li key={category} className="flex items-baseline gap-2">
            <Swatch color={chartColor(chart.categoryColors[index])} />
            <span>{category}</span>
            <span className="text-muted tabular-nums">
              {formatValue(chart, values[index])} ({percents[index]}%)
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Horizontal bars, one per category, stacked from the series; the total is printed at each bar's end. */
function BarChart({ chart }: { chart: ChartDto }) {
  return (
    <div className="mt-3">
      <SeriesLegend chart={chart} />
      <ul className="space-y-1.5" aria-label={describeChart(chart)}>
        {barRows(chart).map((row, rowIndex) => {
          const share = row.segments.reduce((sum, segment) => sum + segment.percent, 0) / 100;
          return (
            // On a phone the name goes above its bar, so the bars keep most of the width.
            <li
              key={row.category}
              className="grid grid-cols-1 items-center gap-x-3 gap-y-0.5 text-[0.8125rem] sm:grid-cols-[minmax(6rem,11rem)_1fr]"
            >
              <span className="break-words">{row.category}</span>
              <span className="flex min-w-0 items-center gap-2">
                <span className="flex h-4 gap-[2px]" style={{ width: `calc((100% - ${TotalWidth}) * ${share})` }}>
                  {row.segments.map((segment, index) => (
                    <span
                      key={segment.name}
                      title={`${row.category} – ${segment.name}: ${formatValue(chart, segment.value)}`}
                      // Rounded only at the data end; square where the bar starts.
                      className={`h-full min-w-[2px] ${index === row.segments.length - 1 ? "rounded-r-[4px]" : ""}`}
                      style={{
                        flex: `${segment.value} 1 0px`,
                        background: chartColor(barColor(chart, segment, rowIndex)),
                      }}
                    />
                  ))}
                </span>
                <span className="text-muted tabular-nums">{formatValue(chart, row.total)}</span>
              </span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

/** The names of the series with their colors; none for a single series, which the title names. */
function SeriesLegend({ chart }: { chart: ChartDto }) {
  return chart.series.length === 1 ? null : (
    <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.8125rem]">
      {chart.series.map((series) => (
        <li key={series.name} className="flex items-baseline gap-1.5">
          <Swatch color={chartColor(series.color)} />
          {series.name}
        </li>
      ))}
    </ul>
  );
}

function LinesChart({ chart }: { chart: ChartDto }) {
  return (
    <div className="mt-3">
      <SeriesLegend chart={chart} />
      <LineChart chart={chart} />
    </div>
  );
}

/** Horizontal bars in a group per category, one for each series, with its value at the end. */
function GroupedBarChart({ chart }: { chart: ChartDto }) {
  return (
    <div className="mt-3">
      <SeriesLegend chart={chart} />
      <ul className="space-y-3" aria-label={describeChart(chart)}>
        {barGroups(chart).map((group) => (
          <li
            key={group.category}
            className="grid grid-cols-1 items-center gap-x-3 gap-y-0.5 text-[0.8125rem] sm:grid-cols-[minmax(6rem,11rem)_1fr]"
          >
            <span className="break-words">{group.category}</span>
            <span className="flex min-w-0 flex-col gap-[2px]">
              {group.bars.map((bar) => (
                <span key={bar.name} title={`${group.category} – ${bar.name}: ${formatValue(chart, bar.value)}`} className="flex items-center gap-2">
                  <span
                    className={`h-3 rounded-r-[4px] ${bar.value > 0 ? "min-w-[2px]" : ""}`}
                    style={{ width: `calc((100% - ${TotalWidth}) * ${bar.percent / 100})`, background: chartColor(chart.series[bar.series].color) }}
                  />
                  <span className="text-[0.75rem] leading-3 text-muted tabular-nums">{formatValue(chart, bar.value)}</span>
                </span>
              ))}
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Every number of the chart as a table: the view that needs no color and works with a keyboard and screen reader. */
function NumbersTable({ chart, open }: { chart: ChartDto; open: boolean }) {
  const stacked = chart.series.length > 1;
  const percents = chart.kind === "pie" ? shares(chart.series[0].values) : null;
  const cell = "py-1 pl-3 text-right";

  return (
    <details open={open} className="mt-3 text-[0.8125rem]">
      <summary className="cursor-pointer text-muted">Lihat angka</summary>
      <table className="mt-2 w-full border-collapse tabular-nums">
        <thead className="border-b border-rule text-muted">
          <tr>
            <th scope="col" className="py-1 text-left font-semibold">
              {groupLabel(chart)}
            </th>
            {chart.series.map((series) => (
              <th key={series.name} scope="col" className={`${cell} font-semibold`}>
                {series.name}
              </th>
            ))}
            {stacked && (
              <th scope="col" className={`${cell} font-semibold`}>
                Total
              </th>
            )}
            {percents && (
              <th scope="col" className={`${cell} font-semibold`}>
                Persen
              </th>
            )}
          </tr>
        </thead>
        <tbody>
          {chart.categories.map((category, row) => (
            <tr key={category} className="border-b border-rule last:border-b-0">
              <th scope="row" className="py-1 text-left font-normal">
                {category}
              </th>
              {chart.series.map((series) => (
                <td key={series.name} className={cell}>
                  {formatValue(chart, series.values[row])}
                </td>
              ))}
              {stacked && <td className={cell}>{formatValue(chart, chart.series.reduce((sum, series) => sum + series.values[row], 0))}</td>}
              {percents && <td className={cell}>{percents[row]}%</td>}
            </tr>
          ))}
        </tbody>
      </table>
    </details>
  );
}

/** The colored mark beside a name; the name itself stays in the text color. */
function Swatch({ color }: { color: string }) {
  return <span aria-hidden="true" className="inline-block size-2.5 shrink-0 self-center rounded-sm" style={{ background: color }} />;
}
