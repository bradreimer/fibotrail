import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it } from 'vitest';

import { App } from '../App';
import { expectNoAccessibilityProblems } from '../accessibility/accessibility';
import type { components } from '../api/schema';
import { fakeServer } from '../test/server';
import { installMatchMedia } from '../test/window';

type TripDetail = components['schemas']['TripDetail'];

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
  stats: { days: 4, photos: 0, stops: 1, distanceKm: 0, farthestFromHomeKm: 4182, unplaced: 0 },
  parks: [],
  stops: [{ index: 0, latitude: 28.4, longitude: -81.55, place: 'Orlando', photoCount: 0 }],
  days: [],
};

const trail = {
  id: 1,
  originalName: 'day.gpx',
  startUtc: '2027-03-15T14:00:00Z',
  endUtc: '2027-03-15T16:00:00Z',
  distanceKm: 2,
  movingMinutes: 30,
  pointCount: 1200,
  segments: [
    [
      { latitude: 28.4, longitude: -81.55 },
      { latitude: 28.41, longitude: -81.55 },
    ],
  ],
};

const heat = {
  cells: [
    { latitude: 28.4002, longitude: -81.5502, minutes: 60 },
    { latitude: 28.4077, longitude: -81.5502, minutes: 20 },
  ],
  longestStops: [
    { latitude: 28.4002, longitude: -81.5502, minutes: 60, place: 'Orlando' },
    { latitude: 28.4077, longitude: -81.5502, minutes: 20, place: null },
  ],
};

function renderTrip() {
  return render(
    <MemoryRouter initialEntries={['/trips', '/trips/7']} initialIndex={1}>
      <App />
    </MemoryRouter>,
  );
}

beforeEach(() => installMatchMedia(390));

describe('where you lingered', () => {
  it('is off on first load, and the switch shows the heat map', async () => {
    fakeServer({
      'GET /api/trips/7': trip,
      'GET /api/trips/7/trails': [trail],
      'GET /api/trips/7/trails/heat': heat,
    });
    renderTrip();

    const toggle = await screen.findByRole('switch', { name: 'Where you lingered' });
    const map = await screen.findByRole('application', { name: /Map of the route/ });
    expect(toggle).not.toBeChecked();
    expect(map.dataset.heat).toBeUndefined();

    await userEvent.click(toggle);

    await waitFor(() => expect(JSON.parse(map.dataset.heat!)).toEqual(heat.cells));
    expect(JSON.parse(map.dataset.trails!)).toEqual(trail.segments);
    await userEvent.click(toggle);
    await waitFor(() => expect(map.dataset.heat).toBeUndefined());
  });

  it('lists the longest stops with their time and nearest stop, and centers the map on one', async () => {
    fakeServer({
      'GET /api/trips/7': trip,
      'GET /api/trips/7/trails': [trail],
      'GET /api/trips/7/trails/heat': heat,
    });
    renderTrip();

    const list = within(
      (await screen.findByRole('heading', { name: 'Longest stops' })).closest('section')!,
    );
    const items = list.getAllByRole('listitem').map((item) => item.textContent);
    expect(items).toEqual(['Orlando 1 h 00 min', 'Unnamed place 20 min']);
    expectNoAccessibilityProblems();

    const second = list.getByRole('button', { name: 'Show on the map: Unnamed place, 20 min' });
    second.focus();
    await userEvent.keyboard('{Enter}');

    const map = await screen.findByRole('application', { name: /Map of the route/ });
    await waitFor(() =>
      expect(JSON.parse(map.dataset.focus!)).toEqual({ latitude: 28.4077, longitude: -81.5502 }),
    );
  });

  it('shows neither the switch nor the list for a trip with no trail', async () => {
    fakeServer({
      'GET /api/trips/7': trip,
      'GET /api/trips/7/trails': [],
      'GET /api/trips/7/trails/heat': { cells: [], longestStops: [] },
    });
    renderTrip();

    await screen.findByRole('heading', { name: 'GPS trails' });
    expect(screen.queryByRole('switch', { name: 'Where you lingered' })).toBeNull();
    expect(screen.queryByRole('heading', { name: 'Longest stops' })).toBeNull();
  });
});
