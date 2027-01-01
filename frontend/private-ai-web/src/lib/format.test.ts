import { describe, it } from "node:test";
import assert from "node:assert/strict";
import {
  describeCheck,
  describeDay,
  describeSource,
  describeSourceVersion,
  describeLookup,
  describeRemoteToolCall,
  describeStats,
  describeToolCall,
  formatDateTime,
  hrLookups,
  formatFileSize,
  formatSpeed,
  groupByDay,
  shortModelName,
} from "./format.ts";
import type { ToolCallDto } from "./api-types.ts";

const stats = { promptTokens: 86, completionTokens: 32, durationSeconds: 1.6234, tokensPerSecond: 19.8 };

describe("formatting reply stats", () => {
  it("shows the speed with an Indonesian decimal comma", () => {
    assert.equal(formatSpeed(stats), "19,8 token/detik");
  });

  it("describes the reply size, time and context in one sentence", () => {
    assert.equal(describeStats(stats), "32 token dalam 1,6 detik, dari 86 token konteks");
  });

  it("uses thousand separators for big numbers", () => {
    assert.equal(describeStats({ ...stats, promptTokens: 3072 }), "32 token dalam 1,6 detik, dari 3.072 token konteks");
  });
});

describe("groupByDay", () => {
  // Local times, so the test gives the same answer in any time zone.
  const now = new Date(2026, 11, 17, 9, 30);
  const at = (day: number, hour = 12) => new Date(2026, 11, day, hour).toISOString();
  const item = (id: string, updatedAt: string) => ({ id, updatedAt });

  it("puts conversations under today, yesterday, the last 7 days and older, keeping their order", () => {
    const groups = groupByDay(
      [item("a", at(17, 8)), item("b", at(17, 0)), item("c", at(16, 23)), item("d", at(11)), item("e", at(10)), item("f", at(1))],
      now,
    );

    assert.deepEqual(
      groups.map((g) => [g.label, g.items.map((i) => i.id)]),
      [
        ["Hari ini", ["a", "b"]],
        ["Kemarin", ["c"]],
        ["7 hari terakhir", ["d"]],
        ["Lebih lama", ["e", "f"]],
      ],
    );
  });

  it("leaves out empty groups", () => {
    const groups = groupByDay([item("a", at(17))], now);

    assert.deepEqual(groups.map((g) => g.label), ["Hari ini"]);
  });
});

describe("shortModelName", () => {
  it("drops the build details after the size", () => {
    assert.equal(shortModelName("llama3.1:8b-instruct-q4_K_M"), "llama3.1:8b");
  });

  it("keeps names that have no build details", () => {
    assert.equal(shortModelName("qwen2.5:7b"), "qwen2.5:7b");
    assert.equal(shortModelName("mistral"), "mistral");
  });
});

describe("describeSource", () => {
  it("names the file and the page of a PDF passage", () => {
    assert.equal(describeSource({ fileName: "kebijakan-cuti.pdf", pageNumber: 3 }), "kebijakan-cuti.pdf, hlm. 3");
  });

  it("names only the file when it has no pages", () => {
    assert.equal(describeSource({ fileName: "sop-mold.md", pageNumber: null }), "sop-mold.md");
  });
});

describe("describeSourceVersion", () => {
  const uploadedAt = "2026-12-18T05:00:00Z";

  it("says when an ordinary document was uploaded", () => {
    assert.equal(describeSourceVersion({ version: 1, uploadedAt }), "diunggah 18 Des 2026");
  });

  it("names the version of a document that has more than one", () => {
    assert.equal(describeSourceVersion({ version: 2, uploadedAt }), "versi 2, diunggah 18 Des 2026");
  });

  it("says nothing for a reply saved before it was kept", () => {
    assert.equal(describeSourceVersion({ version: null, uploadedAt: null }), null);
  });
});

describe("describeDay", () => {
  it("names the day with its year, as an earlier conversation may be old", () => {
    assert.equal(describeDay("2027-01-03T12:00:00Z"), "3 Jan 2027");
  });
});

describe("describeCheck", () => {
  it("names the numbers that are not in the passages, as the reply writes them", () => {
    assert.equal(describeCheck({ numbers: ["1.540"], citations: [] }), "Perlu dicek: 1.540 tidak ada di sumbernya.");
    assert.equal(describeCheck({ numbers: ["14", "tiga"], citations: [] }), "Perlu dicek: 14 dan tiga tidak ada di sumbernya.");
  });

  it("names citations without a source", () => {
    assert.equal(describeCheck({ numbers: [], citations: [4] }), "Perlu dicek: [4] tidak menunjuk ke sumber mana pun.");
    assert.equal(
      describeCheck({ numbers: ["14"], citations: [3, 4] }),
      "Perlu dicek: 14 tidak ada di sumbernya, dan [3] dan [4] tidak menunjuk ke sumber mana pun.",
    );
  });

  it("says nothing when there is nothing to look at or the reply was not checked", () => {
    assert.equal(describeCheck({ numbers: [], citations: [] }), null);
    assert.equal(describeCheck(null), null);
  });
});

