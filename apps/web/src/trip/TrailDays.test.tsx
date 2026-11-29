import { act, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { App } from '../App';
import { expectNoAccessibilityProblems } from '../accessibility/accessibility';
import type { components } from '../api/schema';
import { fakeServer } from '../test/server';
import { installMatchMedia } from '../test/window';
import { dayLabel, formatClock, positionAt, secondsOf, type TrailDayDetail } from './TrailDays';

type TripDetail = components['schemas']['TripDetail'];

function photo(id: string, localTime: string) {
  return {
    id,
    alt: `Photo taken ${localTime.slice(0, 10)} in Orlando`,
    localTime,
    latitude: 28.4,
    longitude: -81.55,
    place: 'Orlando',
    stopIndex: 0,
    isVideo: false,
    durationMs: null,
    immichUrl: null,
    onTheWay: false,
  };
}

const trip: TripDetail = {
  id: 7,
  status: 'added',
  name: 'Florida road trip',
  suggestedName: 'Orlando, March 2027',
  place: 'Orlando',
  country: 'United States of America',
  startDate: '2027-03-15',
  endDate: '2027-03-18',
  coverPhotoId: 'p1',
  stats: { days: 4, photos: 2, stops: 1, distanceKm: 0, farthestFromHomeKm: 4182, unplaced: 0 },
  parks: [],
  stops: [{ index: 0, latitude: 28.4, longitude: -81.55, place: 'Orlando', photoCount: 2 }],
  days: [
    {
      number: 1,
      date: '2027-03-15',
      place: 'Orlando',
      photos: [photo('p1', '2027-03-15T09:00:00')],
    },
    {
      number: 2,
      date: '2027-03-16',
      place: 'Orlando',
      photos: [photo('p2', '2027-03-16T10:30:00')],
    },
  ],
};

const days = [1, 2, 3, 4].map((number) => ({
  date: `2027-03-1${4 + number}`,
  dayNumber: number,
  pointCount: 100,
}));

/** Day 2: a walk north from 10:00 to 12:00, then a gap, then 14:00 to 15:00. A photo at 10:30. */
const dayTwo: TrailDayDetail = {
  date: '2027-03-16',
  dayNumber: 2,
  segments: [
    [
      { latitude: 28.4, longitude: -81.55, localTime: '2027-03-16T10:00:00' },
      { latitude: 28.41, longitude: -81.55, localTime: '2027-03-16T11:00:00' },
      { latitude: 28.42, longitude: -81.55, localTime: '2027-03-16T12:00:00' },
    ],
    [
      { latitude: 28.5, longitude: -81.5, localTime: '2027-03-16T14:00:00' },
      { latitude: 28.51, longitude: -81.5, localTime: '2027-03-16T15:00:00' },
    ],
  ],
  photos: [
    {
      id: 'p2',
      localTime: '2027-03-16T10:30:00',
      latitude: 28.405,
      longitude: -81.55,
      estimated: false,
    },
  ],
};

const trail = {
  id: 1,
  originalName: 'week.gpx',
  startUtc: '2027-03-15T14:00:00Z',
  endUtc: '2027-03-18T21:00:00Z',
  distanceKm: 40,
  movingMinutes: 600,
  pointCount: 400,
  segments: [
    [
      { latitude: 28.3, longitude: -81.6 },
      { latitude: 28.6, longitude: -81.4 },
    ],
  ],
};

function serve() {
  return fakeServer({
    'GET /api/trips/7': trip,
    'GET /api/trips/7/trails': [trail],
    'GET /api/trips/7/trails/days': days,
    'GET /api/trips/7/trails/days/2027-03-16': dayTwo,
  });
}

function renderTrip() {
  return render(
    <MemoryRouter initialEntries={['/trips', '/trips/7']} initialIndex={1}>
      <App />
    </MemoryRouter>,
  );
}

const playhead = (map: HTMLElement) =>
  map.dataset.playhead ? (JSON.parse(map.dataset.playhead) as { latitude: number }) : null;

beforeEach(() => installMatchMedia(390, false));
afterEach(() => vi.useRealTimers());

describe('the rules of a day', () => {
  it('reads a local time as seconds since midnight, and shows it as a clock', () => {
    expect(secondsOf('2027-03-16T14:35:20')).toBe(14 * 3600 + 35 * 60 + 20);
    expect(formatClock(secondsOf('2027-03-16T14:35:00'))).toBe('2:35 PM');
    expect(formatClock(0)).toBe('12:00 AM');
    expect(formatClock(12 * 3600)).toBe('12:00 PM');
  });

  it('labels a trip day by its number, and a day outside the trip by its date', () => {
    expect(dayLabel({ date: '2027-03-16', dayNumber: 2, pointCount: 1 })).toBe('Day 2');
    expect(dayLabel({ date: '2027-03-19', dayNumber: null, pointCount: 1 })).toBe('Mar 19');
  });

  it('places the dot between points by time, and waits at the last point in a gap', () => {
    expect(positionAt(dayTwo.segments, secondsOf('T10:30:00'))?.latitude).toBeCloseTo(28.405);
    expect(positionAt(dayTwo.segments, secondsOf('T11:00:00'))?.latitude).toBe(28.41);
    expect(positionAt(dayTwo.segments, secondsOf('T13:00:00'))?.latitude).toBe(28.42);
    expect(positionAt(dayTwo.segments, secondsOf('T08:00:00'))?.latitude).toBe(28.4);
    expect(positionAt(dayTwo.segments, secondsOf('T16:00:00'))?.latitude).toBe(28.51);
    expect(positionAt([], 0)).toBeNull();
  });
});

describe('the day chips', () => {
  it('show All days and one chip for each day with trail points', async () => {
    serve();
    renderTrip();

    const chips = await screen.findByRole('group', { name: 'Show the trail of one day' });
    expect(
      within(chips)
        .getAllByRole('button')
        .map((chip) => chip.textContent),
    ).toEqual(['All days', 'Day 1', 'Day 2', 'Day 3', 'Day 4']);
    expect(within(chips).getByRole('button', { name: 'All days' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
    expectNoAccessibilityProblems();
  });

  it('picking a day shows only its trail and photos, without the photo route', async () => {
    serve();
    renderTrip();

    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));

    const map = await screen.findByRole('application', { name: /on 2027-03-16/ });
    expect(JSON.parse(map.dataset.trails!)).toEqual(dayTwo.segments);
    expect(JSON.parse(map.dataset.route!)).toEqual([]);
    expect((JSON.parse(map.dataset.photoDots!) as { id: string }[]).map((dot) => dot.id)).toEqual([
      'p2',
    ]);
    expect(screen.getByRole('button', { name: 'Day 2' })).toHaveAttribute('aria-pressed', 'true');

    await userEvent.click(screen.getByRole('button', { name: 'All days' }));
    const all = await screen.findByRole('application', { name: /Map of the route/ });
    expect(JSON.parse(all.dataset.trails!)).toEqual(trail.segments);
    expect(all.dataset.playhead).toBeUndefined();
  });
});

describe('playing a day back', () => {
  it('Play moves the dot an hour every 10 seconds at 1×, shows the photos it passes, and Pause stops it', async () => {
    serve();
    renderTrip();
    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));
    const map = await screen.findByRole('application', { name: /on 2027-03-16/ });
    await waitFor(() => expect(playhead(map)?.latitude).toBe(28.4));
    expect(screen.queryByRole('list', { name: 'Photos along the way' })).toBeNull();

    vi.useFakeTimers();
    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    act(() => vi.advanceTimersByTime(10_000));

    expect(playhead(map)?.latitude).toBeCloseTo(28.41, 4);
    expect(screen.getByRole('slider', { name: 'Time of day' })).toHaveAttribute(
      'aria-valuetext',
      '11:00 AM',
    );
    const strip = screen.getByRole('list', { name: 'Photos along the way' });
    expect(within(strip).getAllByRole('button')).toHaveLength(1);

    fireEvent.click(screen.getByRole('button', { name: 'Pause' }));
    act(() => vi.advanceTimersByTime(10_000));
    expect(playhead(map)?.latitude).toBeCloseTo(28.41, 4);
  });

  it('plays twice as fast at 2×', async () => {
    serve();
    renderTrip();
    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));
    await screen.findByRole('button', { name: 'Play' });

    vi.useFakeTimers();
    fireEvent.click(screen.getByRole('button', { name: '2×' }));
    fireEvent.click(screen.getByRole('button', { name: 'Play' }));
    act(() => vi.advanceTimersByTime(10_000));

    expect(screen.getByRole('slider', { name: 'Time of day' })).toHaveAttribute(
      'aria-valuetext',
      '12:00 PM',
    );
  });

  it('the scrubber moves the dot to the time it reads', async () => {
    serve();
    renderTrip();
    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));
    const map = await screen.findByRole('application', { name: /on 2027-03-16/ });
    const slider = await screen.findByRole('slider', { name: 'Time of day' });

    fireEvent.change(slider, { target: { value: String(secondsOf('T14:30:00')) } });

    expect(slider).toHaveAttribute('aria-valuetext', '2:30 PM');
    await waitFor(() => expect(playhead(map)?.latitude).toBeCloseTo(28.505));
  });

  it('tapping a passed photo opens the viewer on it', async () => {
    serve();
    renderTrip();
    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));
    const slider = await screen.findByRole('slider', { name: 'Time of day' });
    fireEvent.change(slider, { target: { value: String(secondsOf('T11:00:00')) } });

    await userEvent.click(screen.getByRole('button', { name: 'Open the photo from 10:30 AM' }));

    expect(screen.getByRole('dialog', { name: 'Photo 2 of 2' })).toBeInTheDocument();
  });

  it('with reduced motion on, there is no Play, and the scrubber still works', async () => {
    installMatchMedia(390, true);
    serve();
    renderTrip();
    await userEvent.click(await screen.findByRole('button', { name: 'Day 2' }));
    const slider = await screen.findByRole('slider', { name: 'Time of day' });

    expect(screen.queryByRole('button', { name: 'Play' })).toBeNull();
    expect(screen.queryByRole('button', { name: '2×' })).toBeNull();
    fireEvent.change(slider, { target: { value: String(secondsOf('T11:00:00')) } });
    expect(slider).toHaveAttribute('aria-valuetext', '11:00 AM');
  });
});
