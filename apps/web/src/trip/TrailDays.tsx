import { useEffect, useMemo, useRef, useState } from 'react';

import type { components } from '../api/schema';
import type { Position } from '../map/mapStyle';

export type TrailDay = components['schemas']['TrailDayInfo'];
export type TrailDayDetail = components['schemas']['TrailDayDetail'];

/** At 1×, one hour of the day plays in 10 seconds: 360 seconds of the day each second. */
export const DAY_SECONDS_PER_SECOND = 360;

/** How often the dot moves while playing, in milliseconds. */
export const TICK_MS = 100;

export const SPEEDS = [1, 2, 4] as const;

/** The seconds since local midnight of a local time such as "2027-03-16T14:35:00". */
export function secondsOf(localTime: string): number {
  const [hour = 0, minute = 0, second = 0] = (localTime.split('T')[1] ?? '')
    .split(':')
    .map((part) => Number.parseFloat(part));
  return hour * 3600 + minute * 60 + Math.floor(second);
}

/** A time of day, such as "2:35 PM". */
export function formatClock(seconds: number): string {
  const minutes = Math.floor(seconds / 60);
  const hour = Math.floor(minutes / 60) % 24;
  const minute = minutes % 60;
  return `${hour % 12 === 0 ? 12 : hour % 12}:${String(minute).padStart(2, '0')} ${hour < 12 ? 'AM' : 'PM'}`;
}

/** The chip label of a day: "Day 2", or "Mar 19" for a day outside the trip's dates. */
export function dayLabel(day: TrailDay): string {
  if (day.dayNumber !== null) return `Day ${day.dayNumber}`;
  const [year, month, date] = day.date.split('-').map(Number) as [number, number, number];
  return new Intl.DateTimeFormat('en-US', {
    month: 'short',
    day: 'numeric',
    timeZone: 'UTC',
  }).format(new Date(Date.UTC(year, month - 1, date)));
}

/**
 * Where the dot is at a time of day: between the two points around it, in proportion to the
 * time. In a gap between segments, it waits at the last point before the gap. Before the first
 * point, it's at the first.
 */
export function positionAt(segments: TrailDayDetail['segments'], seconds: number): Position | null {
  const at = (point: { latitude: number; longitude: number }) => ({
    latitude: point.latitude,
    longitude: point.longitude,
  });
  let last: Position | null = null;
  for (const segment of segments) {
    if (segment.length === 0) continue;
    if (seconds < secondsOf(segment[0]!.localTime)) return last ?? at(segment[0]!);
    if (seconds <= secondsOf(segment[segment.length - 1]!.localTime)) {
      const index = segment.findIndex((point) => secondsOf(point.localTime) >= seconds);
      const after = segment[index]!;
      const to = secondsOf(after.localTime);
      if (to === seconds || index === 0) return at(after);
      const before = segment[index - 1]!;
      const from = secondsOf(before.localTime);
      const share = (seconds - from) / (to - from);
      return {
        latitude: before.latitude + (after.latitude - before.latitude) * share,
        longitude: before.longitude + (after.longitude - before.longitude) * share,
      };
    }
    last = at(segment[segment.length - 1]!);
  }
  return last;
}

function reducedMotion(): boolean {
  return window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;
}

interface DayChipsProps {
  days: readonly TrailDay[];
  /** The picked day's date, or null for All days. */
  selected: string | null;
  onSelect: (date: string | null) => void;
}

/** A row of chips above the map: All days, then one for each day with trail points. */
export function DayChips({ days, selected, onSelect }: DayChipsProps) {
  if (days.length === 0) return null;
  return (
    <div className="day-chips" role="group" aria-label="Show the trail of one day">
      <button
        type="button"
        className="day-chips__chip"
        aria-pressed={selected === null}
        onClick={() => onSelect(null)}
      >
        All days
      </button>
      {days.map((day) => (
        <button
          key={day.date}
          type="button"
          className="day-chips__chip"
          aria-pressed={selected === day.date}
          onClick={() => onSelect(day.date)}
        >
          {dayLabel(day)}
        </button>
      ))}
    </div>
  );
}

