// Combines the Cobertura reports of all .NET test projects into one coverage table per project.
// A line counts as covered when ANY test project ran it, so unit and integration tests add up.
// Generated code (obj/, EF migrations) is left out.
//
// First:  dotnet test --coverage --coverage-output-format cobertura --coverage-output coverage.cobertura.xml
// Then:   node scripts/coverage-summary.mjs            (from the repo root)
//
// Branch numbers are a lower bound: per line, the best single report counts, because Cobertura
// does not say WHICH branches each report covered.
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";

const REPORT = join("bin", "Debug", "net10.0", "TestResults", "coverage.cobertura.xml");
const GENERATED = /[\\/](obj|Migrations)[\\/]/;

// Every component keeps its test projects in its own tests/ folder (plan section 11.14).
const subfolders = (folder) =>
  existsSync(folder)
    ? readdirSync(folder, { withFileTypes: true }).filter((entry) => entry.isDirectory()).map((entry) => join(folder, entry.name))
    : [];
const testFolders = ["backend/tests", ...subfolders("simulators").map((simulator) => join(simulator, "tests"))];

const reports = testFolders
  .flatMap(subfolders)
  .map((project) => join(project, REPORT))
  .filter((path) => existsSync(path));

if (reports.length === 0) {
  console.error("No coverage reports found. Run `dotnet test --coverage ...` first (see the top of this file).");
  process.exit(1);
}

const attribute = (tag, name) => tag.match(new RegExp(`\\b${name}="([^"]*)"`))?.[1];

/** "project|file|line" -> { hit, branchesCovered, branchesTotal } */
const lines = new Map();

for (const path of reports) {
  const xml = readFileSync(path, "utf8");
  for (const [packageXml, packageTag] of xml.matchAll(/(<package [^>]*>)[\s\S]*?<\/package>/g)) {
    const project = attribute(packageTag, "name");
    for (const [classXml, classTag] of packageXml.matchAll(/(<class [^>]*>)[\s\S]*?<\/class>/g)) {
      const file = attribute(classTag, "filename");
      if (GENERATED.test(file)) continue;
      for (const [lineTag] of classXml.matchAll(/<line [^>]*>/g)) {
        const key = `${project}|${file}|${attribute(lineTag, "number")}`;
        const [, covered = 0, total = 0] = attribute(lineTag, "condition-coverage")?.match(/\((\d+)\/(\d+)\)/) ?? [];
        const previous = lines.get(key) ?? { hit: false, branchesCovered: 0, branchesTotal: Number(total) };
        lines.set(key, {
          hit: previous.hit || Number(attribute(lineTag, "hits")) > 0,
          branchesCovered: Math.max(previous.branchesCovered, Number(covered)),
          branchesTotal: previous.branchesTotal,
        });
      }
    }
  }
}

const totals = new Map();
const uncovered = new Map();
for (const [key, line] of lines) {
  const [project, file, number] = key.split("|");
  const sum = totals.get(project) ?? { hit: 0, lines: 0, branchesCovered: 0, branchesTotal: 0 };
  sum.lines += 1;
  sum.hit += line.hit ? 1 : 0;
  sum.branchesCovered += line.branchesCovered;
  sum.branchesTotal += line.branchesTotal;
  totals.set(project, sum);
  if (!line.hit) uncovered.set(file, [...(uncovered.get(file) ?? []), Number(number)]);
}

const percent = (part, whole) => (whole === 0 ? "-" : `${((part / whole) * 100).toFixed(1)}%`);
const row = (name, s) =>
  `${name.padEnd(26)} ${percent(s.hit, s.lines).padStart(6)} (${s.hit}/${s.lines})`.padEnd(48) +
  `${percent(s.branchesCovered, s.branchesTotal).padStart(6)} (${s.branchesCovered}/${s.branchesTotal})`;

console.log(`Reports: ${reports.join(", ")}\n`);
console.log(`${"Project".padEnd(26)} ${"Lines".padStart(6)}`.padEnd(48) + "Branches");
const all = { hit: 0, lines: 0, branchesCovered: 0, branchesTotal: 0 };
for (const [project, sum] of [...totals].sort()) {
  console.log(row(project, sum));
  for (const field of Object.keys(all)) all[field] += sum[field];
}
console.log(row("TOTAL", all));

console.log("\nLines no test runs:");
for (const [file, numbers] of [...uncovered].sort()) {
  console.log(`  ${file.replace(/^.*?[\\/]src[\\/]/, "src/")}: ${numbers.sort((a, b) => a - b).join(", ")}`);
}
