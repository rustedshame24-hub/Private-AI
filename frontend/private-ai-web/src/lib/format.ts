import type { GenerationStats, KeyNumberDto, MessageCheckDto, MessageSourceDto, ToolCallDto } from "./api-types.ts";

const Locale = "id-ID";
const oneDecimal = new Intl.NumberFormat(Locale, { maximumFractionDigits: 1 });
const whole = new Intl.NumberFormat(Locale, { maximumFractionDigits: 0 });
const listed = new Intl.ListFormat(Locale, { type: "conjunction" });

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

const ShortestShown = 0.05; // rounds to 0,1; anything shorter would read "0 detik"

/** "4,5 detik", or "kurang dari 0,1 detik". */
export function formatSeconds(seconds: number): string {
  return seconds < ShortestShown ? "kurang dari 0,1 detik" : `${oneDecimal.format(seconds)} detik`;
}

/** "1.320". */
export function formatTokens(tokens: number): string {
  return whole.format(tokens);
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

const fullDate = new Intl.DateTimeFormat(Locale, { day: "numeric", month: "short", year: "numeric" });

/** Where a cited passage comes from, e.g. "kebijakan-cuti.pdf, hlm. 3". */
export function describeSource(source: Pick<MessageSourceDto, "fileName" | "pageNumber">): string {
  return source.pageNumber === null ? source.fileName : `${source.fileName}, hlm. ${source.pageNumber}`;
}

/** Which version of the document that was, e.g. "versi 2, diunggah 18 Des 2026"; null when it was not kept. */
export function describeSourceVersion(source: Pick<MessageSourceDto, "version" | "uploadedAt">): string | null {
  if (!source.uploadedAt) {
    return null;
  }
  const uploaded = `diunggah ${fullDate.format(new Date(source.uploadedAt))}`;
  // As on the knowledge page: an ordinary document has no need of "versi 1".
  return (source.version ?? 1) > 1 ? `versi ${source.version}, ${uploaded}` : uploaded;
}

/** What the user should look at in a reply, e.g. "Perlu dicek: 14 tidak ada di sumbernya."; null when nothing. */
export function describeCheck(check: MessageCheckDto | null): string | null {
  const found: string[] = [];
  if (check && check.numbers.length > 0) {
    found.push(`${listed.format(check.numbers)} tidak ada di sumbernya`);
  }
  if (check && check.citations.length > 0) {
    found.push(`${listed.format(check.citations.map((number) => `[${number}]`))} tidak menunjuk ke sumber mana pun`);
  }
  return found.length === 0 ? null : `Perlu dicek: ${found.join(", dan ")}.`;
}

/** The day a cited conversation was about it, e.g. "3 Jan 2027". */
export function describeDay(at: string): string {
  return fullDate.format(new Date(at));
}

/** The tool calls that looked something up, in order: one that only says what can be asked has nothing to show. */
export function shownLookups(toolCalls: ToolCallDto[] | null): ToolCallDto[] {
  return (toolCalls ?? []).filter((call) => call.description !== null);
}

/** The number to show large: only when one thing was looked up, as two numbers would not say which is which. */
export function keyNumberOf(lookups: ToolCallDto[]): KeyNumberDto | null {
  return lookups.length === 1 ? lookups[0].keyNumber : null;
}

const BytesPerKilobyte = 1024;

/** "512 B", "47 KB", "3,4 MB". */
export function formatFileSize(bytes: number): string {
  if (bytes < BytesPerKilobyte) {
    return `${bytes} B`;
  }
  const kilobytes = bytes / BytesPerKilobyte;
  if (kilobytes < BytesPerKilobyte) {
    return `${whole.format(kilobytes)} KB`;
  }
  return `${oneDecimal.format(kilobytes / BytesPerKilobyte)} MB`;
}

const dateTime = new Intl.DateTimeFormat(Locale, {
  day: "numeric",
  month: "short",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
});

/** e.g. "18 Des 2026 09.05", in the user's time zone. */
export function formatDateTime(iso: string): string {
  return dateTime.format(new Date(iso)).replace(",", "");
}