interface DayPlayerProps {
  day: TrailDayDetail;
  /** Called with where the dot is, so the map can draw it. */
  onPlayhead: (position: Position | null) => void;
  /** Called with a photo's ID when its thumbnail is tapped. */
  onOpenPhoto: (photoId: string) => void;
}

/**
 * Plays one day of the trails back: Play, Pause, 1×, 2×, and 4×, a scrubber for the time of day,
 * and a strip of the photos the dot has passed. With reduced motion on, only the scrubber moves
 * the dot. See docs/specs/gps-trails.md#days-and-playback.
 */
export function DayPlayer({ day, onPlayhead, onOpenPhoto }: DayPlayerProps) {
  const times = useMemo(
    () => day.segments.flat().map((point) => secondsOf(point.localTime)),
    [day.segments],
  );
  const start = times.length > 0 ? Math.min(...times) : 0;
  const end = times.length > 0 ? Math.max(...times) : 0;
  const [seconds, setSeconds] = useState(start);
  const [playing, setPlaying] = useState(false);
  const [speed, setSpeed] = useState<(typeof SPEEDS)[number]>(1);
  const [motion] = useState(() => !reducedMotion());
  const report = useRef(onPlayhead);
  useEffect(() => {
    report.current = onPlayhead;
  });

  // A new day starts from its first point, paused: the trip page gives each day its own player.
  useEffect(() => {
    report.current(positionAt(day.segments, seconds));
  }, [day.segments, seconds]);

  useEffect(() => () => report.current(null), []);

  useEffect(() => {
    if (!playing) return;
    const timer = window.setInterval(() => {
      setSeconds((current) => {
        const next = current + (DAY_SECONDS_PER_SECOND * speed * TICK_MS) / 1000;
        if (next >= end) {
          setPlaying(false);
          return end;
        }
        return next;
      });
    }, TICK_MS);
    return () => window.clearInterval(timer);
  }, [playing, speed, end]);

  const passed = day.photos.filter((photo) => secondsOf(photo.localTime) <= seconds);

  return (
    <div className="day-player">
      <div className="day-player__controls">
        {motion && (
          <button
            type="button"
            className="button button--secondary"
            onClick={() => {
              if (!playing && seconds >= end) setSeconds(start);
              setPlaying(!playing);
            }}
          >
            {playing ? 'Pause' : 'Play'}
          </button>
        )}
        {motion && (
          <div className="day-player__speeds" role="group" aria-label="Speed">
            {SPEEDS.map((value) => (
              <button
                key={value}
                type="button"
                className="day-chips__chip"
                aria-pressed={speed === value}
                onClick={() => setSpeed(value)}
              >
                {value}×
              </button>
            ))}
          </div>
        )}
        <span className="day-player__clock" aria-hidden="true">
          {formatClock(seconds)}
        </span>
      </div>
      <label className="day-player__scrubber">
        <span className="visually-hidden">Time of day</span>
        <input
          type="range"
          min={start}
          max={end}
          step={60}
          value={Math.round(seconds)}
          aria-valuetext={formatClock(seconds)}
          onChange={(event) => {
            setPlaying(false);
            setSeconds(Number(event.target.value));
          }}
        />
      </label>
      {passed.length > 0 && (
        <ul className="day-player__photos" aria-label="Photos along the way">
          {passed.map((photo) => (
            <li key={photo.id}>
              <button
                type="button"
                className="day-player__photo"
                aria-label={`Open the photo from ${formatClock(secondsOf(photo.localTime))}`}
                onClick={() => onOpenPhoto(photo.id)}
              >
                <img src={`/api/photos/${photo.id}/thumbnail`} alt="" loading="lazy" />
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
