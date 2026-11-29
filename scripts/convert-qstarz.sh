#!/usr/bin/env bash
# Converts the log files of a Qstarz BL-1000ST GPS logger into GPX files that Fibotrail reads: one
# file for each UTC day, named YYYY-MM-DD.gpx. It runs on your computer, not in the container, and
# reads and writes local files only. See docs/specs/gps-trails.md#gpsbabel-helper.
#
# Usage: scripts/convert-qstarz.sh [--force] <logger folder> <output folder>
#
# Point the output folder at the folder mounted as /import to have the files offered in the inbox.
# An existing day file is left alone unless --force is given.

set -euo pipefail

# The GPSBabel input format of the logger, and the names of its log files. Open question 1 of
# docs/specs/gps-trails.md: both still need a check against a real BL-1000ST file.
INPUT_FORMAT="qstarz_bl-1000"
LOG_FILES="*.bin"

# The GPSBabel program. A test sets this to a stand-in.
GPSBABEL="${GPSBABEL:-gpsbabel}"

usage() {
  echo "Usage: $0 [--force] <logger folder> <output folder>" >&2
  exit 2
}

force=false
folders=()
for argument in "$@"; do
  case "$argument" in
    --force) force=true ;;
    -h | --help) usage ;;
    -*) echo "Unknown option: $argument" >&2; usage ;;
    *) folders+=("$argument") ;;
  esac
done
[ "${#folders[@]}" -eq 2 ] || usage
input="${folders[0]}"
output="${folders[1]}"

if ! command -v "$GPSBABEL" >/dev/null 2>&1; then
  echo "GPSBabel isn't installed. Install it, then run this again:" >&2
  if [ "$(uname -s)" = "Darwin" ]; then
    echo "  brew install gpsbabel" >&2
  else
    echo "  sudo apt install gpsbabel" >&2
  fi
  exit 3
fi

if [ ! -d "$input" ]; then
  echo "The logger folder $input doesn't exist." >&2
  exit 1
fi

logs=()
while IFS= read -r -d '' file; do
  logs+=("$file")
done < <(find "$input" -type f -iname "$LOG_FILES" -print0 | sort -z)
if [ "${#logs[@]}" -eq 0 ]; then
  echo "No log files ($LOG_FILES) are in $input." >&2
  exit 1
fi

mkdir -p "$output"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# 1. Every log file into one track, sorted by time.
sources=()
for file in "${logs[@]}"; do
  sources+=(-f "$file")
done
"$GPSBABEL" -t -i "$INPUT_FORMAT" "${sources[@]}" -x track,merge -o gpx,gpxver=1.1 -F "$work/all.gpx"

# 2. The UTC days that have a track point. The file's own <metadata><time> isn't a point.
days="$(awk '
  /<trkpt/ { inside = 1 }
  inside && match($0, /<time>[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]/) { print substr($0, RSTART + 6, 10) }
  /<\/trkpt>/ { inside = 0 }
' "$work/all.gpx" | sort -u)"
if [ -z "$days" ]; then
  echo "The log files have no track points with a time." >&2
  exit 1
fi

# 3. One file for each day. A file is written under a hidden name first, so the watched folder
#    never reads half a file.
written=0
skipped=0
for day in $days; do
  target="$output/$day.gpx"
  if [ -e "$target" ] && [ "$force" = false ]; then
    echo "Skipped $day.gpx: it already exists. Use --force to replace it."
    skipped=$((skipped + 1))
    continue
  fi
  compact="${day//-/}"
  part="$output/.$day.gpx.part"
  "$GPSBABEL" -t -i gpx -f "$work/all.gpx" -x "track,start=${compact}000000,stop=${compact}235959" \
    -o gpx,gpxver=1.1 -F "$part"
  mv -f "$part" "$target"
  echo "Wrote $day.gpx"
  written=$((written + 1))
done

echo "Done: $written written, $skipped skipped."
