import type { GenerationStats } from "./api-types.ts";

const Locale = "id-ID";
const oneDecimal = new Intl.NumberFormat(Locale, { maximumFractionDigits: 1 });
const whole = new Intl.NumberFormat(Locale, { maximumFractionDigits: 0 });

/** How fast the model wrote, e.g. "19,8 token/detik". */
export function formatSpeed(stats: GenerationStats): string {
  return `${oneDecimal.format(stats.tokensPerSecond)} token/detik`;
}

/** e.g. "32 token dalam 1,6 detik, dari 86 token konteks" (context = system prompt + history + question). */
export function describeStats(stats: GenerationStats): string {
  return (
    `${whole.format(stats.completionTokens)} token dalam ${oneDecimal.format(stats.durationSeconds)} detik, ` +
    `dari ${whole.format(stats.promptTokens)} token konteks`
  );
}

/** "llama3.1:8b-instruct-q4_K_M" becomes "llama3.1:8b"; the full name stays in tooltips and the API. */
export function shortModelName(model: string): string {
  const [name, tag] = model.split(":", 2);
  return tag === undefined ? name : `${name}:${tag.split("-", 1)[0]}`;
}

export interface DayGroup<T> {
  label: string;
  items: T[];
}

const LastWeekDays = 6; // today plus the 6 days before it

/** Groups items (already newest first) by when they were last updated, in the user's local time. */
export function groupByDay<T extends { updatedAt: string }>(items: T[], now: Date): DayGroup<T>[] {
  const today = startOfDay(now, 0);
  const bounds: [string, Date][] = [
    ["Hari ini", today],
    ["Kemarin", startOfDay(now, 1)],
    ["7 hari terakhir", startOfDay(now, LastWeekDays)],
    ["Lebih lama", new Date(0)],
  ];

  const groups = bounds.map(([label]) => ({ label, items: [] as T[] }));
  for (const item of items) {
    const updated = new Date(item.updatedAt);
    const index = bounds.findIndex(([, start]) => updated >= start);
    groups[index === -1 ? groups.length - 1 : index].items.push(item);
  }

  return groups.filter((group) => group.items.length > 0);
}

function startOfDay(now: Date, daysAgo: number): Date {
  return new Date(now.getFullYear(), now.getMonth(), now.getDate() - daysAgo);
}