describe("hrLookups", () => {
  const call = (name: string): ToolCallDto => ({ name, arguments: {}, succeeded: true, recordCount: 0, chart: null });

  it("leaves out the help tool, which only lists what can be asked and never reads HR data", () => {
    assert.deepEqual(
      hrLookups([call("bantuan_absensi"), call("data_absensi"), call("jumlah_absensi"), call("cari_absensi")]).map((lookup) => lookup.name),
      ["data_absensi", "jumlah_absensi", "cari_absensi"],
    );
  });

  it("is empty for a reply that only asked for help", () => {
    assert.deepEqual(hrLookups([call("bantuan_absensi")]), []);
    assert.deepEqual(hrLookups([call("bantuan_karyawan")]), []);
  });

  it("keeps the employee lookups", () => {
    assert.deepEqual(
      hrLookups([call("bantuan_karyawan"), call("data_karyawan"), call("masa_kerja_karyawan")]).map((lookup) => lookup.name),
      ["data_karyawan", "masa_kerja_karyawan"],
    );
  });
});

describe("describeToolCall", () => {
  const call = (name: string, args: Record<string, string>, recordCount = 1, succeeded = true): ToolCallDto => ({
    name,
    arguments: args,
    succeeded,
    recordCount,
    chart: null,
  });

  it("describes a lookup of one employee on one day", () => {
    assert.equal(
      describeToolCall(call("cari_absensi", { karyawan: "K-001", dari: "2026-12-02", sampai: "2026-12-02" })),
      "Absensi harian K-001, 2 Des 2026: 1 catatan",
    );
  });

  it("describes a summary over a range within one month", () => {
    assert.equal(
      describeToolCall(call("ringkasan_absensi", { karyawan: "Budi Santoso", dari: "2026-12-01", sampai: "2026-12-18" }, 14)),
      "Ringkasan absensi Budi Santoso, 1–18 Des 2026: 14 catatan",
    );
  });

  it("describes a chart over a month by the records it counted", () => {
    assert.equal(
      describeToolCall(call("grafik_absensi", { dari: "2026-12-01", sampai: "2026-12-31", per: "status", jenis: "pie" }, 84)),
      "Grafik absensi semua karyawan, 1–31 Des 2026: 84 catatan",
    );
  });

  it("describes a day-by-day lookup with the attendance filters as the model wrote them", () => {
    assert.equal(
      describeToolCall(call("data_absensi", { dept: "Gudang", status: "tidak hadir", dari: "2026-12-01", sampai: "2026-12-31" })),
      "Absensi harian dept. Gudang, status tidak hadir, 1–31 Des 2026: 1 catatan",
    );
    assert.equal(
      describeToolCall(call("data_absensi", { terlambat: "ya", dari: "2026-12-14", sampai: "2026-12-20" }, 0)),
      "Absensi harian terlambat ya, 14–20 Des 2026: tidak ada catatan",
    );
  });

  it("describes attendance counts by what was counted per what, and the days they cover", () => {
    assert.equal(
      describeToolCall(call("jumlah_absensi", { per: "status", jenis: "pie", dari: "2026-12-01", sampai: "2026-12-31" }, 84)),
      "Jumlah absensi per status, 1–31 Des 2026: 84 hari",
    );
    assert.equal(
      describeToolCall(call("jumlah_absensi", { per: "dept", hitung: "persen hadir", karyawan: "None", dari: "2026-12-01", sampai: "2026-12-31" }, 84)),
      "Persen hadir per dept, 1–31 Des 2026: 84 hari",
    );
    assert.equal(
      describeToolCall(call("jumlah_absensi", { karyawan: "K-002", per: "status", dari: "2026-11-01", sampai: "2026-11-30" }, 0)),
      "Jumlah absensi per status, K-002, 1–30 Nov 2026: tidak ada catatan",
    );
    assert.equal(describeToolCall(call("jumlah_absensi", { per: "karyawan", dari: "2026" }, 0, false)), "Jumlah absensi per karyawan, 2026: gagal diambil");
  });

  it("describes an employee lookup by how many employees it found, without dates", () => {
    assert.equal(describeToolCall(call("data_karyawan", {}, 6)), "Data semua karyawan: 6 orang");
    assert.equal(describeToolCall(call("data_karyawan", { dept: "Gudang", karyawan: "None" }, 2)), "Data karyawan dept. Gudang: 2 orang");
    assert.equal(describeToolCall(call("data_karyawan", { karyawan: "K-099" }, 0)), "Data karyawan K-099: tidak ditemukan");
    assert.equal(describeToolCall(call("data_karyawan", {}, 0, false)), "Data semua karyawan: gagal diambil");
  });

  it("names the city, education level, age and length of service an employee lookup filtered on", () => {
    assert.equal(describeToolCall(call("data_karyawan", { kota: "Bekasi", pendidikan: "S1" }, 2)), "Data karyawan kota Bekasi, pendidikan S1: 2 orang");
    assert.equal(describeToolCall(call("data_karyawan", { umur: ">50" }, 1)), "Data karyawan umur >50: 1 orang");
    assert.equal(describeToolCall(call("data_karyawan", { masa_kerja: ">2", kota: "semua kota" }, 6)), "Data karyawan masa kerja >2: 6 orang");
  });

  it("describes a birthday lookup by its period, today when no date was given", () => {
    assert.equal(describeToolCall(call("ulang_tahun_karyawan", {}, 1)), "Ulang tahun semua karyawan, hari ini: 1 orang");
    assert.equal(
      describeToolCall(call("ulang_tahun_karyawan", { dari: "2026-12-01", sampai: "2026-12-31" }, 3)),
      "Ulang tahun semua karyawan, 1–31 Des 2026: 3 orang",
    );
    assert.equal(
      describeToolCall(call("ulang_tahun_karyawan", { dept: "Gudang", dari: "2026-12-25", sampai: "2026-12-25" }, 0)),
      "Ulang tahun karyawan dept. Gudang, 25 Des 2026: tidak ada",
    );
  });

  it("describes a count per length of service by how many employees it counted", () => {
    assert.equal(describeToolCall(call("jumlah_karyawan", { per: "umur", jenis: "bar" }, 6)), "Jumlah karyawan per umur: 6 orang");
    assert.equal(
      describeToolCall(call("jumlah_karyawan", { per: "masa kerja", dept: "Gudang" }, 2)),
      "Jumlah karyawan per masa kerja, dept. Gudang: 2 orang",
    );
    assert.equal(
      describeToolCall(call("jumlah_karyawan", { per: "dept", hitung: "rata-rata umur" }, 6)),
      "Rata-rata umur karyawan per dept: 6 orang",
    );
    assert.equal(describeToolCall(call("jumlah_karyawan", { per: "sepatu" }, 0, false)), "Jumlah karyawan per sepatu: gagal diambil");
    assert.equal(
      describeToolCall(call("data_karyawan", { ulang_tahun: "bulan ini" }, 3)),
      "Data karyawan ulang tahun bulan ini: 3 orang",
    );
    assert.equal(
      describeToolCall(call("data_karyawan", { urut: "masa kerja terlama", teratas: "1" }, 1)),
      "Data karyawan urut masa kerja terlama, 1 teratas: 1 orang",
    );
    assert.equal(describeToolCall(call("masa_kerja_karyawan", {}, 6)), "Masa kerja semua karyawan: 6 orang");
    assert.equal(describeToolCall(call("masa_kerja_karyawan", { dept: "Gudang", jenis: "bar" }, 2)), "Masa kerja karyawan dept. Gudang: 2 orang");
    assert.equal(describeToolCall(call("masa_kerja_karyawan", {}, 0, false)), "Masa kerja semua karyawan: gagal diambil");
  });

  it("names the department, and says 'semua karyawan' when neither employee nor department was given", () => {
    assert.equal(
      describeToolCall(call("cari_absensi", { karyawan: "", dept: "Gudang", dari: "2026-12-07", sampai: "2026-12-07" }, 2)),
      "Absensi harian dept. Gudang, 7 Des 2026: 2 catatan",
    );
    assert.equal(
      describeToolCall(call("cari_absensi", { karyawan: "None", dept: "null", dari: "2026-11-30", sampai: "2026-12-04" }, 24)),
      "Absensi harian semua karyawan, 30 Nov – 4 Des 2026: 24 catatan",
    );
  });

  it("ignores the generic words the API also ignores, such as dept 'departemen'", () => {
    assert.equal(
      describeToolCall(call("grafik_absensi", { dept: "Departemen", karyawan: "pegawai", dari: "2026-12-01", sampai: "2026-12-31", per: "dept" }, 84)),
      "Grafik absensi semua karyawan, 1–31 Des 2026: 84 catatan",
    );
  });

  it("leaves out an employee that only repeats the department, as the API does", () => {
    assert.equal(
      describeToolCall(call("cari_absensi", { karyawan: "Gudang", dept: "gudang", dari: "2026-12-07" }, 2)),
      "Absensi harian dept. gudang, 7 Des 2026: 2 catatan",
    );
  });

  it("treats a single date as one day and writes ranges across years in full", () => {
    assert.equal(describeToolCall(call("cari_absensi", { karyawan: "K-002", dari: "2026-12-03" })), "Absensi harian K-002, 3 Des 2026: 1 catatan");
    assert.equal(
      describeToolCall(call("cari_absensi", { dari: "2026-12-30", sampai: "2027-01-02" }, 0)),
      "Absensi harian semua karyawan, 30 Des 2026 – 2 Jan 2027: tidak ada catatan",
    );
  });

  it("says when the HR system could not be asked", () => {
    assert.equal(
      describeToolCall(call("cari_absensi", { karyawan: "K-001", dari: "2026-12-02" }, 0, false)),
      "Absensi harian K-001, 2 Des 2026: gagal diambil",
    );
  });

  it("shows dates the model wrote in another format as they are, and unknown tools by name", () => {
    assert.equal(
      describeToolCall(call("cek_lembur", { karyawan: "K-001", dari: "12 jan 2026" }, 0, false)),
      "cek_lembur K-001, 12 jan 2026: gagal diambil",
    );
  });
});

