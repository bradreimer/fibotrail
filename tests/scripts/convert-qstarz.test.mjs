// Runs scripts/convert-qstarz.sh with a stand-in gpsbabel, so no real logger or GPSBabel is
// needed. See docs/specs/gps-trails.md#gpsbabel-helper.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import {
  chmodSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  readFileSync,
  readdirSync,
  writeFileSync,
} from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { describe, it } from "node:test";
import { fileURLToPath } from "node:url";

const script = fileURLToPath(
  new URL("../../scripts/convert-qstarz.sh", import.meta.url),
);

// The stand-in records its arguments, one call a line. Reading the logger, it writes a track with
// points on two UTC days, after a metadata time on a third day. Cutting a day, it writes that day.
const STAND_IN = `#!/usr/bin/env bash
set -euo pipefail
printf '%s\\n' "$*" >> "$CALLS"
out=""; start=""; previous=""
for argument in "$@"; do
  [ "$previous" = "-F" ] && out="$argument"
  case "$argument" in track,start=*) start="\${argument#track,start=}"; start="\${start%%,*}" ;; esac
  previous="$argument"
done
if [ -z "$start" ]; then
  cat > "$out" <<'GPX'
<?xml version="1.0" encoding="UTF-8"?>
<gpx version="1.1" creator="GPSBabel">
<metadata>
<time>2027-03-20T08:00:00Z</time>
</metadata>
<trk><trkseg>
<trkpt lat="28.4" lon="-81.55">
  <time>2027-03-15T14:00:00Z</time>
</trkpt>
<trkpt lat="28.41" lon="-81.55">
  <time>2027-03-15T23:59:00Z</time>
</trkpt>
<trkpt lat="28.42" lon="-81.55">
  <time>2027-03-16T00:01:00Z</time>
</trkpt>
</trkseg></trk>
</gpx>
GPX
else
  printf 'day %s\\n' "\${start:0:8}" > "$out"
fi
`;

function setUp() {
  const root = mkdtempSync(join(tmpdir(), "convert-qstarz-"));
  const bin = join(root, "bin");
  const logger = join(root, "logger");
  const output = join(root, "out");
  mkdirSync(bin);
  mkdirSync(join(logger, "DATA"), { recursive: true });
  writeFileSync(join(logger, "DATA", "20270315.BIN"), "raw");
  writeFileSync(join(logger, "DATA", "20270316.bin"), "raw");
  writeFileSync(join(logger, "README.TXT"), "not a log");
  const gpsbabel = join(bin, "gpsbabel");
  writeFileSync(gpsbabel, STAND_IN);
  chmodSync(gpsbabel, 0o755);
  const calls = join(root, "calls.txt");
  const run = (...args) =>
    spawnSync("bash", [script, ...args], {
      encoding: "utf8",
      env: { ...process.env, GPSBABEL: gpsbabel, CALLS: calls },
    });
  const callLines = () =>
    existsSync(calls) ? readFileSync(calls, "utf8").trim().split("\n") : [];
  return { logger, output, run, callLines };
}

describe("convert-qstarz.sh", () => {
  it("reads every log file with the BL-1000 format and writes one GPX 1.1 file for each UTC day", () => {
    const { logger, output, run, callLines } = setUp();

    const result = run(logger, output);

    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(readdirSync(output).sort(), [
      "2027-03-15.gpx",
      "2027-03-16.gpx",
    ]);
    assert.equal(
      readFileSync(join(output, "2027-03-16.gpx"), "utf8"),
      "day 20270316\n",
    );
    const [read, ...days] = callLines();
    assert.match(
      read,
      /^-t -i qstarz_bl-1000 -f \S+20270315\.BIN -f \S+20270316\.bin -x track,merge -o gpx,gpxver=1\.1 -F \S+all\.gpx$/,
    );
    assert.equal(days.length, 2);
    assert.match(
      days[0],
      /-t -i gpx -f \S+all\.gpx -x track,start=20270315000000,stop=20270315235959 -o gpx,gpxver=1\.1 -F \S+\.2027-03-15\.gpx\.part$/,
    );
  });

  it("leaves an existing day file alone without --force, and replaces it with --force", () => {
    const { logger, output, run, callLines } = setUp();
    assert.equal(run(logger, output).status, 0);
    writeFileSync(join(output, "2027-03-15.gpx"), "kept");

    const again = run(logger, output);

    assert.equal(again.status, 0, again.stderr);
    assert.match(
      again.stdout,
      /Skipped 2027-03-15\.gpx: it already exists\. Use --force to replace it\./,
    );
    assert.match(again.stdout, /Done: 0 written, 2 skipped\./);
    assert.equal(readFileSync(join(output, "2027-03-15.gpx"), "utf8"), "kept");
    assert.equal(callLines().length, 3 + 1);

    const forced = run("--force", logger, output);

    assert.equal(forced.status, 0, forced.stderr);
    assert.equal(
      readFileSync(join(output, "2027-03-15.gpx"), "utf8"),
      "day 20270315\n",
    );
    assert.deepEqual(readdirSync(output).sort(), [
      "2027-03-15.gpx",
      "2027-03-16.gpx",
    ]);
  });

  it("says how to install GPSBabel when it is missing, and exits with an error", () => {
    const { logger, output } = setUp();

    const result = spawnSync("bash", [script, logger, output], {
      encoding: "utf8",
      env: { ...process.env, GPSBABEL: "gpsbabel-that-is-not-installed" },
    });

    assert.equal(result.status, 3);
    assert.match(result.stderr, /GPSBabel isn't installed/);
    assert.match(
      result.stderr,
      process.platform === "darwin"
        ? /brew install gpsbabel/
        : /apt install gpsbabel/,
    );
    assert.equal(existsSync(output), false);
  });

  it("refuses a folder with no log files, and a wrong command line", () => {
    const { output, run } = setUp();
    const empty = mkdtempSync(join(tmpdir(), "convert-qstarz-empty-"));

    assert.equal(run(empty, output).status, 1);
    assert.equal(run(empty).status, 2);
    assert.equal(run("--fast", empty, output).status, 2);
  });
});
