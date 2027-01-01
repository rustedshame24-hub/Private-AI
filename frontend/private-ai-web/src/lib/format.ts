import type { GenerationStats, MessageCheckDto, MessageSourceDto, ToolCallDto } from "./api-types.ts";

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

const day = new Intl.DateTimeFormat(Locale, { day: "numeric" });
const dayMonth = new Intl.DateTimeFormat(Locale, { day: "numeric", month: "short" });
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

// cari_absensi, ringkasan_absensi and grafik_absensi are earlier tools, still shown for replies saved with them.
const toolLabels: Record<string, string> = {
  data_absensi: "Absensi harian",
  cari_absensi: "Absensi harian",
  ringkasan_absensi: "Ringkasan absensi",
  grafik_absensi: "Grafik absensi",
};

// Values the model writes when it means "not given"; the API ignores them too (QueryText.cs).
const emptyValues = new Set([
  "",
  "-",
  "none",
  "null",
  "unknown",
  "semua",
  "all",
  "departemen",
  "department",
  "pegawai",
  "employee",
  "semua karyawan",
  "semua departemen",
  "semua kota",
  "semua pendidikan",
]);

// List what can be asked (tools.help in customers/demo/connectors/attendance.json and employees.json); they read no HR
// data, so they are not shown as lookups.
const HelpTools = new Set(["bantuan_absensi", "bantuan_karyawan"]);

/** The tool calls that read data, in order: the list under "Data dari …" (the HR help tools read none). */
export function hrLookups(toolCalls: ToolCallDto[]): ToolCallDto[] {
  return toolCalls.filter((call) => !HelpTools.has(call.name));
}

// The HR system's tools have sentences of their own below; any other tool belongs to a connector.
const HrTools = new Set([
  "data_absensi",
  "jumlah_absensi",
  "cari_absensi",
  "ringkasan_absensi",
  "grafik_absensi",
  "data_karyawan",
  "jumlah_karyawan",
  "masa_kerja_karyawan",
  "ulang_tahun_karyawan",
]);

/** One lookup in a sentence, whichever system it read. */
export function describeLookup(call: ToolCallDto): string {
  return HrTools.has(call.name) ? describeToolCall(call) : describeRemoteToolCall(call);
}

/**
 * One HR lookup in a sentence, e.g. "Absensi harian K-001, 2 Des 2026: 1 catatan" or
 * "Absensi harian semua karyawan, 30 Nov – 4 Des 2026: gagal diambil".
 */
