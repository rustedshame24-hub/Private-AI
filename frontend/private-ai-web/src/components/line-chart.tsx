import { useEffect, useRef, useState, type RefObject } from "react";
import type { ChartDto } from "@/lib/api-types";
import { chartColor, describeChart, formatValue, lineDrawing, nearestPoint } from "@/lib/chart";

const Height = 220;
const WidthBeforeMeasuring = 560;
const PointRadius = 4;
const MostMarks = 40; // more would hide the line

/**
 * A line per series along time. The pointer only has to be near a day: a hairline goes to the nearest one and every series is read
 * out there. The arrow keys do the same, through a slider that lies over the chart.
 */
export function LineChart({ chart }: { chart: ChartDto }) {
  const frame = useRef<HTMLDivElement>(null);
  const width = useWidth(frame);
  const [active, setActive] = useState<number | null>(null);
  const { plot, ticks, labels, lines } = lineDrawing(chart, { width, height: Height });
  const last = chart.categories.length - 1;
  const readout = (index: number) =>
    `${chart.categories[index]}: ${chart.series.map((series) => `${series.name} ${formatValue(chart, series.values[index])}`).join(", ")}`;
  const activeX = active === null ? null : lines[0].points[active].x;

  return (
    <div
      ref={frame}
      className="relative mt-2 rounded-sm has-[input:focus-visible]:outline-2 has-[input:focus-visible]:outline-offset-2 has-[input:focus-visible]:outline-accent"
      onPointerMove={(event) => setActive(nearestPoint(lines[0].points, event.clientX - event.currentTarget.getBoundingClientRect().left))}
      onPointerLeave={() => setActive(null)}
    >
      <svg width={width} height={Height} viewBox={`0 0 ${width} ${Height}`} role="img" aria-label={describeChart(chart)} className="block">
        <g className="fill-muted text-[0.75rem] tabular-nums">
          {ticks.map((tick) => (
            <g key={tick.y}>
              <line x1={plot.left} x2={plot.right} y1={tick.y} y2={tick.y} stroke="var(--rule)" />
              <text x={plot.left - 6} y={tick.y + 4} textAnchor="end">
                {tick.text}
              </text>
            </g>
          ))}
          {labels.map((label) => (
            <text key={label.x} x={label.x} y={plot.bottom + 18} textAnchor={label.anchor}>
              {label.text}
            </text>
          ))}
        </g>
        {activeX !== null && <line x1={activeX} x2={activeX} y1={plot.top} y2={plot.bottom} stroke="var(--muted)" />}
        {lines.map((line) => (
          <g key={line.name}>
            <path d={line.path} fill="none" stroke={chartColor(line.color)} strokeWidth={2} strokeLinejoin="round" strokeLinecap="round" />
            {line.points.map((point, index) =>
              line.points.length <= MostMarks || index === last || index === active ? (
                // The ring in the page color keeps the mark apart from a line it crosses.
                <circle
                  key={index}
                  cx={point.x}
                  cy={point.y}
                  r={index === active ? PointRadius + 1 : PointRadius}
                  fill={chartColor(line.color)}
                  stroke="var(--paper)"
                  strokeWidth={2}
                />
              ) : null,
            )}
          </g>
        ))}
      </svg>
      <input
        type="range"
        min={0}
        max={last}
        value={active ?? last}
        onChange={(event) => setActive(Number(event.target.value))}
        onFocus={() => setActive((index) => index ?? last)}
        onBlur={() => setActive(null)}
        aria-label={`Titik pada grafik: ${chart.title}`}
        aria-valuetext={readout(active ?? last)}
        className="sr-only"
      />
      {active !== null && activeX !== null && (
        <div
          aria-hidden="true"
          className="pointer-events-none absolute top-0 rounded-md border border-rule bg-paper px-2.5 py-1.5 text-[0.8125rem] shadow-sm"
          style={activeX > width / 2 ? { right: width - activeX + 10 } : { left: activeX + 10 }}
        >
          <p className="text-muted">{chart.categories[active]}</p>
          {chart.series.map((series) => (
            <p key={series.name} className="flex items-center gap-2 whitespace-nowrap">
              <span className="h-0.5 w-3 shrink-0" style={{ background: chartColor(series.color) }} />
              <span className="font-semibold tabular-nums">{formatValue(chart, series.values[active])}</span>
              <span className="text-muted">{series.name}</span>
            </p>
          ))}
        </div>
      )}
    </div>
  );
}

/** The width of the element in pixels, so that the text of a drawing keeps its size on a phone. */
function useWidth(element: RefObject<HTMLElement | null>): number {
  const [width, setWidth] = useState(WidthBeforeMeasuring);
  useEffect(() => {
    if (!element.current) {
      return;
    }
    const observer = new ResizeObserver(([entry]) => setWidth(Math.round(entry.contentRect.width)));
    observer.observe(element.current);
    return () => observer.disconnect();
  }, [element]);
  return width;
}
