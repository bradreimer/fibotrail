# ADR-026: A watched folder is a read-only mount, scanned by hash

## Status

Accepted

## Context

The [watched folder](../specs/gps-trails.md#watched-folder) lets you drop GPX files into a folder
instead of uploading each one from a trip page. The container runs read-only, except `/data` and a
small `/tmp` ([ADR-006](ADR-006-one-container-on-the-immich-network.md)). Until now, Fibotrail had
no work that runs on its own schedule, and every change came from a request or a scan you started.

Three questions needed answers: where the folder lives, how Fibotrail notices new files, and how it
knows a file it has seen before.

## Decision

- **A separate, read-only mount at `/import`.** It's optional. When it's missing, the feature is
  off and nothing is logged. Fibotrail never writes, moves, or deletes there, so your folder stays
  yours, and `/data` stays the only folder to back up.
- **A background service lists the folder every 60 seconds**, and once when the server starts. File
  system events aren't reliable across Docker mounts, especially from a network share. One scan
  runs at a time.
- **A file is known by the SHA-256 of its bytes**, not its name. A `trail_import` row per hash holds
  where it was last seen, its summary, and your choice. A renamed, moved, or copied file isn't
  offered again, and a file whose bytes match a kept trail is recorded as added.
- **Nothing is added without your tap.** The scan only records and suggests. Adding goes through the
  same path as an upload ([ADR-024](ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md)),
  so the kept copy in `/data/trails/` is the source of truth, and the file in `/import` can go.

## Alternatives considered

- **A folder inside `/data`.** No new mount. Set aside because Fibotrail would own the folder, and
  people would back up their dropped files with the database.
- **Watching for file system events.** Instant. Set aside because events from a bind mount or a
  network share are unreliable, and a minute's delay doesn't matter for a trip that's over.
- **Knowing a file by its name or path.** Simpler. Set aside because a logger names files by date,
  people rename and reorganize folders, and a copy would be offered twice.
- **Adding a file to the trip it overlaps, without asking.** Fewer taps. Set aside because a trail
  between two trips, or from a day at home, would land on the wrong trip without you seeing it
  ([ADR-002](ADR-002-decisions-are-stored-separately-from-detected-data.md)).

## Consequences

- The compose file and `.env.example` gain an optional, commented `/import` mount and
  `TRAIL_IMPORT_DIR`.
- The server lists the folder and hashes each new file once a minute. Every file is hashed on each
  scan, because a hash is how a seen file is recognized. Not measured yet: the cost for a folder of
  thousands of files on a network share.
- A file that is half copied when a scan runs may be recorded with a parser error. It can be ignored
  and dropped in again; a complete copy has another hash, so it's offered.
