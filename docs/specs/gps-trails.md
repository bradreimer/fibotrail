# GPS trails

Tracking issue: [#193](https://github.com/bradreimer/fibotrail/issues/193).

## Purpose

This spec defines how a GPS trail from a logger is added to a trip and drawn on its map. The trip
page today draws a photo route: straight lines between the stops where photos were taken. A
logger, such as the Qstarz BL-1000ST, records a point every few seconds, so its trail shows where
you actually went.

This spec covers phase 1 of the GPS trail design (upload, validation, storage, and display) and
phase 2 (photo alignment: each photo placed on the trail by the time it was taken), and the
watched folder, the GPSBabel helper, and per-day playback of phase 3, and the time in each park
the distance walked, and the heat map of where you lingered of phase 4.

## User story

As a person who carries a GPS logger on vacation, I want to add the logger's GPX trail to a trip
Fibotrail already found, so that the trip map shows where I actually went, not only the straight
lines between photo stops. And I want my photos placed along the trail by the time I took
them, so that I can see where each photo was taken, including photos my camera didn't tag with a
location.

## Goals

- Add one or more GPX files to an existing trip.
- Draw each trail on the trip's route map, together with the photo stops.
- Keep the original file untouched as the source of truth.
- Work on a phone and an iPad, not only on a desktop.
- Keep trail coordinates inside Fibotrail.
- Show where each photo was taken on the trail, using only the photo's time.

## Non-goals

- Reading the logger's raw files. You convert them to GPX with GPSBabel first.
- Using a position estimated from a trail anywhere but the trip page and its viewer: not in
  stops, distance, parks, the life map, or detection. See
  [ADR-025](../adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md).
- An offset for each photo or each camera. A trail has one offset.
- Adding a trail from the watched folder without your tap.
- Playback across several days at once, speeds other than 1×, 2×, and 4×, and exporting a
  playback as a video or GIF.
- Running GPSBabel inside the container, other logger brands, and copying files off the microSD
  card.
- A heat map across all trips, such as on the life map, naming places with an outside geocoder,
  and choosing the grid size.
- Step counts, calories, a setting for the walking speeds, and walking totals in Insights or the
  MCP server.
- Time in areas that aren't parks, time in each land or ride, and park times in Insights,
  Collections, or the MCP server.
- Live tracking, real-time sync, and editing track points.
- Writing an estimated location back to Immich. That would break
  [ADR-001](../adr/ADR-001-immich-is-read-only.md) and needs its own ADR first.

## Requirements

### Workflow

1. You carry a GPS logger during a trip.
2. At home, you copy the log files from the logger's microSD card to a computer.
3. You convert them to GPX with GPSBabel and its Qstarz BL-1000 input format.
4. In Fibotrail, you open the trip and choose **Add GPS trail**.
5. You pick the GPX file. On iOS, the picker opens the Files app.
6. Fibotrail checks the file and shows a preview: the dates covered, the distance, and the number
   of points.
7. When the trail's dates don't overlap the trip's dates, the preview shows a warning. You can
   still add it.
8. You choose **Add trail**. The trail appears on the trip page.

### Parsing

- Parsing is a pure function in its own C# project, `Fibotrail.Trails`, so it can be tested with
  plain files and no running server.
- It reads GPX 1.0 and 1.1. It reads tracks and track segments, ignores waypoints, and reads routes
  only when the file has no track.
- Each point has a UTC time, a latitude, a longitude, and an optional elevation. A point with no
  time, or at 0, 0, is skipped.
- A file that isn't well-formed GPX, or that has no usable point, is refused.

### Summary

| Value | Rule |
| --- | --- |
| Start and end | The first and last point times, in UTC |
| Distance | The sum of the great-circle distances between consecutive points in a segment, in kilometers |
| Moving time | The sum of the intervals between consecutive points where the speed is above 1 km/h |
| Points | The number of usable points |

- Dates are shown in the device's time zone. A trip's days are local, and Fibotrail doesn't store
  the trip's time zone, so the server returns UTC times and the browser converts them.
- A trail overlaps its trip when its time span shares a moment with the trip's days, with 14 hours
  allowed either side for the trip's unknown time zone. Without the allowance, a walk on the
  trip's last evening in Tokyo would look like the next day.

### Gaps

- Two consecutive points more than 5 minutes or 1 km apart start a new segment.
- The map draws each segment as its own line, and never draws a line across a gap.
- Distance and moving time don't count the step across a gap.

### Storage

- The uploaded file is kept byte for byte at `/data/trails/<random name>.gpx`. The name you picked
  is stored as text only, without any folder, so it never becomes part of a path.
- A `trail` table holds the trip's decision, the original file name, the start and end, the
  distance, the moving time, the point count, and the simplified line for display.
- A trail belongs to the trip's decision, not to the trip row, so it survives a rescan and follows
  the trip when its fingerprint moves
  ([ADR-024](../adr/ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md),
  [ADR-010](../adr/ADR-010-stops-and-routes-are-stored-with-the-trip.md)). Adding a trail to a
  trip with no decision creates one with no choice in it, as a rename does.
- Removing a trail deletes its row and its file.

### Display

- The trail is a 3 px line under the photo route and the pins, in Deep Ocean in light mode and
  Golden Gold in dark mode, so it differs from the Trail Teal photo route.
- For display, each trail is simplified with Douglas–Peucker to about 5 m, and the tolerance is
  doubled until the trail has no more than 5,000 points. A trail of more than 20,000 points is
  first thinned to evenly spaced points, because Douglas–Peucker is slow on a long, jagged track.
  Storage keeps every point.
- The map opens fitted to the photo route and the trails together.
- A caption under the map says "GPS trail: the path your logger recorded."
- A **GPS trails** section under the stat tiles lists each trail's file name, dates, and
  distance, with **Remove**, and has the **Add GPS trail** button. With no trail, it says "No GPS
  trail yet."

### API

- A file is sent as the raw request body, with its name in the `name` query parameter, and the
  anti-forgery token in the `X-CSRF-Token` header like every change.
- `POST /api/trips/{id}/trails/preview` checks the file and returns the summary and whether it
  overlaps the trip, without saving.
- `POST /api/trips/{id}/trails` checks and saves the file, and returns the trail.
- `GET /api/trips/{id}/trails` returns the trip's trails with their simplified lines.
- `DELETE /api/trips/{id}/trails/{trailId}` removes a trail.
- An upload over 50 MB is refused with 413. A file that isn't usable GPX is refused with 400 and a
  plain message.

### Photo alignment

Tracking issue: [#201](https://github.com/bradreimer/fibotrail/issues/201).

```
photo local time ──(− offset)──▶ UTC moment ──▶ the trail's two points around it ──▶ position
                                                 │
                                                 └── in a gap, or before or after the trail ──▶ outside
```

- **The offset.** A trail's points are in UTC, and Fibotrail keeps only each photo's local
  wall-clock time. Immich has no time zone for 61% of photos
  ([immich-api-findings.md](../knowledge/immich-api-findings.md#1-local-capture-time-and-time-zone)),
  and camera clocks drift. So each trail has one offset, in whole minutes: photo local time = trail
  UTC time + offset. It covers both the time zone and the camera clock.
- **Aligning a photo.** The photo's local time minus the offset is a UTC moment. When the moment
  lies inside a segment of the trail, the photo's trail position is interpolated between the two
  points either side, in proportion to the time. When it falls in a gap between segments, or
  before or after the trail, the photo is **outside** the trail and has no trail position.
- **Estimating the offset.** Fibotrail tries every offset from −14 hours to +14 hours, a minute
  apart. For each, it aligns the photos that have a position of their own, and measures how far
  each is from its trail position. The best offset has the most photos within 200 m of their trail
  position. A tie goes to the smaller median distance of the photos that land on the trail, then
  to the offset nearer 0. The count comes first because a wrong offset can put 3 photos close by
  chance. There is no estimate when fewer than 3 photos land within 200 m, or when the best median
  is over 500 m. Then the offset is 0, marked "not estimated". At most 500 placed photos are used,
  evenly spaced in time.
- **Your offset wins.** **Adjust time** saves an offset you choose, and it is never replaced by an
  estimate. **Use estimate** removes it. The offset you chose is stored on the trail row. The
  estimate isn't stored. It's worked out when the trip page asks, so it follows the trip's photos
  after a rescan.
- **On the map.** Each photo with a trail position is a small dot on the trail, over the trail line
  and under the stop pins, in Sunset Coral. A photo with no position of its own is a hollow dot,
  and its label says "Estimated from the GPS trail". Tapping a dot opens the photo viewer on that
  photo. A photo with a position of its own still counts at that position everywhere else.
- **In the viewer.** A photo with no position of its own, but a trail position, shows the trail
  position on the viewer's small map, with the line "Estimated from the GPS trail".
- **In the trail list.** Each trail shows its offset, such as "Camera time: trail + 5 h 00 min
  (estimated)", "(set by you)", or "(not estimated)". A line under the list gives the photos that
  fall outside every trail, such as "12 photos are outside the trails' times." Nothing is shown
  when every photo is on a trail.
- **The Adjust time sheet.** It shows the offset, with buttons for −1 h, −1 min, +1 min, and +1 h,
  and a live line such as "38 of 52 photos land on this trail." Each change asks the server again,
  without saving. **Save** stores the offset, **Use estimate** removes yours, and **Cancel** keeps
  what was there. When there's no estimate, the sheet says "Fibotrail couldn't estimate the time.
  Set it so the photos land where you took them."

#### Alignment API

- `GET /api/trips/{id}/trails/alignment` returns, for each trail of the trip, its offset, where the
  offset came from (`you`, `estimated`, or `none`), and each trip photo in time order with its
  trail position or none. It also returns the IDs of the photos outside every trail.
- `?trailId=<id>&offsetMinutes=<n>` returns the same with a trial offset for one trail, without
  saving. The Adjust time sheet uses it.
- `PUT /api/trips/{id}/trails/{trailId}/offset` with `{ "minutes": 300 }` saves your offset, and
  `{ "minutes": null }` removes it. An offset outside −14 h to +14 h is refused with 400.
- The trail's full points are read from its kept file. The server keeps the last 8 files it read in
  memory, so the trip page doesn't read a file again for every request.

### Watched folder

Tracking issue: [#213](https://github.com/bradreimer/fibotrail/issues/213).

```
host folder ──(read-only mount)──▶ /import ──every 60 s──▶ new file? ──▶ Inbox: GPS trails
                                                                      │       │
                                                     same SHA-256 seen before ─┘  Add to trip ──▶ /data/trails
```

- **The folder.** An optional read-only mount at `/import`, set with `TRAIL_IMPORT_DIR`
  ([ADR-026](../adr/ADR-026-a-watched-folder-is-a-read-only-mount-scanned-by-hash.md)). When the
  folder doesn't exist, the feature is off: the Inbox shows nothing for it, and the server logs
  nothing about it. The container stays read-only except `/data` and `/tmp`
  ([ADR-006](../adr/ADR-006-one-container-on-the-immich-network.md)).
- **Reading.** A background service lists the folder when the server starts and then every 60
  seconds, because file system events aren't reliable across Docker mounts. It reads files that end
  in `.gpx`, in any letter case, in the folder and its subfolders. Fibotrail never writes, moves,
  or deletes anything there.
- **Once per file.** A file is known by the SHA-256 of its bytes. A `trail_import` row holds the
  hash, the file's path in the folder, its summary or the reason it can't be used, and its state:
  waiting, added, or ignored. A file that is renamed, moved, or copied isn't offered again. A file
  whose bytes match a trail you already added from a trip page is recorded as added and never
  offered.
- **The suggested trip.** The added trip whose days overlap the trail's time span the most, with
  the 14-hour allowance of the date check above. A tie goes to the trip that starts first. With no
  overlap, there's no suggestion.
- **In the Inbox.** A **GPS trails** section above the tabs lists each waiting file: its name,
  dates, distance, and the suggested trip. **Add to trip** adds it to the suggested trip, **Choose
  trip** opens a list of your trips, and **Ignore** hides it for good. A file that can't be used
  shows its plain reason and **Ignore**. The section is hidden when nothing is waiting.
- **Adding.** Fibotrail reads the file again, checks its hash, and adds it the same way as an
  upload, so the kept copy in `/data/trails/` is byte for byte the same. When the file has been
  moved, Fibotrail finds it by its hash. When it's gone from the folder, the Inbox says so.
- **The API.** `GET /api/trail-imports` returns whether the folder is on and the waiting files.
  `POST /api/trail-imports/{id}/add` with `{ "tripId": 7 }` adds one, and
  `POST /api/trail-imports/{id}/ignore` ignores one.

### GPSBabel helper

Tracking issue: [#214](https://github.com/bradreimer/fibotrail/issues/214).

```
logger folder/*.bin ──gpsbabel -i qstarz_bl-1000, track merge──▶ one track, sorted by time
                    ──for each UTC day with a point──▶ gpsbabel track start/stop ──▶ YYYY-MM-DD.gpx
```

- **The script.** `scripts/convert-qstarz.sh [--force] <logger folder> <output folder>`, for
  macOS and Linux. It runs on your computer, not in the container, so the image stays small and
  read-only ([ADR-006](../adr/ADR-006-one-container-on-the-immich-network.md)). It reads and
  writes local files only, with no network and no secrets.
- **GPSBabel.** When `gpsbabel` isn't on the `PATH`, the script exits with code 3 and prints
  `brew install gpsbabel` on macOS or `sudo apt install gpsbabel` elsewhere.
- **Reading.** Every file that matches `*.bin`, in any letter case and any subfolder, is read in
  name order with `gpsbabel -t -i qstarz_bl-1000`, merged into one track sorted by time
  (`-x track,merge`), and written as GPX 1.1. The format and the file pattern are variables at the
  top of the script, so another logger is a small change. Both still need a check against a real
  BL-1000ST file: see open question 1.
- **One file a day.** The days are the UTC dates of the track points, not the file's own metadata
  time. Each day is cut with `-x track,start=YYYYMMDD000000,stop=YYYYMMDD235959` into
  `YYYY-MM-DD.gpx`. A day file is written under a hidden `.YYYY-MM-DD.gpx.part` name first, then
  renamed, so the watched folder never reads half a file.
- **Twice.** An existing day file is left alone, with "Skipped 2027-03-15.gpx: it already exists.
  Use --force to replace it." `--force` replaces it.
- **With the watched folder.** An output folder that is mounted as `/import` makes the files
  appear in the Inbox. Otherwise, you add them from the trip page.
- **Checks.** `./scripts/check.sh` runs `shellcheck` on every script, and a test that runs this
  one with a stand-in `gpsbabel` and checks its arguments, its file names, and `--force`.

### Days and playback

Tracking issue: [#215](https://github.com/bradreimer/fibotrail/issues/215).

```
trail points (UTC) ──+ each trail's offset──▶ local time ──local date──▶ days (cut at local midnight)
                                                                         │
Day chip ──▶ GET …/trails/days/{date} ──▶ that day's line (≤ 5,000 points, each with its time) + photos
                                           │
                      Play (1 h per 10 s × speed) or the scrubber ──▶ dot on the map, photos passed
```

- **Days.** A day is a local day: each trail point's UTC time plus its trail's offset from photo
  alignment (yours, else the estimate, else 0). A segment that crosses local midnight is cut
  there. A day is numbered from the trip's first day, so it matches the photo days of the trip
  page. A day outside the trip's dates, within the 14-hour allowance, is labeled with its date,
  such as "Mar 19".
- **Day chips.** Above the map, a row of chips: **All days**, then **Day 1**, **Day 2**, and so
  on, one for each day with trail points. A day with no point has no chip, and a trip with no
  trail has no chips. Picking a day shows only that day's trail segments and photo dots, hides
  the photo route and the stop pins, and fits the map to the day. **All days** goes back.
- **Playback.** With a day picked, **Play** moves a coral dot along the trail at one hour of the
  day every 10 seconds, with **2×** and **4×**. It starts at the day's first point and stops at
  its last. **Pause** stops it. Between two points the dot is placed in proportion to the time,
  and in a gap between segments it waits at the last point before the gap. Each photo the dot has
  passed shows as a thumbnail in a strip under the map, and tapping one opens the viewer on it.
- **The scrubber.** A slider for the time of day, a minute a step, from the day's first point to
  its last, sits under the map whenever a day is picked. It moves the dot, pauses playback, works
  with the arrow keys, and gives a screen reader the time, such as "2:35 PM".
- **Reduced motion.** With reduced motion on, **Play** and the speeds aren't shown, and the
  scrubber moves the dot.
- **Computed, never stored.** The days and a day's line are worked out on each request from the
  kept files, like the alignment
  ([ADR-025](../adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)). A day's line
  goes only to your own browser, like the trail line
  ([ADR-024](../adr/ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md)).

#### Days API

- `GET /api/trips/{id}/trails/days` returns each day with trail points, in date order: its date,
  its day number or null, and its point count.
- `GET /api/trips/{id}/trails/days/{date}` returns that day's segments, simplified as the trail
  line is to no more than 5,000 points in all, each point with its local time, and the day's
  aligned photos in time order. A date with no trail point, or an unknown trip, is 404.

### Time in each park

Tracking issue: [#216](https://github.com/bradreimer/fibotrail/issues/216).

```
segment: p1 ──step── p2 ──step── p3 ──step── p4      park of each point: A A A ─ (none)
                counts      counts     doesn't count: it leaves the park
```

- **The rule.** `ParkTimes.Measure` in `Fibotrail.Trails` is a pure function of the trail's
  segments, each trail's offset, and a park lookup. A step between two consecutive points of a
  segment counts toward a park when both points are in that park. A step that leaves or enters a
  park doesn't count, and a step across a gap is never a step, because segments are split there.
- **In a park.** "In a park" is what `ParkLookup.Find` says, the same rule as for photos: inside
  the boundary or within its 50 m buffer, with the nearer park winning
  ([collections.md](collections.md#boundaries)).
- **Days.** Each step is placed on its local day, using the trail's offset from photo alignment.
  A step across local midnight is split between the two days.
- **On the trip page.** Each park in the **Parks** list with trail time gains it, such as "Magic
  Kingdom · 9 h 20 min over 2 days", or "EPCOT · 3 h 00 min" for one day, with a second caption,
  "Time from the GPS trail". The source caption stays "From photos" or "Marked by you". A park
  with no trail time keeps its line. A park only on the trail, not visited by photos or marked,
  isn't added.
- **Computed, never stored.** The times are worked out when the trip page asks, from the kept
  files and the file cache, like the alignment
  ([ADR-025](../adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)). Park days still
  come from photos only ([ADR-013](../adr/ADR-013-park-days-are-derived-from-stored-photo-positions.md)),
  so Collections and Insights don't change when a trail is added.
- **The API.** Each park in `GET /api/trips/{id}` has `trailMinutes` and `trailDays`, both null
  without trail time in it.

### Distance walked

Tracking issue: [#217](https://github.com/bradreimer/fibotrail/issues/217).

| Step speed | Counts as |
| --- | --- |
| 1 km/h or less | Standing still: nothing |
| Above 1 km/h, up to 7 km/h | Walking |
| Above 7 km/h | A ride, a car, or a train: nothing |

- **The rule.** `WalkedDistance.ByDay` in `Fibotrail.Trails` is a pure function. A step between
  two consecutive points of a segment adds its great-circle distance when its speed is walking,
  by the table. A gap is never a step, because segments are split there. The 1 km/h floor is the
  same as for moving time.
- **Days.** Each step is placed on its local day, using its trail's offset from photo alignment.
  A step across local midnight is shared between the two days by time.
- **Two trails at once.** On one day, trails whose times overlap, such as a logger and a phone,
  form a group, and only the trail with the most points that day counts in each group. Walking
  isn't counted twice.
- **On the trip page.** A day heading in the photo timeline gains the distance when the trails
  have points that day, such as "Day 3 · Wed, Mar 17 · Orlando · 14.2 km walked". A day with no
  trail point keeps its heading. A **Walked** tile shows the total of every day of the trails,
  only for a trip with a trail. A distance walked always has one decimal. The **Distance** tile
  doesn't change.
- **Computed, never stored.** The distances are worked out when the trip page asks, from the kept
  files and the file cache, with the park times, so the offsets are worked out once
  ([ADR-025](../adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)).
- **The API.** Each day in `GET /api/trips/{id}` has `walkedKm`, null without a trail point that
  day, and the stats have `walkedKm`, null for a trip with no trail.

### Where you lingered

Tracking issue: [#218](https://github.com/bradreimer/fibotrail/issues/218).

```
step p1 → p2 (5 s) ──▶ cell of p1 += 5 s          grid: squares of about 50 m
cells by time ──▶ the 2,000 hottest ──▶ heatmap layer (off until the switch is on)
             └──▶ the 5 hottest, touching ones merged ──▶ Longest stops, named after the nearest stop
```

- **The rule.** `HeatGrid.Cells` in `Fibotrail.Trails` is a pure function. Each step between two
  consecutive points of a segment gives its time to the cell of its first point. A cell is 50 m
  north to south, and 50 m east to west at the latitude of the trip's first trail point. A gap is
  never a step, because segments are split there. The result is each cell's center and minutes,
  hottest first. It needs no offset, so the photo alignment doesn't run for it.
- **The cap.** The server returns at most 2,000 cells, the ones with the most time.
- **The map.** A **Where you lingered** switch under the trip map, shown only when a trail has
  time in it, turns on a MapLibre heatmap layer weighted by minutes, an hour counting fully, in
  Sunset Coral. It's off on first load, under the trail line and the photo dots, and the style
  still asks no other host for anything
  ([ADR-009](../adr/ADR-009-a-bundled-natural-earth-base-map.md)).
- **Longest stops.** Under the map, **Longest stops** lists the 5 hottest cells, with cells that
  touch at a side or a corner merged, longest first. Each shows its time, such as "1 h 00 min",
  and the name of the nearest trip stop within 1 km, or "Unnamed place". Each name is a button,
  so it works with a keyboard and a screen reader, and it centers the map on the place.
- **Computed, never stored.** The cells are worked out on request from the kept files, like the
  alignment ([ADR-025](../adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)), and
  go only to your own browser
  ([ADR-024](../adr/ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md)).
- **The API.** `GET /api/trips/{id}/trails/heat` returns the cells and the longest stops. A trip
  with no trail has none of either.

### Privacy

- Trail coordinates are never sent to an outside service.
- The map keeps the bundled base map of
  [ADR-009](../adr/ADR-009-a-bundled-natural-earth-base-map.md).
- The MCP server returns no trail data and no position estimated from a trail, per
  [ADR-018](../adr/ADR-018-an-mcp-server-answers-questions-with-coarse-read-only-data.md) and
  [ADR-023](../adr/ADR-023-the-mcp-server-may-return-a-trips-main-city.md).
- A position estimated from a trail is never written to Immich and never stored.

### States, accessibility, and iOS

- The sheet shows a progress state while the file uploads and a plain message when it's refused.
- The sheet and the trail list work with a keyboard and a screen reader.
- The sheet meets the table in
  [ADR-007](../adr/ADR-007-native-ios-feel-through-a-progressive-web-app.md).

## Acceptance criteria

- Uploading a valid GPX file shows a preview with its dates, distance, and point count, and **Add
  trail** draws it on the trip map.
- A file that isn't GPX, has no usable point, or is over 50 MB is refused with a plain message,
  and nothing is stored.
- The stored file is byte-for-byte identical to the uploaded one.
- A trail whose dates don't overlap the trip's dates shows a warning before it's saved, and can
  still be added.
- A trip can have more than one trail, and each one can be removed.
- A trail with a 10-minute gap is drawn as two separate lines.
- A trail of 100,000 points sends no more than 5,000 points to the browser.
- Trails survive a rescan and a container restart.
- With the default base map, adding and viewing a trail makes no request to a host other than
  Fibotrail.
- The sheet passes the ADR-007 run-through on an iPhone.
- For a test trip whose photos are 5 hours and 7 minutes ahead of the trail's UTC times, the
  estimate is +5 h 07 min, and the placed photos' median distance to the trail is under 100 m.
- A photo with no position, taken between two trail points, is a hollow dot at the interpolated
  point, labeled "Estimated from the GPS trail".
- A photo taken in a 10-minute gap of the trail, or before it starts, has no trail position and
  counts as outside.
- With fewer than 3 placed photos, the offset is 0 and marked "not estimated".
- Changing the offset in the sheet moves the count without saving. A saved offset survives a
  rescan and a restart, and **Use estimate** goes back to the estimate.
- A photo's stop, the trip's distance, and its parks don't change when a trail is added or its
  offset changes.
- The Adjust time sheet passes the ADR-007 run-through on an iPhone.
- With `/import` missing, the Inbox shows no GPS trails section.
- A GPX file dropped into `/import` appears in the Inbox within 2 minutes, with its dates,
  distance, and the trip whose dates it overlaps.
- **Add to trip** adds the trail, the trip map draws it, and the file in `/import` is unchanged.
- **Ignore** hides a file, and it doesn't come back after a restart or a rename.
- The same file in two subfolders is offered once.
- A malformed file shows the parser's plain message and can be ignored.

- With `gpsbabel` missing, `scripts/convert-qstarz.sh` exits with a non-zero code and prints the
  install command for the platform.
- With a folder of BL-1000ST log files, the script writes one GPX file for each UTC day, and each
  one adds to a trip without a parser error. Not yet run on real files.
- Running the script twice changes nothing without `--force`.
- The script passes `shellcheck`.

- A trip with trails on 4 days shows chips for **All days** and **Day 1** to **Day 4**, and a day
  with no trail points has no chip.
- Picking **Day 2** shows only that day's trail and photos, fitted on the map.
- **Play** moves the dot through the day at about 10 seconds an hour at 1×, and **Pause** stops
  it. Passing a photo shows its thumbnail, and tapping it opens the viewer on that photo.
- The scrubber moves the dot to the time it shows, and a screen reader reads the time.
- With reduced motion on, there's no **Play**, and the scrubber works.
- A day's response holds no more than 5,000 points.
- The day chips and controls pass the ADR-007 run-through on an iPhone.

- A trail that spends 3 hours inside the Magic Kingdom boundary and 1 hour outside shows "Magic
  Kingdom · 3 h 00 min", to within 1 minute.
- A 10-minute gap inside a park doesn't count.
- A trail that crosses from one park to the next counts each park only for the steps inside it.
- A park visited by photos but not on the trail keeps its line with no time.
- Park day counts in Collections and Insights don't change when a trail is added.
- The Parks list passes the ADR-007 run-through on an iPhone.

- A day with 5 km at 5 km/h and 20 km at 60 km/h shows "5.0 km walked".
- Standing still adds nothing, and a 10-minute gap adds nothing.
- A day with no trail points has no "walked" text in its heading.
- The **Walked** tile is the sum of the days, and it isn't shown for a trip with no trail.
- Two trails logged at the same time on one day count that day once.
- The **Distance** tile is unchanged.
- The tiles and headings pass the ADR-007 run-through on an iPhone.

- A trail with 1 hour at one spot and 10 minutes walking past another shows the first as the
  hottest cell and the first **Longest stops** entry, "1 h 00 min".
- Points inside a 10-minute gap add nothing.
- A trail of 100,000 points returns no more than 2,000 cells.
- The switch is off on first load, and turning it on shows the heatmap layer under the trail.
- **Longest stops** works with a keyboard and a screen reader, and names the nearest stop.
- The map style still asks no other host for anything.
- The switch and list pass the ADR-007 run-through on an iPhone.

## Open questions

1. The GPSBabel input format (`qstarz_bl-1000`), the log file pattern (`*.bin`), and the day cut
   in `scripts/convert-qstarz.sh` aren't confirmed with a real BL-1000ST file yet. Run the script
   once on real files, add one result to a trip, and record the command and the result here.
2. The 5-minute and 1 km gap thresholds are first guesses. Tune them with real files.
3. Should a trail upload also be possible from the command line, like other trip edits? Not in this
   phase.
4. Is a 500 m median the right limit for a good estimate? It's a first guess. Check it with real
   files and a phone's own GPS photos.
5. Should one trail have several offsets, for a trip across a daylight saving change or with two
   cameras? Not in this phase: the estimate picks the offset that fits most photos.
6. Is 7 km/h the right top speed for walking? It's a first guess that leaves out a slow tram and
   keeps a brisk walk. Check it with real logger files from a park day.
