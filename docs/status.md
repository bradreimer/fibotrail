# Current status

## Current milestone

Version 0.8.0 is the release after 0.7.0 (10 commits), tagged on `cfa9cf7`. The Games tab grows
to five daily games. **Fetch** flies a schnauzer along one of your trips to catch its photos
([#189](https://github.com/bradreimer/fibotrail/issues/189)), and **Stamps** is a daily logic
puzzle made from your trips ([#191](https://github.com/bradreimer/fibotrail/issues/191)). The games
play as one set: a progress ring ([#195](https://github.com/bradreimer/fibotrail/issues/195)),
**Share today** ([#196](https://github.com/bradreimer/fibotrail/issues/196)), and a shared end
screen with a next game link ([#197](https://github.com/bradreimer/fibotrail/issues/197)). A trip
can take a **GPS trail** from a GPX file
([#193](https://github.com/bradreimer/fibotrail/issues/193),
[ADR-024](adr/ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md)), and its
photos line up with the trail by time
([#201](https://github.com/bradreimer/fibotrail/issues/201),
[ADR-025](adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)). Settings shows the
version and git commit of the running image
([#206](https://github.com/bradreimer/fibotrail/issues/206)). The Docker build restores the new
`Fibotrail.Trails` project ([#204](https://github.com/bradreimer/fibotrail/issues/204)), and the
detection speed test measures CPU time
([#207](https://github.com/bradreimer/fibotrail/issues/207)). Version 0.7.0 added Slide, Pin, the
Timeline twists, and the MCP main city. The release workflow publishes
`ghcr.io/bradreimer/fibotrail:0.8.0` and `:latest`. See [roadmap.md](roadmap.md) and
[the releases](https://github.com/bradreimer/fibotrail/releases).

**What wasn't recorded before the tag:** `./scripts/check.sh` and CI pass on the tagged commit.
Fetch, Stamps, the daily set, GPS trails, photo alignment, and the About section are checked in
tests only, not yet on a phone, the maintainer's library, a real BL-1000ST file, or a real
container. The MCP connection steps still haven't been run against a real AI client (open question
1 of the [spec](specs/mcp-server.md)). The ADR-007 table lines for version 0.1 and the per-line
results of the accessibility checklist are also still unrecorded.

## Completed

- [#241](https://github.com/bradreimer/fibotrail/issues/241) **Pairs replaces Stamps**
  ([spec](specs/pairs-game.md)): 12 cards face down, two photos from each of six trips, ending in an
  album. Stamps and the timed-game stats are removed; stored results stay. Checked in tests and in
  Chromium with stand-in photos, not yet on a phone.
- [#237](https://github.com/bradreimer/fibotrail/issues/237) **The MCP server speaks revision
  2026-07-28** ([spec](specs/mcp-server.md#protocol-versions)). A modern client needs no
  `initialize`: each request names its version in `_meta`, and the `MCP-Protocol-Version`,
  `Mcp-Method`, and `Mcp-Name` headers must match the body, or the request gets 400. The new
  `server/discover` lists the five supported versions. Every modern result has `resultType` and
  the server's name, and the tool list and discover result carry a one-hour cache hint. Legacy
  clients, up to 2025-11-25, still open with `initialize` and see no change.
- [#229](https://github.com/bradreimer/fibotrail/issues/229) **Long numbers fit their stat tile**
  ([spec](specs/insights.md#requirements)). Each stat tile is a size container, and one
  `StatValue` component on Insights, Map, and the trip page gives the CSS an estimate of the
  value's width from the measured widths of the Fraunces glyphs. The font size is the smaller of
  `h2` and what fits. At 390 px in Chromium, "28,838" draws at 23.5 px and "1,234,567" at 16.3 px,
  both inside the tile, and "8" stays at 34 px. Checked in Chromium only, not yet on a phone.

- [#227](https://github.com/bradreimer/fibotrail/issues/227) **A README for users**
  ([spec](specs/project-organization.md#the-readme)). The README shows three phone screenshots of
  the maintainer's library, three features, one `docker run` install, how to stop and remove it,
  a Get started table, a Documentation table, credits, and the license. The operator material
  moved, intact, to [self-hosting.md](knowledge/self-hosting.md), and
  [readme-screenshots.md](knowledge/readme-screenshots.md) records how the screenshots were made.
  The install, stop, start, and remove commands were run against Immich 3.4.2. Running them found
  that the image has no default `IMMICH_URL` or `TZ`, so the install command sets `IMMICH_URL`, and
  the configuration table now says that only `.env.example` supplies those values.

- [#218](https://github.com/bradreimer/fibotrail/issues/218) **Where you lingered**
  ([spec](specs/gps-trails.md#where-you-lingered)). Each trail step gives its time to a cell of
  about 50 m, and the 2,000 hottest cells feed a MapLibre heatmap layer behind a **Where you
  lingered** switch, off on first load. **Longest stops** lists the 5 hottest cells, touching ones
  merged, with their time and the nearest trip stop within 1 km, and centers the map on one.
  Computed on request, never stored. Checked in tests only, not yet with a real trail or on a
  phone.

- [#217](https://github.com/bradreimer/fibotrail/issues/217) **Distance walked** each day from a
  GPS trail ([spec](specs/gps-trails.md#distance-walked)). A step counts as walking above 1 km/h
  and up to 7 km/h, split by local day with the trail's offset. Trails logged at the same time
  count once, with the one that has more points. Day headings read "… · 14.2 km walked", and a
  **Walked** tile shows the total for a trip with a trail. Computed on request with the park times,
  never stored. Checked in tests only, not yet with a real trail or on a phone.

- [#216](https://github.com/bradreimer/fibotrail/issues/216) **Time in each park** from a GPS trail
  ([spec](specs/gps-trails.md#time-in-each-park)). A step between two trail points counts toward
  a park when both points are in it, by the same park lookup as photos, split by local day with
  the trail's offset. The trip page's Parks list shows "Magic Kingdom · 9 h 20 min over 2 days".
  Computed on request, never stored, and park days still come from photos only. Checked with the
  real Magic Kingdom boundary in tests, not yet with a real trail or on a phone.

- [#215](https://github.com/bradreimer/fibotrail/issues/215) **Days and playback** on GPS trails
  ([spec](specs/gps-trails.md#days-and-playback)). Day chips above the trip map show one local
  day of the trails at a time, using each trail's offset, with that day's photos. **Play** moves a
  dot along the day at an hour every 10 seconds, with 2× and 4×, and a strip shows the photos it
  has passed. A scrubber reads the time of day. With reduced motion on, only the scrubber moves the
  dot. Two new routes give the days and one day's line of up to 5,000 points, computed on request.
  Checked in tests only, not yet on a phone.

- [#214](https://github.com/bradreimer/fibotrail/issues/214) **GPSBabel helper**
  ([spec](specs/gps-trails.md#gpsbabel-helper)), in part. `scripts/convert-qstarz.sh` turns a
  Qstarz logger's `*.bin` files into one GPX file for each UTC day, leaves existing files alone
  without `--force`, and says how to install GPSBabel when it's missing. `./scripts/check.sh` now
  runs `shellcheck` and a test of the script with a stand-in `gpsbabel`. What's left: one run on
  a real BL-1000ST file to confirm the format name and options (open question 1 of the spec).

- [#213](https://github.com/bradreimer/fibotrail/issues/213) A **watched folder** for GPX files
  ([spec](specs/gps-trails.md#watched-folder)). Mount a folder read-only at `/import`, and every
  60 seconds Fibotrail records each new `.gpx` file there, known by the SHA-256 of its bytes. The
  Inbox shows each waiting file with its dates, distance, and the added trip it overlaps most, with
  **Add to trip**, **Choose trip**, and **Ignore**. Nothing is added without your tap, and the
  folder is never written. A renamed or copied file isn't offered again, and a file that a trip
  already has isn't offered. With no folder, the feature is off. Checked in tests only, not yet
  with a real Docker mount or on a phone.

- [#211](https://github.com/bradreimer/fibotrail/issues/211) **Image build on every pull request**
  ([spec](specs/quality-gates.md#the-image-build)). CI has a second job that builds
  `docker/Dockerfile` for amd64 with the GitHub Actions cache and pushes nothing, so a broken
  Dockerfile fails the pull request instead of the publish after the merge (#204). An organization
  test keeps the job in `ci.yml`. The first run is on this change's pull request; its time isn't
  recorded yet.

- [#206](https://github.com/bradreimer/fibotrail/issues/206) **Version and commit in Settings**
  ([spec](specs/release.md#release-workflow)), in 0.8.0. The image now carries the full git commit in
  `FIBOTRAIL_COMMIT` and the `org.opencontainers.image.revision` label, from both workflows. A
  new **About** section in Settings reads `GET /api/version` and shows the version and the first
  7 characters of the commit, linked to GitHub. A build from source shows "Version dev" and "No
  commit recorded". Checked in tests only, not yet in a real container.

- [#201](https://github.com/bradreimer/fibotrail/issues/201) **Photo alignment** on GPS trails
  ([spec](specs/gps-trails.md#photo-alignment),
  [ADR-025](adr/ADR-025-a-position-from-a-trail-is-shown-and-never-stored.md)). Each trip photo is
  placed on a trail by its time, with one offset per trail for the time zone and the camera clock.
  The offset is estimated from photos that have a position of their own: the most photos within
  200 m, then the smallest median. **Adjust time** tries offsets live and saves yours, which an
  estimate never replaces. Photos show as dots on the trail, hollow when the trail gives their
  only position, and the viewer says "Estimated from the GPS trail". A trail position is never
  stored and never changes stops, distance, or parks. Checked in tests only, not yet with real
  logger files or on a phone.

- [#193](https://github.com/bradreimer/fibotrail/issues/193) **GPS trails** on the trip page
  ([spec](specs/gps-trails.md), [ADR-024](adr/ADR-024-a-gps-trail-is-a-kept-file-that-belongs-to-a-trips-decision.md)),
  in 0.8.0. **Add GPS trail** takes a GPX file, shows its dates, distance, and point count, and
  warns when its dates don't overlap the trip. The file is kept byte for byte in `trails/` in the
  data folder, and the row belongs to the trip's decision, so a trail survives a rescan. The map
  draws each trail under the photo route, split at gaps of 5 minutes or 1 km, with at most 5,000
  points a trail. A new `Fibotrail.Trails` project holds the parser and the rules. Checked in tests
  only, not yet with a real BL-1000ST file, on a phone, or in a real container. Photo alignment, a
  watched folder, and trail analytics are later work items.
- [#197](https://github.com/bradreimer/fibotrail/issues/197) A **shared end screen**
  ([spec](specs/daily-set.md#the-shared-end-screen)): every game ends with Share, the stats, and
  "Next game: Pin →", the first unplayed game in Games screen order, or "Back to Games". One shared
  `GameEnd` component, so games still never import each other (ADR-022). This finishes the daily
  set ([#194](https://github.com/bradreimer/fibotrail/issues/194)). Checked in tests only.
- [#196](https://github.com/bradreimer/fibotrail/issues/196) **Share today** on the Games screen
  ([spec](specs/daily-set.md#share-today)): one message with a summary line, then each played
  game's share text in Games screen order. Each result now keeps the share text the game showed, in
  a new `share` column of `game_result`, and `GET /api/games` returns today's. Results stored
  before the column have no text and are left out. Checked in tests only.
- [#195](https://github.com/bradreimer/fibotrail/issues/195) A **progress ring** on the Games
  screen ([spec](specs/daily-set.md#the-progress-ring)): "3 of 5 done today", then "All done for
  today ✨". A lost game counts as played, and only games both registries list count. Web only.
  Checked in tests and in Chromium with iPhone 13 emulation, light and dark.
- [#233](https://github.com/bradreimer/fibotrail/issues/233) A **Stamps** hint dims the rest of
  the board for 1.5 s (spec since removed), so your eye goes to the hint cell:
  600 ms held, then a 900 ms fade, with no fade under reduce motion. A tap, drag, arrow key, Undo,
  or new hint ends it at once. Web only. Checked in tests and in Chromium, light and dark, not yet
  on a phone.
- [#231](https://github.com/bradreimer/fibotrail/issues/231) **Stamps** cells are easier to see
  (spec since removed). A tap now rings the selected cell, not only keyboard
  focus. The selected and hint rings are two-tone, wider than the region borders, and reach 3:1 on
  all 8 region colors in both modes. The hint cell shows its answer faintly, and the hint line
  names the cell, such as "Stamp in row 3, column 5: …". Web only. Checked in tests and in
  Chromium, light and dark, not yet on a phone.
- [#191](https://github.com/bradreimer/fibotrail/issues/191) A **Stamps** game
  (spec since removed), in 0.8.0: a daily logic puzzle where each region is one of
  your trips. Place one stamp in each row, column, and trip, with no two touching. The board is
  6 by 6 on Monday and Tuesday, 7 by 7 from Wednesday to Friday, and 8 by 8 on the weekend, or
  smaller with fewer trips. A generator repairs random regions until there's one solution, then
  keeps the board only when five written logic rules reach it, which also power the hints. Over
  365 seeded days per size, every board passed, at most 200 attempts each. Tap, drag, Auto-✕,
  undo, a clock that pauses in the background, and resume the same day. The end is a passport page
  of the stamped photos. `game_result` gains a `seconds` column, and timed games show best and
  average times (since removed). Checked in tests and in Chromium with
  iPhone 13 emulation, not yet on a phone or the maintainer's library.
- [#189](https://github.com/bradreimer/fibotrail/issues/189) A **Fetch** game
  ([spec](specs/fetch-game.md)), an experiment in 0.8.0. A schnauzer flies one of your trips:
  8 gates follow the trip's photo latitudes, north up, and 8 treats are its photos, in up to 3
  runs. The physics uses integers only, so the browser and the server fly a run the same way; the
  browser sends tap ticks and the server grades them. It's drawn with Canvas 2D. Fetch lives in its
  own folders with one registry line on each side, so it can be removed in the steps the spec lists.
  Checked in tests only, not yet on a phone; the 250 px gap is a guess to revisit after play.
- [#183](https://github.com/bradreimer/fibotrail/issues/183) A **Pin** game
  ([spec](specs/pin-game.md)), in 0.7.0. One trip photo a day with a world map: tap
  where you took it. Each miss shows a band (50, 500, and 2,000 km edges), an arrow to one of 8
  compass points, and the distance; a pin within 50 km solves it, in up to 4 tries. The game
  library gains each photo's latitude and longitude, and only located photos are picked. The
  server grades every pin and stores the pins as the marks, so no new table is needed. A country
  and region list places a pin without the map. Tapping the end photo opens it in Immich, as in
  Timeline and Slide. Checked in tests only, not yet in a browser or on a phone.
- [#186](https://github.com/bradreimer/fibotrail/issues/186) The MCP server returns each trip's
  main city, in 0.7.0
  ([ADR-023](adr/ADR-023-the-mcp-server-may-return-a-trips-main-city.md)). `list_trips` and
  `get_trip` give `mainCity`, the same main place the trip card shows, and leave it out when no
  photo of the trip has a city. `list_trips` takes a `city` filter that matches the main city only.
  A new `City` kind is allowed on that one field, and a test fails on a city anywhere else, so no
  stop name or route reaches a result. The MCP screen adds "When was I last in Orlando?". Checked
  in tests only, not yet with a real client or the maintainer's library.
- [#181](https://github.com/bradreimer/fibotrail/issues/181) At the end of Timeline and Slide,
  tapping an answer photo opens it in Immich, in a new tab, in 0.7.0. The trip name
  still opens the trip page. The results send each photo's Immich address, built from
  `IMMICH_EXTERNAL_URL` as on the trip page; with that address empty, there's no Immich link.
  Checked in tests only, not yet on a phone.
- [#179](https://github.com/bradreimer/fibotrail/issues/179) A **Slide** game
  ([spec](specs/slide-game.md)), in 0.7.0. One trip photo a day, cut into a 3 by 3
  grid with the bottom-right tile removed and the other 8 shuffled into a start that can always be
  solved. You tap or drag tiles into the empty space; a drag follows the finger along one axis and
  snaps past 40% of a cell or on a flick, and springs back otherwise. When the photo is whole, it
  shows with the trip's name, dates, and place. The server replays the moves before it stores a
  result, and stores the moves as the marks, so no new table is needed. Checked in tests and in
  Chromium with touch emulation, not yet on a real iPhone.
- [#177](https://github.com/bradreimer/fibotrail/issues/177) Timeline has a twist for each day of
  the week ([spec](specs/timeline-game.md#daily-twists)), in 0.7.0. Monday and Thursday
  are Classic. Tuesday is Arrows: a card out of place says Earlier or Later. Wednesday is Neighbors:
  5 trips in a row by start date. Friday is Six cards. Saturday is One trip: 5 photos of one trip
  from 5 days. Sunday is Count only: a check says only how many are in place, with 6 tries. A twist
  the library can't support plays as Classic and says why. The share text names the twist. In a
  simulation of 3,000 random-guess games, Classic was solved by try 2 in 72% of games; the twists
  range from 41% (Six cards) to 3% (Count only) by try 2. Checked in tests only, not yet in real
  play.
- [#174](https://github.com/bradreimer/fibotrail/issues/174) Marking parks moved from the trip
  page to the command line ([spec](specs/collections.md#marking-a-park-by-hand)).
  `fibotrail trip parks <id> <park>...` marks parks, `--clear` removes them, and `--list` shows the
  ids. The trip page lists parks and has no **Mark parks visited** button.
  `PUT /api/trips/{id}/parks` and `GET /api/parks` are removed. Marks saved before stay. Checked
  in tests only, not yet against the maintainer's library.

- [#170](https://github.com/bradreimer/fibotrail/issues/170) Timeline tiles are large photos you
  drag ([spec](specs/timeline-game.md#playing)). A press and hold lifts a tile on a phone, a mouse
  drags at once, a swipe still scrolls, and the page scrolls while a tile is near its edge. Tiles show
  no trip name or number, and the puzzle route no longer sends trip names. At the end, each card shows
  its trip name and date and links to the trip page. Checked in tests and in Chromium with iPhone
  touch emulation, not yet on a real phone.
- [#169](https://github.com/bradreimer/fibotrail/issues/169) `ServerApp.cs` goes from 393 lines to
  25. Service registration, the middleware order, and the route list move to `Hosting/`. The
  sign-in screens move to `Auth/AuthRoutes.cs`, the two middleware functions become classes, and
  each startup task moves to its feature. Routes, status codes, headers, log lines, and the OpenAPI
  document don't change. New `MiddlewareTests` and `PipelineTests` add 15 tests. See "Where server
  code goes" in [web-app-development.md](knowledge/web-app-development.md).
- [#168](https://github.com/bradreimer/fibotrail/issues/168) A restart during trip detection no
  longer leaves trips stale. The scan run is "detecting" from its last page until detection
  commits, and a start resumes a "detecting" run by running detection alone, with no Immich reads.
  Detection was already one SQLite transaction, so a kill never damaged the `trip` table; the
  run was marked "completed" too early, so nothing ran detection again. A detection exception now
  fails the run with a plain message instead of vanishing. A server test pauses detection right
  before its commit, copies the database and WAL files as a kill leaves them, and starts a second
  server on the copy: `PRAGMA integrity_check` is ok, the trips match the rows before the crash,
  and the second server finds the new trip. Not yet checked with `docker kill` on a real container.
- [#166](https://github.com/bradreimer/fibotrail/issues/166) A **Games** tab with a daily
  **Timeline** game ([games spec](specs/games.md), [Timeline spec](specs/timeline-game.md),
  [ADR-022](adr/ADR-022-games-are-plug-in-modules-behind-a-games-api.md)). Timeline shows 5 photos
  from 5 added trips; you put them in date order in up to 4 tries. The server grades every try and
  keeps one result per day in a new `game_result` table, so played, win %, current and best streak,
  and tries are the same on every device. Share copies a grid of squares with no trip names. Games
  read only a game library built by `GameLibraryLoader`, and only the registries import a game, so
  a game is cheap to add or remove. Checked in tests only, not yet on a phone or the maintainer's
  library.
- [#164](https://github.com/bradreimer/fibotrail/issues/164) Collections show where you've been,
  not what's left ([spec](specs/collections.md#insights-screens)). An open collection reads
  "7 parks · 34 days · 9 trips" instead of "7 / 12 parks". The stamp book drops the progress ring
  and shows only the parks you visited, each with its last visit. Resort cards and stamps with no
  trips are gone, and "Not visited yet" no longer appears. `GET /api/collections/{id}` gains
  `lastVisit` for each place, and still returns the open totals for the MCP server. The change
  comes from a UX interview on 2026-11-19. Checked in tests only, not yet on a phone.
- [#161](https://github.com/bradreimer/fibotrail/issues/161) A photo rotated in Immich now shows
  rotated after a rescan ([spec](specs/immich-scanning.md#thumbnail-proxy)). The scan stores
  Immich's `thumbhash` for each photo. The image cache and the browser's `ETag` follow it, so a
  changed photo is fetched again, and the proxy asks Immich for the edited image. The first image
  requests after the upgrade fetch from Immich again, once, because the cache file names changed.
  Checked in tests only, not yet against a photo rotated in the maintainer's Immich.
- [#157](https://github.com/bradreimer/fibotrail/issues/157) Search on the Trips screen
  ([spec](specs/trip-library.md#search)). A search field above the grid finds trips by name,
  destination, year, country, city, park, resort, or collection, so "disney" finds every trip to a
  Disney park. `GET /api/trips` now returns `keywords` for each trip, worked out by the stats
  library, so search agrees with the collections. Filtering happens on the device, and every word
  of the search must match. The search stays in the address (`/trips?q=...`), so going back from a
  trip page keeps it. Checked in tests only, not yet on a phone.
- [#153](https://github.com/bradreimer/fibotrail/issues/153) Finer coasts and islands on the trip
  page maps. Decided in
  [ADR-020](adr/ADR-020-trip-page-maps-use-the-1-10-million-outline.md): the route map and the
  photo viewer map use the Natural Earth 1:10 million outline (3,661 KB, 921 KB gzipped), embedded
  in the image and loaded on first use. The Map tab, the home location step, and the server keep
  1:50 million. The [spec](specs/trip-page.md#route-map) is updated. The maps pick the outline
  with a `detail` setting, and each outline file is fetched once, when a map first asks for it.
  Checked in tests and the build. On 2026-11-18 the maintainer found pan and zoom on an iPhone good
  enough with 4,253 polygons, so the outline stays as the package ships it. The Friday Harbor check
  (a stop on San Juan Island drawn on land) wasn't run before the issue closed.
- [#151](https://github.com/bradreimer/fibotrail/issues/151) One **Insights** tab replaces the
  Collections and Stats tabs ([spec](specs/insights.md),
  [ADR-019](adr/ADR-019-insights-replaces-the-stats-and-collections-tabs.md)). It shows the six
  totals of the old Stats screen (trips, countries, cities, continents, days away, distance), then
  the collections. The tab bar holds Trips, Map, and Insights. The continent and country pages,
  Records, the Fibonacci spiral, and the season wheel are removed, on the web and the server,
  because the MCP server answers those questions. The totals moved from `GET /api/stats/summary`
  to `GET /api/insights/summary`, and the other `/api/stats/*` routes are gone. Collection pages
  moved from `/collections/...` to `/insights/...`, and old `/collections` and `/stats` addresses
  redirect. Checked in tests only, not yet on a phone.
- [#149](https://github.com/bradreimer/fibotrail/issues/149) An opened collection loads with a
  skeleton shaped like its content: a summary line, three resort rows, and a button. It replaces
  one 4:3 block that collapsed when the data arrived. The row height is an estimate (1.5 times the
  tap target), and it hasn't been measured against a real collection on a phone.
- [#143](https://github.com/bradreimer/fibotrail/issues/143) A read-only MCP server and an **MCP**
  screen
  ([ADR-018](adr/ADR-018-an-mcp-server-answers-questions-with-coarse-read-only-data.md),
  [spec](specs/mcp-server.md)). `/mcp` answers JSON-RPC over streamable HTTP with seven tools:
  `list_collections`, `collection_visits`, `list_countries`, `country_summary`, `list_trips`,
  `get_trip`, and `days_away`. "How many times have I been to a Disney park?" is one call to
  `collection_visits`. It is off until `MCP_TOKEN` is set (32 characters or more), checks the token
  in constant time, refuses a foreign `Origin`, and allows 60 requests a minute. A result holds only
  counts, dates, kilometers, IDs, and country, continent, collection, and park names, and a test
  walks every result type to keep it so. The new `Fibotrail.Mcp` project is pure, and its tools read
  the same stats library as the screens. The stats library gained `LastVisit` for parks and
  countries. The **MCP** screen (`/mcp-setup`, a tool in the top bar and the sidebar) shows how to
  turn the server on, the address, three ways to connect a client, and example questions that a test
  runs. Checked in tests only. The connection steps haven't been run against a real client yet
  (open question 1 of the spec), and the README privacy text now names the MCP exception.

- [#156](https://github.com/bradreimer/fibotrail/issues/156) `fibotrail trip pin <id> <photo>` and
  `unpin <photo>` repair a trip that detection left a photo out of. A pin is a decision that moves
  the photo to a day of the trip before the rules run (ADR-021). Asked for on 2026-11-18 to add one
  photo to trip 72. Checked in tests only, not yet run on the maintainer's library.

- [#155](https://github.com/bradreimer/fibotrail/issues/155) `fibotrail trip rename <id> <name>`
  renames any trip as a decision, so a rescan keeps the name. Found on the maintainer's library
  on 2026-11-18: `fibotrail join` kept the name of one joined trip, such as "Ontario, July 2010"
  for a trip that also covers Quebec, and the web rename needs a signed-in session. Checked in
  tests only, not yet run on the maintainer's library.

- [#144](https://github.com/bradreimer/fibotrail/issues/144) `fibotrail join` joins trips found
  from photos with no position (rules 3b and 4b), not only rule 3 trips. Found on the maintainer's
  library: trips 2 and 45, one Oregon Coast trip in July 2008, were a trip with GPS and a trip of
  1,449 photos with none, and the join was saved and changed nothing. A step after every rule now
  merges the trips that touch a joined range and rebuilds the merged trip from their photos
  ([ADR-016](adr/ADR-016-a-join-is-a-decision-over-a-range-of-days.md)). Checked in tests only,
  not yet run on the maintainer's library.

- [#140](https://github.com/bradreimer/fibotrail/issues/140) `fibotrail trip add` adds a trip by
  hand, for photos with no position that no rule can find. The trip is a decision in the new
  `manual_trip` table
  ([ADR-017](adr/ADR-017-a-manual-trip-is-a-decision-that-detection-builds-from-photos.md)). The
  motivating case is the 310 photos from 2005-07-31 to 2005-08-06, which Immich holds with no GPS
  and which rule 3b misses. Checked in tests only, not yet run on the maintainer's library.
- [#138](https://github.com/bradreimer/fibotrail/issues/138) A **Rescan everything** button in
  Settings, the button form of `fibotrail rescan`. It starts a full pass in the server through
  `POST /api/rescan`. Checked in tests only, not yet on a phone.
- [#136](https://github.com/bradreimer/fibotrail/issues/136) `fibotrail join` joins two trips that
  detection split by a pause of 3 days or more. The join is a decision in the new `trip_join`
  table ([ADR-016](adr/ADR-016-a-join-is-a-decision-over-a-range-of-days.md)), and it keeps the
  added status and name. Checked in tests only, not yet on the maintainer's library.
- [#131](https://github.com/bradreimer/fibotrail/issues/131) A back arrow on every detail page.
  A UX review of all 13 routes found the arrow only on the trip page. The collection, resort,
  stamp book, continent, and country pages had a small text link with no arrow. They now share
  one `BackLink` component with the trip page. The button on a "not found" page is unchanged.
  Checked in tests and on a phone.
- [#118](https://github.com/bradreimer/fibotrail/issues/118) and
  [#119](https://github.com/bradreimer/fibotrail/issues/119) Two fixes found on the Disney
  collection, which showed 8 trips for 10 real ones. A run of 2 or fewer photos at home between
  two away photos less than 24 hours apart no longer splits a trip (March 2023 was counted twice).
  **Mark parks visited** on the trip page counts trips with no photo positions (March 2006, 2007,
  and 2012) in a collection, as a decision. Their park days stay 0. Neither is deployed yet.

- [#116](https://github.com/bradreimer/fibotrail/issues/116) Collections expand in place. Each row
  on the Collections list opens like a section under the map, and shows the parks visited, days,
  trips, the resorts, and the Stamp book button. Each resort opens to its parks, a second level. The detail loads on the first open. Checked in
  tests only, not yet on a phone.
- [#111](https://github.com/bradreimer/fibotrail/issues/111) The Stats screen is simpler. Five
  views were removed, each by the four steps of ADR-014: Trips per year, Trip length, Theme parks,
  Travel clock, and Distance rings. Their specs went with them. The stats library lost the two
  facts only they read (the home location and the park sets), and the Trip spiral keeps its own copy
  of the styles it borrowed from the clock and the rings. Collections is unchanged and still reads
  the park days from the stats library. The Stats screen now shows the summary tiles, the continents,
  the Trip spiral, and Records. [ADR-013](adr/ADR-013-park-days-are-derived-from-stored-photo-positions.md)
  still says the Theme parks view shares the park-day function. It is history until someone edits it.
- [#127](https://github.com/bradreimer/fibotrail/issues/127) A resort is a card with its trips.
  Tapping it lists every added trip there, newest first, each with a badge for every park of the
  resort that the trip visited. Park cards left the resort path, and a park's days and first visit
  are in the stamp book. `GET /api/collections/{id}` gives each resort a `tripList`.
- [#110](https://github.com/bradreimer/fibotrail/issues/110) Collections lead with trips. The list
  card shows the trips to the collection, such as "9 trips". Tapping it lists the resorts with
  their trips, and tapping a resort lists its trips with park badges (#127). The progress ring, total
  days, and stamps moved to a stamp book one tap deeper. A trip to two parks counts once, and a
  trip to two resorts counts once for each. See the [collections spec](specs/collections.md).
- [#102](https://github.com/bradreimer/fibotrail/issues/102) and
  [#103](https://github.com/bradreimer/fibotrail/issues/103) City counts and names fixed from the
  first `fibotrail places` run on 52 trips. 25 km stays (89 cities; 10 km gave 116 and 50 km gave
  68). A stop with no city name, such as "Canada", no longer counts as a city, and a merged city
  takes the name found on the most trips. See
  [ADR-015](adr/ADR-015-cities-are-merged-places-and-theme-parks-keep-their-own-identity.md).
- [#64](https://github.com/bradreimer/fibotrail/issues/64) Park days in Collections and Stats. The
  park lookup and day count, the collection file loader and its startup checks, the Collections
  destination with its list, stamp book, and park sheet, the Theme parks Stats view, and the
  Theme parks view and its spec (both removed in [#111](https://github.com/bradreimer/fibotrail/issues/111)).
  Collections and the view read the same park days, and a test checked they agree. All 19 launch parks ship, each from OpenStreetMap with a closed
  ring. **Disney, 12:** Magic Kingdom (way 297428432), EPCOT (805298160), Disney's Hollywood Studios
  (806728401), Disney's Animal Kingdom (297441457), Disneyland Park (relation 5586855), Disney
  California Adventure (15626312), Tokyo Disneyland (1282875870), Tokyo DisneySea (203538370),
  Disneyland Park in Paris (775180147), Disney Adventure World (205734843, formerly Walt Disney
  Studios Park), Hong Kong Disneyland (377094298), and Shanghai Disneyland (494725605).
  **Universal, 7:** Universal Studios Florida (449808332), Universal's Islands of Adventure
  (relation 1124085), Universal Epic Universe (1372221500), Universal Studios Hollywood (1304528747),
  Universal Studios Japan (relation 5695002), Universal Studios Singapore (95756945), and Universal
  Studios Beijing (740165118, which OpenStreetMap names Universal Beijing Resort). The outlines
  couldn't be fetched from this environment on 2026-11-16 (three Overpass hosts refused or timed out),
  so the maintainer exported them and Claude typed them into the files by hand. **Validation:** the
  maintainer checks each outline in production, on real trips. A wrong outline is fixed by replacing
  its GeoJSON file, with no code change. The Japan outline comes from 2008 imagery and may be the
  roughest. ADR-013 planned new `trip_photo` columns,
  but the `photo` table already holds each photo's position and local time, which the stats library
  reads, so no migration was needed. Checked in a desktop browser only, not yet on a phone.

- [#48](https://github.com/bradreimer/fibotrail/issues/48) Cities on the life map and on the Stats
  screen, decided in
  [ADR-015](adr/ADR-015-cities-are-merged-places-and-theme-parks-keep-their-own-identity.md)
  (accepted). Stops of added trips within 25 km merge into one city, named by the stop with the most
  photos. Disney and Universal parks stay places of their own and aren't counted as cities. The Map
  shows a pin for each city and park once zoomed in, with a **Cities and parks** list and a sheet for
  each, and the Stats summary has a Cities tile. Regions stay at Canada and the USA, and every other
  country is one unit, so no new boundary data was added. Park pins appear only after the park
  boundary files are added. The 25 km radius and the time it takes are unchecked on the maintainer's
  library, and it is checked in a desktop browser only, not yet on a phone.

- Docker image build. `docker/Dockerfile` didn't copy `Fibotrail.Stats.csproj` before restoring, so an
  image build of `main` after the Stats screen would have failed at publish. It does now, and it
  copies `collections/` into the image.

- [#59](https://github.com/bradreimer/fibotrail/issues/59) The Fibonacci spiral of trips, a Stats
  view (spec removed in #151). Every added trip is a dot along a spiral of quarter circles
  in Fibonacci squares, oldest at the center, sized by days and colored by continent, with continent
  chips, **Earlier** and **Later** buttons, and a card that opens the trip. A trip takes the continent
  that has most of its countries. The seven continent colors are tokens, each at least 3:1 on Paper
  in light and dark mode. Checked in a desktop browser only, not yet on a phone, and with a few
  trips only, so how it looks at 60 or more is unknown. That is the spec's first open question.

- [#58](https://github.com/bradreimer/fibotrail/issues/58) The season wheel, a country page view
  (spec removed in #151). A ring of 12 months shaded by the country's days, four season
  arcs (solid Gold when seen, dashed when not), a center that reads "2 of 4 seasons seen", and a row
  for each season that dims the rest when tapped. Each day uses its own latitude for the
  hemisphere. The stats library now keeps each day of a country with a latitude. Checked in a
  desktop browser only, not yet on a phone. The spec's open question, whether one day makes a season
  seen, is unanswered: one day does.

- [#67](https://github.com/bradreimer/fibotrail/issues/67) The distance rings, a Stats view
  (removed in [#111](https://github.com/bradreimer/fibotrail/issues/111)). Each added trip is a dot at the bearing and the distance of its
  farthest stop from home, on a log scale out to 20,000 km, with five distance bands, **Nearer** and
  **Farther** buttons, and a text alternative. The home location is a new fact in the stats library,
  and the route returns distances and bearings only. `Geo.BearingDegrees` is new in
  `Fibotrail.Detection`. Checked in a desktop browser only, not yet on a phone. The two open
  questions in the spec (the farthest stop versus the main destination, and a fixed outer edge)
  are unanswered.

- [#66](https://github.com/bradreimer/fibotrail/issues/66) The travel clock, a Stats view
  (removed in [#111](https://github.com/bradreimer/fibotrail/issues/111)). A wheel of 12 months where each bar grows with the days you were
  away in that month, across every year, with a **Days** and **Trips** switch, **Earlier** and
  **Later** buttons, and the month's trips under the wheel. A wedge can be tapped on a touch screen,
  and the buttons cover the keyboard. It is checked in a desktop browser only, not yet on a phone.

- [#54](https://github.com/bradreimer/fibotrail/issues/54) The Stats screen host. A Stats tab with
  the summary tiles, continent cards with progress rings, a continent page, and a country page with
  trips and days ("3 trips · 19 days"). Server: the `Fibotrail.Stats` library, a continent table in
  `Fibotrail.Places`, and `GET /api/stats/*`. The first three views are trips per year, trip length,
  and records, each a self-contained module per
  [ADR-014](adr/ADR-014-stats-views-are-self-contained-modules.md). Not built yet: the continent's
  outline inside each ring. It is checked in a desktop browser only, not yet on a phone, and it
  isn't known how long the screen takes on the maintainer's 46 trips. Related views are
  [#58](https://github.com/bradreimer/fibotrail/issues/58),
  [#59](https://github.com/bradreimer/fibotrail/issues/59),
  [#66](https://github.com/bradreimer/fibotrail/issues/66), and
  [#67](https://github.com/bradreimer/fibotrail/issues/67).

- [#62](https://github.com/bradreimer/fibotrail/issues/62) Provinces, territories, and states on
  the Map. Canada's 13 and the USA's 51 fill when the Map is zoomed in, with a progress line for
  each country, a list of visited regions, and a sheet for each ([spec](specs/life-map.md#detail-regions),
  [ADR-012](adr/ADR-012-detail-regions-are-bundled-outlines-for-a-short-list-of-countries.md)). The
  region outlines add 132 KB gzipped. The Washington Monument falls in Virginia at 1:50 million, so
  DC can be missed. It is checked in a desktop browser only, not yet on a phone or an iPad.

- [#105](https://github.com/bradreimer/fibotrail/issues/105) Map tab navigation. Canada and the
  USA in the progress lines link to their region lists, and the sections under the map are
  collapsed until opened ([spec](specs/life-map.md#the-map-screen)). Checked in tests only, not yet
  on a phone.

- [#61](https://github.com/bradreimer/fibotrail/issues/61) Trips with no location. Rule 3b finds
  runs of 3 or more days with 30 or more photos a day and no position, which catches March 2006,
  March 2007, and March 2012. On the maintainer's library it adds about 29 Low confidence
  suggestions, and how many are real isn't known yet.

- [#133](https://github.com/bradreimer/fibotrail/issues/133) Short visits far from home. Rule 4b
  suggests a visit with 2 or more photos in all, more than 1,000 km from home, with no minimum
  days. It's always Low confidence. On the maintainer's library it adds 13 suggestions, among them
  the five Stockholm visits that rule 4 dropped, and no day trip near home. How many of the others
  are real isn't known yet.

- Image publishing. After CI passes on a push to `main`,
  `.github/workflows/publish-image.yml` builds `docker/Dockerfile` for amd64 and arm64 and pushes
  `ghcr.io/bradreimer/fibotrail:edge` and `:sha-<commit>`, for testing. `:latest` is for releases
  only. The first run was on 2026-11-15, before `edge` replaced `latest`, so `:latest` is a stale
  build of `main` until `v0.1.0` is tagged. The package
  starts private; make it public in the package settings to pull without signing in.
- [#1](https://github.com/bradreimer/fibotrail/pull/1) Design and branding document.
- [#2](https://github.com/bradreimer/fibotrail/issues/2) Project organization: instructions,
  work item templates, ADRs, specs, knowledge, and the tests that enforce the layout.
- [#3](https://github.com/bradreimer/fibotrail/issues/3) Project guidelines, the decisions on
  the stack, secrets, deployment, and the iOS experience, and the quality gates spec.
- [#12](https://github.com/bradreimer/fibotrail/issues/12) The spike. The gate "Immich fields
  confirmed" is met. The findings are in
  [immich-api-findings.md](knowledge/immich-api-findings.md), from Immich 3.4.1 on 2026-11-15,
  with a read-only key.
- [#5](https://github.com/bradreimer/fibotrail/issues/5) First run and sign-in. The .NET
  solution, the SQLite database, Argon2id password setup, sessions, the sign-in delay,
  `fibotrail reset-password`, the Dockerfile, and an example compose file. The setup and sign-in
  screens stay plain HTML from the server, so they work before a session exists.
- [#6](https://github.com/bradreimer/fibotrail/issues/6) The app shell. The React and Vite
  project in `apps/web`, the design tokens, self-hosted Fraunces and Inter, the three
  destinations, the four screen states, the web app manifest, icons, launch images, and the
  service worker. The server serves the built app, and the Docker image includes it. The UI
  checks run in `./scripts/check.sh`. How to work on it is in
  [web-app-development.md](knowledge/web-app-development.md).
- [#7](https://github.com/bradreimer/fibotrail/issues/7) Immich scanning. The generated Immich
  client with its four allowed reads, the connection check, the paged scanner that resumes from
  its cursor and reads only changes after the first run, the `photo` and `scan_run` tables, the
  thumbnail proxy and its cache, **Scan now**, and the progress banner. See
  [ADR-008](adr/ADR-008-a-generated-immich-client-limited-to-allowed-reads.md).
- [#8](https://github.com/bradreimer/fibotrail/issues/8) Trip detection. The rules as pure
  functions in `Fibotrail.Detection`, the home location step with its map, the `trip`,
  `trip_photo`, `decision`, and `setting` tables, reconciliation that keeps decisions across
  rescans, and the `fibotrail replay` command. See
  [ADR-009](adr/ADR-009-a-bundled-natural-earth-base-map.md) and
  [ADR-010](adr/ADR-010-stops-and-routes-are-stored-with-the-trip.md).
- [#9](https://github.com/bradreimer/fibotrail/issues/9) The trip inbox. Suggestion cards with
  a photo strip and a route preview, **Add trip** with a sheet for the name and the cover,
  **Not a trip**, **Later**, swipe on touch screens, the **Ignored** tab with **Restore**, and
  the badge on the Inbox destination.
- [#10](https://github.com/bradreimer/fibotrail/issues/10) The trip library. A grid of trip
  cards with a cover photo, the name, the dates, the day count, and the main destination, newest
  first, in 1, 2, or 3 columns by width, with the loading, empty, and error states.
- [#11](https://github.com/bradreimer/fibotrail/issues/11) The trip page. The header, the
  route map with pins and the stop sheet, the five stat tiles, the photo timeline by local day,
  the photo viewer with swipe, arrow keys, and **Open in Immich**, and **Rename or change
  cover**.
- [#126](https://github.com/bradreimer/fibotrail/issues/126) A back arrow. The trip page has a
  **Trips** link with an arrow at the top, so one tap returns to the trip library.

- [#31](https://github.com/bradreimer/fibotrail/issues/31) The main destination by days. A trip's
  main place is the city where the most days were spent, not the most photos. See the
  [main destination spec](specs/main-destination.md). A choice of names
  ([#30](https://github.com/bradreimer/fibotrail/issues/30)) was set aside on 2026-11-16: a name
  can already be typed, and a better first guess matters more.
- [#28](https://github.com/bradreimer/fibotrail/issues/28) The data folder check. A `/data` bind
  mount that the container can't write to now stops the server with one line that names the fix,
  not a repeating SQLite stack trace.
- [#36](https://github.com/bradreimer/fibotrail/issues/36) The README's backup and restore steps,
  fixed after running them on a real container. Builds of `main` report `edge-<commit>` on
  `/healthz`.
- [#38](https://github.com/bradreimer/fibotrail/issues/38) On an iPhone, the Add trip sheet was
  under the tab bar and **Add** was hidden. The cause was `-webkit-overflow-scrolling: touch` on the
  scroll area. It's removed, with a test, and the maintainer confirmed on the phone that the Add
  sheet, the photo viewer, and the map overlays now cover the tab bar.
- The review gate of step 3a, met on 2026-11-16 on the maintainer's library of 71,318 photos: 10 of
  the first 10 High-confidence suggestions accepted, and 5 of 5 remembered trips found. It replaced
  the replay test as the gate. See the [trip detection spec](specs/trip-detection.md#review-gate).
- The first real scan, on 2026-11-15. A full scan of the 71,318 photos finished, and detection
  found 34 suggestions. The Immich access log was checked for an incremental scan and for browsing
  thumbnails: only `GET /api/server/version`, `POST /api/search/metadata`, and
  `GET /api/assets/{id}/thumbnail` appeared, with no other path and no write method. The first full
  scan ran before logging was on, so `GET /api/assets/statistics` (read only at the start of a full
  scan) wasn't seen.

- Version 0.1.0, tagged on 2026-11-16 at `d7e0970`. The `v0.1.0` tag ran the release workflow for the
  first time. It checked the tag, the commit on `main`, and its CI run, then pushed `:0.1.0` and
  `:latest`. The image carries `FIBOTRAIL_VERSION=0.1.0`, the OCI version label, and runs as user
  1654. The maintainer's run of the manual accessibility checklist on an iPhone passed, apart from
  the tile shapes in the trip timeline
  ([#41](https://github.com/bradreimer/fibotrail/issues/41), fixed and confirmed).

- Version 0.2.0, tagged on 2026-11-16 at `d17f13c`. It adds the Map
  ([#45](https://github.com/bradreimer/fibotrail/issues/45), with the server side in
  [#46](https://github.com/bradreimer/fibotrail/issues/46) and
  [ADR-011](adr/ADR-011-visits-are-derived-from-added-trips-on-the-server.md)), hiding a photo from
  a trip's map ([#35](https://github.com/bradreimer/fibotrail/issues/35), see
  [on-the-way.md](specs/on-the-way.md)), and the navigation change
  ([#47](https://github.com/bradreimer/fibotrail/issues/47)): Trips and Map in the tab bar, Inbox and
  Settings in the top bar under 600 px, and all four in the sidebar from 600 px. The first look at the
  Map found outlines that cross the antimeridian covering the sea and matching stops to Russia
  ([#55](https://github.com/bradreimer/fibotrail/issues/55)), fixed before the tag. The image
  carries `FIBOTRAIL_VERSION=0.2.0` and runs as user 1654. On the maintainer's upgrade, Fibotrail
  copied the database to `fibotrail-backup-<time>.db` before applying the new table.

- [#60](https://github.com/bradreimer/fibotrail/issues/60) Measuring the on-the-way stop rule, the
  first step of [#32](https://github.com/bradreimer/fibotrail/issues/32). `fibotrail stops` reports
  which stops of each added trip the candidate rule flags, and why, and changes nothing. It was
  merged on 2026-11-16 and run on the maintainer's 46 added trips the same day. It flagged 199 of 288
  stops, far too many, and the maintainer set the automatic suggestion aside
  ([#32](https://github.com/bradreimer/fibotrail/issues/32), closed as not planned) in favor of
  hiding photos by hand. See [on-the-way.md](specs/on-the-way.md#result-of-the-first-run).

- [#120](https://github.com/bradreimer/fibotrail/issues/120) `fibotrail rescan`. It rereads every
  photo from Immich with no changed-since filter, then runs trip detection, so photos whose
  location you edited in Immich are picked up even when Immich doesn't change their update time.
  Tested with a stand-in Immich only. Not known yet: whether a location edit changes `updatedAt` in
  a real Immich, and so whether **Scan now** already finds such photos. Check it on the
  maintainer's library the first time the command is run, and record the answer in
  [immich-api-findings.md](knowledge/immich-api-findings.md). See
  [immich-scanning.md](specs/immich-scanning.md#rescan-command). **Scan now** is refused while the
  command runs ([#124](https://github.com/bradreimer/fibotrail/issues/124)).

## In progress

- [#236](https://github.com/bradreimer/fibotrail/issues/236) Connect VS Code to the MCP server.
  Every `/.well-known/` path now answers 404, so a client that looks for OAuth after a 401 stops
  at once. Before, it got a second 401 without a session, and the app's page with one. The MCP
  screen has a **VS Code** way that reads the token from `FIBOTRAIL_MCP_TOKEN`. What's left is
  the manual run in a current VS Code, recorded in a knowledge document, which also answers open
  question 4 of the [spec](specs/mcp-server.md).
- [#235](https://github.com/bradreimer/fibotrail/issues/235) Sign in to the MCP server from VS Code
  with OAuth ([ADR-027](adr/ADR-027-fibotrail-is-its-own-oauth-server-for-the-mcp-route.md),
  [spec](specs/mcp-oauth.md)). Fibotrail is its own authorization server: the 401 from `/mcp` names
  its metadata, the owner approves VS Code on a consent screen after signing in, and VS Code gets a
  one-hour access token and a 30-day refresh token, stored as hashes. Only clients on
  `MCP_OAUTH_CLIENTS`, VS Code by default, may ask, and their metadata document is fetched with a
  private-address guard. `MCP_TOKEN` still works, and `reset-password` revokes every token. With
  OAuth on, the MCP screen's VS Code settings hold only the address. What's left is a run in a real
  VS Code, which answers the spec's open questions about the redirect address and HTTPS.

## Next

The plan is in [roadmap.md](roadmap.md). Specs are in [specs/](specs/README.md).

- Record what hasn't been checked on devices: the Map, the top bar buttons, the sidebar, and **Hide**
  on a phone and an iPad, and the rest of the ADR-007 table for
  [#6](https://github.com/bradreimer/fibotrail/issues/6),
  [#9](https://github.com/bradreimer/fibotrail/issues/9),
  [#10](https://github.com/bradreimer/fibotrail/issues/10), and
  [#11](https://github.com/bradreimer/fibotrail/issues/11). A failed line is fixed in a patch
  release, or recorded as a known gap. Also record the per-line results of the
  [accessibility checklist](knowledge/accessibility-checklist.md).
- Make the switches look like iOS switches: **Hide from map** in the photo viewer
  ([#52](https://github.com/bradreimer/fibotrail/issues/52)) and **Show routes** on the life map,
  and keep the photo viewer dark in dark mode
  ([#51](https://github.com/bradreimer/fibotrail/issues/51)). Built and checked in a desktop browser
  at phone size, not yet on a phone.
- Phase 5: collections, such as Disney and Universal parks, and the travel totals, now together on
  the Insights tab ([insights.md](specs/insights.md)). Collections are specified in
  [collections.md](specs/collections.md)
  ([#64](https://github.com/bradreimer/fibotrail/issues/64)). Park days are derived from stored photo
  positions, per [ADR-013](adr/ADR-013-park-days-are-derived-from-stored-photo-positions.md). The
  collections are built, and the park outlines are validated in production by
  the maintainer. What's left is the run-through of the Insights tab on a phone.
- Answer the open questions in the [life map spec](specs/life-map.md) with real use: whether the
  home country should always fill in, and whether 25 km is the right distance for a stop just off a
  coast.
- Answer the remaining open questions in the
  [design and branding document](knowledge/design-and-branding.md#risks-open-questions-and-next-steps).
  The server language is settled: see [ADR-004](adr/ADR-004-technology-stack.md).
- Review the app icon. The icon and launch images in `apps/web/public` are drawn from the logo
  construction by `npm run icons`. A designed logo can replace the drawing in that script.
