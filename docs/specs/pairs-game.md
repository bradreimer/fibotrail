# Pairs game

Tracking issue: [#241](https://github.com/bradreimer/fibotrail/issues/241).

## Purpose

Pairs is a daily game on the [Games tab](games.md) that replaces [Stamps](stamps-game.md). Twelve
photos lie face down, two from each of six trips. You turn over two at a time to find the two from
the same trip. Stamps shows photos faintly behind a logic grid. In Pairs, the photos are the game,
and it ends on an album of all twelve.

Think of the card game Concentration, dealt from your own shoebox of prints.

```text
 Face down              Two turned up              Solved: the album
 ┌────┬────┬────┐       ┌────┬────┬────┐           ┌───────────────────┐
 │ ▒▒ │ ▒▒ │ ▒▒ │       │ ▒▒ │ 📷 │ ▒▒ │           │ Kyoto, Apr 2025   │
 ├────┼────┼────┤       ├────┼────┼────┤           │ [ photo ][ photo ]│
 │ ▒▒ │ ▒▒ │ ▒▒ │  ──▶  │ ▒▒ │ ▒▒ │ ▒▒ │  ──▶      │ Lisbon, May 2023  │
 ├────┼────┼────┤       ├────┼────┼────┤           │ [ photo ][ photo ]│
 │ ▒▒ │ ▒▒ │ ▒▒ │       │ ▒▒ │ ▒▒ │ 📷 │           │ ...               │
 ├────┼────┼────┤       ├────┼────┼────┤           └───────────────────┘
 │ ▒▒ │ ▒▒ │ ▒▒ │       │ ▒▒ │ ▒▒ │ ▒▒ │
 └────┴────┴────┘       └────┴────┴────┘

 Share:  Fibotrail Pairs #40 11 turns
```

## User story

As a person with a library of trips, I want a daily game where I match two photos from the same
trip, so that my pictures are the main thing on the screen.

## Goals

- One deal a day, the same on every device.
- Photos show large: 3 columns on a phone, so a card is about 114 points square on a 390-point
  screen.
- It takes about 1 to 3 minutes, with one thumb.
- No trip name, date, or place shows until every pair is found.

## Non-goals

- A timer, hints, or a way to lose. A deal always ends solved.
- Board sizes that change by weekday.
- Keeping a half-played board when you leave the screen. You start over with the same deal.
- Playing a past day's deal.

## Requirements

### The deal

- Pairs needs **4** added trips with at least 2 photos each in the
  [game library](games.md#the-game-library-the-games-api). With fewer, the game says how many more
  trips it needs and links to the inbox.
- From the date's seed, the game picks 6 of those trips, or all of them when there are 4 or 5. So a
  deal has 8, 10, or 12 cards.
- From each trip it picks 2 photos from the same day, taken at least 10 minutes apart, so the two
  look related but aren't near copies. A trip with no such day gives its 2 photos that are furthest
  apart in time.
- The seed shuffles the cards. Each card is cropped to the center square.

### Playing

- A tap turns a card face up. A second tap on another card ends the turn.
- **Match** (same trip): both stay face up.
- **Miss**: both stay face up for 1.2 s, then turn back. A tap on a third card turns them back at
  once and turns up the third.
- Press and hold a face-up card for 500 ms to see the whole photo, uncropped. Releasing closes it.
- A card turns over in 233 ms. With reduce motion on, it changes with no motion.
- The turn count shows under the board.
- **Keyboard and VoiceOver.** Each card is a button named by its row, column, and state: "face
  down", "face up", or "matched". The arrow keys move focus, and Enter or Space turns a card. A
  match or miss is announced.
- When the last pair is found, the browser sends the turns.

### The end

- The album shows one row per trip, in order of start date: the two photos side by side, the trip
  name, which links to the trip page, and its month and year.
- Tapping a photo opens it in Immich, in a new tab, at the `IMMICH_EXTERNAL_URL` address. With that
  address empty, the photo isn't a link.
- "Solved in 11 turns." shows, then Share, the stats, and the next-game link from the
  [shared end screen](daily-set.md#the-shared-end-screen).

### The server

- `GET /api/games/pairs/puzzle?date=YYYY-MM-DD` returns the puzzle number, and for each card its
  photo ID and a pair number from 0 to 5, and, when the day is played, its result. It sends no trip
  ID, name, date, or place. With no puzzle, it returns `tripsNeeded` and no cards.
- The pair number lets the browser check a match without a request for each turn. Someone who reads
  the response can cheat, which only fools yourself in a personal app.
- `POST /api/games/pairs/results` with a date and the turns (two card positions each) replays them.
  Each turn must use two different unmatched cards, every pair must be matched at the end, and there
  are at most 500 turns, or the answer is 400.
- A result is stored as solved, 1 try of 1. Its marks are the turns, two base-36 characters each.
  No new table or column is needed.
- The result has the turn count, the share text, the trips with their photos, and the stats.
- The share text reads like `Fibotrail Pairs #40 11 turns`. It holds no trip name, place, date, or
  photo.

### Stats

- Pairs shows Played, Current streak, and Best streak. Since a deal always ends solved, it shows no
  Win % and no "Tries to win" bars.

### Replacing Stamps

- The same change removes the Stamps folders, registry lines, tests, and spec.
- Stamps is the only timed game, so best and average time go too, along with
  [Timed games](games.md#timed-games) in the games spec.
- The `seconds` column and stored Stamps results stay. They're small and harmless.

## Acceptance criteria

- The same date and library give the same cards in the same order.
- With 6 or more trips there are 12 cards, with 5 there are 10, and with 4 there are 8.
- Each pair is 2 different photos from one trip.
- A match stays face up, and a miss turns back.
- Before the end, no trip name, date, or place shows, and the puzzle route sends none.
- A turn list that doesn't match every pair is refused with 400, and nothing is stored.
- A second result for the same day keeps the first.
- The end shows each trip's two photos with its name and month.
- The Games tab shows Pairs and no Stamps card, and "of 5 done today" still counts five games.

## Open questions

- Can you tell which photos belong together, or does it feel like luck? If it's luck, one option is
  two identical cards per photo. Check after a week of play.
- Is 12 cards the right number? Check the turn counts after a few weeks.