export function describeToolCall(call: ToolCallDto): string {
  const value = (key: string) => {
    const given = call.arguments[key]?.trim() ?? "";
    return emptyValues.has(given.toLowerCase()) || given.toLowerCase() === key ? null : given;
  };

  const department = value("dept");
  const given = value("karyawan");
  // The API ignores an employee that only repeats the department (QuerySpecReader.cs).
  const employee = given && department && given.toLowerCase() === department.toLowerCase() ? null : given;
  // The other filters, in the order of the tools' parameters (the fields in the connector files), as the model wrote them.
  const otherFilters: [string, string][] = [
    ["status", "status"],
    ["terlambat", "terlambat"],
    ["tanpa_absen_pulang", "tanpa absen pulang"],
    ["hari", "hari"],
    ["kota", "kota"],
    ["pendidikan", "pendidikan"],
    ["lulusan", "lulusan"],
    ["alamat", "alamat"],
    ["umur", "umur"],
    ["masa_kerja", "masa kerja"],
    ["tahun_lahir", "tahun lahir"],
    ["tahun_masuk", "tahun masuk"],
    ["ulang_tahun", "ulang tahun"],
    ["ulang_tahun_kerja", "ulang tahun kerja"],
    ["urut", "urut"],
  ];
  const top = value("teratas");
  const named = [
    employee,
    department && `dept. ${department}`,
    ...otherFilters.map(([key, label]) => {
      const given = value(key);
      return given && `${label} ${given}`;
    }),
    top && `${top} teratas`,
  ]
    .filter(Boolean)
    .join(", ");
  const from = value("dari");
  const to = value("sampai");
  // One date alone means that single day, as in the API.
  const first = from ?? to;
  const when = first === null ? null : formatRange(first, to ?? first);

  if (call.name === "jumlah_karyawan") {
    // Counts per group: "Jumlah karyawan per umur", "Rata-rata umur karyawan per dept, kota Bekasi".
    const found = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ditemukan" : `${whole.format(call.recordCount)} orang`;
    const measure = value("hitung");
    const per = value("per");
    const topic = measure && !/^jumlah$/i.test(measure) ? `${measure.charAt(0).toUpperCase()}${measure.slice(1)} karyawan` : "Jumlah karyawan";
    return `${[`${topic}${per ? ` per ${per}` : ""}`, named].filter(Boolean).join(", ")}: ${found}`;
  }
  if (call.name === "jumlah_absensi") {
    // Counts of days per group: "Jumlah absensi per status", "Persen hadir per dept, K-002"; the count is of days.
    const found = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ada catatan" : `${whole.format(call.recordCount)} hari`;
    const measure = value("hitung");
    const per = value("per");
    const topic = measure && !/^jumlah$/i.test(measure) ? `${measure.charAt(0).toUpperCase()}${measure.slice(1)}` : "Jumlah absensi";
    return `${[`${topic}${per ? ` per ${per}` : ""}`, named, when].filter(Boolean).join(", ")}: ${found}`;
  }
  // masa_kerja_karyawan and ulang_tahun_karyawan are earlier tools, still shown for replies saved with them.
  if (call.name === "data_karyawan" || call.name === "masa_kerja_karyawan") {
    // Employees, not attendance: no dates, and the count is of employees, not records.
    const found = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ditemukan" : `${whole.format(call.recordCount)} orang`;
    const topic = call.name === "data_karyawan" ? "Data" : "Masa kerja";
    return `${named ? `${topic} karyawan ${named}` : `${topic} semua karyawan`}: ${found}`;
  }
  if (call.name === "ulang_tahun_karyawan") {
    // Without dates the API looks at today; the count is of birthdays found.
    const found = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ada" : `${whole.format(call.recordCount)} orang`;
    return `Ulang tahun ${named ? `karyawan ${named}` : "semua karyawan"}, ${when ?? "hari ini"}: ${found}`;
  }

  const who = named || "semua karyawan";
  const result = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ada catatan" : `${whole.format(call.recordCount)} catatan`;

  return `${toolLabels[call.name] ?? call.name} ${[who, when].filter(Boolean).join(", ")}: ${result}`;
}

/**
 * One lookup in a connector's system, e.g. "downtime_summary (group_by asset, from 2026-12-01): 8 baris". The tool and
 * its arguments are the remote system's, unknown to the UI, so they are shown as the model gave them, without the ones
 * left empty; the count is of the rows the system returned.
 */
export function describeRemoteToolCall(call: ToolCallDto): string {
  const given = Object.entries(call.arguments)
    .map(([key, value]) => [key, value.trim()] as const)
    .filter(([, value]) => !emptyValues.has(value.toLowerCase()))
    .map(([key, value]) => `${key} ${value}`);
  const result = !call.succeeded ? "gagal diambil" : call.recordCount === 0 ? "tidak ada data" : `${whole.format(call.recordCount)} baris`;
  return `${call.name}${given.length > 0 ? ` (${given.join(", ")})` : ""}: ${result}`;
}

/** "2 Des 2026", "1–18 Des 2026", "30 Nov – 4 Des 2026" or "30 Des 2026 – 2 Jan 2027"; other text is shown as written. */
function formatRange(from: string, to: string): string {
  const start = parseDay(from);
  const end = parseDay(to);
  if (!start || !end) {
    return from === to ? from : `${from} – ${to}`;
  }
  if (start.getTime() === end.getTime()) {
    return fullDate.format(start);
  }
  if (start.getFullYear() !== end.getFullYear()) {
    return `${fullDate.format(start)} – ${fullDate.format(end)}`;
  }
  if (start.getMonth() !== end.getMonth()) {
    return `${dayMonth.format(start)} – ${fullDate.format(end)}`;
  }
  return `${day.format(start)}–${fullDate.format(end)}`;
}

/** A yyyy-MM-dd date as a local day, or null for anything else. */
function parseDay(text: string): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(text);
  return match ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : null;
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
