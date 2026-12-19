import { useState } from "react";
import type { ChartDto, ToolCallDto } from "@/lib/api-types";
import { barColorKey, barRows, chartColor, describeChart, groupLabel, pieSlices, shares, type BarSegment } from "@/lib/chart";
import { chartCsv, chartFileName, chartSvg, LightExportPalette } from "@/lib/chart-export";
import { csvBlob, pngFromSvg, saveFile } from "@/lib/download";
import { describeToolCall } from "@/lib/format";

const whole = new Intl.NumberFormat("id-ID", { maximumFractionDigits: 0 });

const PieRadius = 64;
// Room kept at the end of every bar track for its total, so all bars share one scale.
const TotalWidth = "3rem";

/**
 * A chart the API counted from HR data, drawn under the HR lookups of a reply. The numbers are always readable
 * without the colors: in the legend (pie) or at each bar's end, and in the "Lihat angka" table.
 */
export function ChartView({ chart, call }: { chart: ChartDto; call: ToolCallDto }) {
  return (
    <figure className="mt-3 mb-4 rounded-lg border border-rule p-4">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-2">
        <figcaption className="text-[0.875rem] font-semibold">{chart.title}</figcaption>
        <ChartDownloads chart={chart} call={call} />
      </div>
      {chart.kind === "pie" ? <PieChart chart={chart} /> : <BarChart chart={chart} />}
      <NumbersTable chart={chart} />
    </figure>
  );
}

/** The chart as a picture (PNG) and its numbers as a table for Excel (CSV), both made in the browser. */
function ChartDownloads({ chart, call }: { chart: ChartDto; call: ToolCallDto }) {
  const [failed, setFailed] = useState(false);
  const button = "rounded-md border border-rule px-2.5 py-1 text-[0.8125rem] text-muted hover:text-ink";

  const downloadPng = async () => {
    setFailed(false);
    try {
      const png = await pngFromSvg(chartSvg(chart, describeToolCall(call), LightExportPalette));
      saveFile(png, chartFileName(chart, call, "png"));
    } catch (error) {
      console.error("Could not make the chart's PNG", error);
      setFailed(true);
    }
  };

  return (
    <div className="flex flex-wrap items-center gap-2">
      <button type="button" onClick={downloadPng} className={button} aria-label={`Unduh gambar PNG: ${chart.title}`}>
        Unduh PNG
      </button>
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
  const describe = (index: number) => `${chart.categories[index]}: ${whole.format(values[index])} (${percents[index]}%)`;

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
          const fill = chartColor(chart.categories[index], index);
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
            <Swatch color={chartColor(category, index)} />
            <span>{category}</span>
            <span className="text-muted tabular-nums">
              {whole.format(values[index])} ({percents[index]}%)
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

/** Horizontal bars, one per category, stacked from the series; the total is printed at each bar's end. */
function BarChart({ chart }: { chart: ChartDto }) {
  const stacked = chart.series.length > 1;

  return (
    <div className="mt-3">
      {stacked && (
        <ul className="mb-2 flex flex-wrap gap-x-4 gap-y-1 text-[0.8125rem]">
          {chart.series.map((series, index) => (
            <li key={series.name} className="flex items-baseline gap-1.5">
              <Swatch color={chartColor(series.name, index)} />
              {series.name}
            </li>
          ))}
        </ul>
      )}
      <ul className="space-y-1.5" aria-label={describeChart(chart)}>
        {barRows(chart).map((row, rowIndex) => {
          const colorOf = (segment: BarSegment) => {
            const key = barColorKey(chart, segment, rowIndex);
            return chartColor(key.name, key.index);
          };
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
                      title={`${row.category} – ${segment.name}: ${whole.format(segment.value)}`}
                      // Rounded only at the data end; square where the bar starts.
                      className={`h-full min-w-[2px] ${index === row.segments.length - 1 ? "rounded-r-[4px]" : ""}`}
                      style={{
                        flex: `${segment.value} 1 0px`,
                        background: colorOf(segment),
                      }}
                    />
                  ))}
                </span>
                <span className="text-muted tabular-nums">{whole.format(row.total)}</span>
              </span>
            </li>
          );
        })}
      </ul>
    </div>
  );
}

/** Every number of the chart as a table: the view that needs no color and works with a keyboard and screen reader. */
function NumbersTable({ chart }: { chart: ChartDto }) {
  const stacked = chart.series.length > 1;
  const percents = chart.kind === "pie" ? shares(chart.series[0].values) : null;
  const cell = "py-1 pl-3 text-right";

  return (
    <details className="mt-3 text-[0.8125rem]">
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
                  {whole.format(series.values[row])}
                </td>
              ))}
              {stacked && <td className={cell}>{whole.format(chart.series.reduce((sum, series) => sum + series.values[row], 0))}</td>}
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
