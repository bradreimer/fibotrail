# README screenshots

This document describes the screenshots in the [README](../../README.md): what they show, where
they came from, and how to capture them again. It was written on 2026-11-29, when the README was
rewritten for users ([#227](https://github.com/bradreimer/fibotrail/issues/227)). The captures
are from the `edge-ad4692d` image.

## What they show

| File | Screen | Address |
| --- | --- | --- |
| `images/screenshot-trips.webp` | The Trips list, searched for "Disneyland" | `/trips` |
| `images/screenshot-trip-page.webp` | One trip, with its photo route map | `/trips/33` |
| `images/screenshot-life-map.webp` | The life map, with the totals above it | `/map` |

![Fibotrail's Trips list on an iPhone, searched for Disneyland, showing trip cards for Strasbourg and Disneyland with their cover photos](images/screenshot-trips.webp)
![A Fibotrail trip page on an iPhone, with the trip's cover photo, dates, and a route map](images/screenshot-trip-page.webp)
![The Fibotrail life map on an iPhone, with the countries visited filled in and totals above it](images/screenshot-life-map.webp)

## Where the data came from

The screenshots show the maintainer's real library, by the maintainer's choice. They aren't
mock-ups. Because the README is public, the captures follow three rules:

- Pick screens whose cover photos show no one's face, including the maintainer's. The unfiltered
  Trips list and the searches for "Disney", "France", and "Whistler" were left out because their
  covers show faces. The "Disneyland" search shows the Eiffel Tower, a castle with a distant crowd
  seen mostly from behind, and a mural.
- Show only coarse places: trip names, city names, and countries. A trip's route map shows where
  photos were taken, so choose a trip the maintainer is happy to make public.
- Don't show a screen with a known layout bug. On 2026-11-29 the Insights totals at 390 px wide
  let the distance tile's number run past its edge, so Insights was left out. [#229](https://github.com/bradreimer/fibotrail/issues/229)
  fixed it on 2026-11-30, so a later capture can include Insights.

## How to capture them

The capture never touches the running instance. Resetting its password would sign every browser
out, so a copy of its data runs in a second, temporary container with its own password. The copy
reads Immich with the same read-only key, so it makes only the four allowed requests.

1. Copy `/data` from the running container into a scratch folder, and give it to user 1654:

   ```bash
   mkdir -p shotdata && chmod 777 shotdata
   docker run --rm --volumes-from fibotrail -v "$PWD/shotdata":/out alpine \
     sh -c 'cp -a /data/. /out/ && chown -R 1654:1654 /out'
   ```

   With 700 MB of thumbnails, the copy took about 3 minutes.

2. Write an env file with only the Immich variables, so the secret is never printed. Start the
   copy on a port that only the host can reach, and set a throwaway password:

   ```bash
   docker inspect fibotrail -f '{{range .Config.Env}}{{println .}}{{end}}' \
     | grep -E '^(IMMICH_|TZ=)' > shot.env && chmod 600 shot.env
   docker run -d --name fibotrail-screenshots --network <immich network> \
     --env-file shot.env -v "$PWD/shotdata":/data -p 127.0.0.1:11299:8080 \
     ghcr.io/bradreimer/fibotrail:edge
   docker exec -it fibotrail-screenshots fibotrail reset-password
   ```

3. Capture each screen with Playwright in Chromium, at 390 by 844 CSS pixels (an iPhone 13) and a
   device scale factor of 2, in light mode, with touch on. Sign in at
   `http://localhost:11299/sign-in`, which works over plain HTTP because the host is `localhost`.
   Go to the address, wait for the network to go idle and 2.5 more seconds for the map tiles, then
   take the screenshot. For the Trips list, type the search, then blur the field so its focus
   ring doesn't show. The script used `playwright-core` with the Chromium that Playwright had
   already downloaded:

   ```js
   const browser = await chromium.launch({ executablePath: '<path to chrome>' });
   const context = await browser.newContext({
     viewport: { width: 390, height: 844 }, deviceScaleFactor: 2,
     isMobile: true, hasTouch: true, colorScheme: 'light',
   });
   const page = await context.newPage();
   await page.goto(`${base}/sign-in`);
   await page.fill('#password', process.env.FIBOTRAIL_PASSWORD);
   await Promise.all([page.waitForNavigation(), page.click('button[type=submit]')]);
   await page.goto(`${base}/map`, { waitUntil: 'networkidle' });
   await page.waitForTimeout(2500);
   await page.screenshot({ path: 'map.png' });
   ```

4. Convert each PNG with `sharp`: resize to 585 pixels wide, which is 1.5 times the CSS width,
   and save as WebP at quality 72. The three files came out at 52 KB, 42 KB, and 26 KB, under the
   150 KB limit for each image.

   ```js
   await sharp('map.png').resize({ width: 585 }).webp({ quality: 72, effort: 6 })
     .toFile('docs/knowledge/images/screenshot-life-map.webp');
   ```

5. Remove the copy. It holds the database and the thumbnails:

   ```bash
   docker rm -f fibotrail-screenshots
   sudo rm -rf shotdata shot.env
   ```

Replace a screenshot under the same file name, so the README and this document keep working.
