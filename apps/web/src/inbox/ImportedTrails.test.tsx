import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it } from 'vitest';

import { App } from '../App';
import { expectNoAccessibilityProblems } from '../accessibility/accessibility';
import type { components } from '../api/schema';
import { fakeServer, status } from '../test/server';
import { installMatchMedia } from '../test/window';

type TrailImportInfo = components['schemas']['TrailImportInfo'];

const homeSet = {
  confirmed: { latitude: 49.25, longitude: -123.1, name: 'Vancouver, British Columbia, Canada' },
  suggestion: null,
  hasPositions: true,
  photoCount: 5200,
};

const florida = {
  id: 7,
  name: 'Florida road trip',
  startDate: '2027-03-15',
  endDate: '2027-03-18',
};

const dayTwo: TrailImportInfo = {
  id: 11,
  fileName: '2027-03-16.gpx',
  path: 'card/2027-03-16.gpx',
  startUtc: '2027-03-16T14:00:00Z',
  endUtc: '2027-03-16T20:00:00Z',
  distanceKm: 12.4,
  pointCount: 4321,
  problem: null,
  suggestedTrip: florida,
};

const broken: TrailImportInfo = {
  id: 12,
  fileName: 'broken.gpx',
  path: 'broken.gpx',
  startUtc: null,
  endUtc: null,
  distanceKm: null,
  pointCount: null,
  problem:
    "This file isn't a GPX file. Convert the logger's files to GPX with GPSBabel, then try again.",
  suggestedTrip: null,
};

function server(waiting: TrailImportInfo[], more: Record<string, unknown> = {}) {
  let list = [...waiting];
  const remove = (id: number) => {
    list = list.filter((item) => item.id !== id);
  };
  return fakeServer({
    'GET /api/home': homeSet,
    'GET /api/inbox': { suggestions: [], ignored: [], count: 0 },
    'GET /api/trail-imports': () => ({ enabled: true, waiting: list }),
    'POST /api/trail-imports/11/add': () => {
      remove(11);
      return { id: 1 };
    },
    'POST /api/trail-imports/11/ignore': () => {
      remove(11);
      return status(204);
    },
    'POST /api/trail-imports/12/ignore': () => {
      remove(12);
      return status(204);
    },
    'GET /api/trips': [
      { ...florida, days: 4, place: 'Orlando', coverPhotoId: 'c7', keywords: [] },
      {
        id: 8,
        name: 'Lake weekend',
        startDate: '2027-07-03',
        endDate: '2027-07-06',
        days: 4,
        place: 'Lakeside',
        coverPhotoId: 'c8',
        keywords: [],
      },
    ],
    ...more,
  });
}

function renderInbox() {
  return render(
    <MemoryRouter initialEntries={['/inbox']}>
      <App />
    </MemoryRouter>,
  );
}

beforeEach(() => installMatchMedia(390));

describe('GPS trails in the Inbox', () => {
  it('shows nothing when the watched folder is off', async () => {
    fakeServer({ 'GET /api/home': homeSet });
    renderInbox();

    await screen.findByRole('tab', { name: 'Suggestions' });
    expect(screen.queryByRole('heading', { name: 'GPS trails' })).not.toBeInTheDocument();
  });

  it('lists each waiting file with its dates, distance, and suggested trip', async () => {
    server([dayTwo, broken]);
    const { container } = renderInbox();

    const section = (await screen.findByRole('heading', { name: 'GPS trails' })).closest(
      'section',
    )!;
    expect(within(section).getByText('Mar 16, 2027 · 12 km')).toBeInTheDocument();
    expect(
      within(section).getByText('Suggested trip: Florida road trip, Mar 15–18, 2027'),
    ).toBeInTheDocument();
    expect(within(section).getByText(/This file isn't a GPX file/)).toBeInTheDocument();
    expect(
      within(section).queryByRole('button', { name: 'Choose a trip for broken.gpx' }),
    ).not.toBeInTheDocument();
    expectNoAccessibilityProblems(container);
  });

  it('Add to trip adds the file to the suggested trip and takes it off the list', async () => {
    const fake = server([dayTwo]);
    renderInbox();

    await userEvent.click(
      await screen.findByRole('button', { name: 'Add 2027-03-16.gpx to Florida road trip' }),
    );

    await waitFor(() =>
      expect(screen.queryByRole('heading', { name: 'GPS trails' })).not.toBeInTheDocument(),
    );
    expect(fake.sent('POST', '/api/trail-imports/11/add')[0]!.body).toEqual({ tripId: 7 });
  });

  it('Choose trip adds the file to the trip you pick', async () => {
    const fake = server([dayTwo]);
    renderInbox();
    await userEvent.click(
      await screen.findByRole('button', { name: 'Choose a trip for 2027-03-16.gpx' }),
    );
    const sheet = screen.getByRole('dialog', { name: 'Choose a trip' });
    expect(within(sheet).getByRole('button', { name: 'Add trail' })).toBeDisabled();

    await userEvent.click(await within(sheet).findByRole('radio', { name: /Lake weekend/ }));
    await userEvent.click(within(sheet).getByRole('button', { name: 'Add trail' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
    expect(fake.sent('POST', '/api/trail-imports/11/add')[0]!.body).toEqual({ tripId: 8 });
  });

  it('Ignore hides a file, including one that can’t be used', async () => {
    const fake = server([dayTwo, broken]);
    renderInbox();

    await userEvent.click(await screen.findByRole('button', { name: 'Ignore broken.gpx' }));

    await waitFor(() => expect(screen.queryByText('broken.gpx')).not.toBeInTheDocument());
    expect(fake.sent('POST', '/api/trail-imports/12/ignore')).toHaveLength(1);
    expect(screen.getByText('2027-03-16.gpx')).toBeInTheDocument();
  });

  it('says when a file is no longer in the folder', async () => {
    server([dayTwo], {
      'POST /api/trail-imports/11/add': status(400, {
        detail:
          'This file is no longer in the import folder. Put it back, or add it from the trip page.',
      }),
    });
    renderInbox();

    await userEvent.click(
      await screen.findByRole('button', { name: 'Add 2027-03-16.gpx to Florida road trip' }),
    );

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'This file is no longer in the import folder.',
    );
  });
});