describe("describeLookup", () => {
  const call = (name: string, args: Record<string, string>, recordCount: number): ToolCallDto => ({
    name,
    arguments: args,
    succeeded: true,
    recordCount,
    chart: null,
  });

  it("words the HR system's tools in Indonesian and shows a connector's as the model gave them", () => {
    assert.equal(describeLookup(call("data_karyawan", {}, 6)), "Data semua karyawan: 6 orang");
    assert.equal(describeLookup(call("masa_kerja_karyawan", {}, 6)), "Masa kerja semua karyawan: 6 orang");
    assert.equal(describeLookup(call("downtime_summary", { group_by: "asset" }, 8)), "downtime_summary (group_by asset): 8 baris");
  });
});

// A connector's tools are the remote system's: the UI does not know their arguments, so it shows them as the model gave them.
describe("describeRemoteToolCall", () => {
  const call = (name: string, args: Record<string, string>, recordCount = 1, succeeded = true): ToolCallDto => ({
    name,
    arguments: args,
    succeeded,
    recordCount,
    chart: null,
  });

  it("names the tool with the arguments the model gave, and how many rows came back", () => {
    assert.equal(
      describeRemoteToolCall(call("downtime_summary", { group_by: "asset", from: "2026-12-01", to: "2026-12-31", chart: "bar" }, 8)),
      "downtime_summary (group_by asset, from 2026-12-01, to 2026-12-31, chart bar): 8 baris",
    );
    assert.equal(describeRemoteToolCall(call("get_work_order", { number: "WO-2026-0136" })), "get_work_order (number WO-2026-0136): 1 baris");
  });

  it("leaves out the arguments that were not given, as the API does", () => {
    assert.equal(describeRemoteToolCall(call("list_assets", {}, 8)), "list_assets: 8 baris");
    assert.equal(describeRemoteToolCall(call("list_work_orders", { asset: "None", status: "open", from: "" }, 3)), "list_work_orders (status open): 3 baris");
  });

  it("says when nothing came back or the call failed", () => {
    assert.equal(describeRemoteToolCall(call("list_work_orders", { asset: "M-08" }, 0)), "list_work_orders (asset M-08): tidak ada data");
    assert.equal(describeRemoteToolCall(call("list_assets", { status: "libur" }, 0, false)), "list_assets (status libur): gagal diambil");
  });
});

describe("formatFileSize", () => {
  it("uses bytes, KB or MB with an Indonesian decimal comma", () => {
    assert.equal(formatFileSize(512), "512 B");
    assert.equal(formatFileSize(48213), "47 KB");
    assert.equal(formatFileSize(3565158), "3,4 MB");
  });
});

describe("formatDateTime", () => {
  it("shows the date with a short month and the local time", () => {
    // Built in local time, so the test gives the same answer in any time zone.
    assert.equal(formatDateTime(new Date(2026, 11, 18, 9, 5).toISOString()), "18 Des 2026 09.05");
  });
});
