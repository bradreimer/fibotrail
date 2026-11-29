import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it } from 'vitest';

import { App } from '../App';
import { expectNoAccessibilityProblems } from '../accessibility/accessibility';
import { fakeServer, status } from '../test/server';
import { installMatchMedia } from '../test/window';
import type { TrailImportFile } from './TrailImports';

const homeSet = {
  confirmed: { latitude: 49.25, longitude: -123.1, name: 'Vancouver' },
  suggestion: null,
  hasPositions: true,
  photoCount: 5200,
};

const orlando = {
  id: 7,
  name: 'Orlando, March 2027',
  startDate: '2027-03-15',
  endDate: '2027-03-18',
};

const monday: TrailImportFile = {
  id: 1,
  name: '2027-03-15.gpx',
  path: 'orlando/2027-03-15.gpx',
  startUtc: '2027-03-15T14:00:00Z',
  endUtc: '2027-03-15T22:00:00Z',
  distanceKm: 8.4,
  pointCount: 5760,
  problem: null,
  suggested: orlando,
};

const broken: TrailImportFile = {
  id: 2,
  name: 'broken.gpx',
  path: 'broken.gpx',
  startUtc: null,
  endUtc: null,
  distanceKm: null,
  pointCount: null,
  problem: 'This file isn’t a GPX file Fibotrail can read.',
  suggested: null,
};

/** A stand-in server whose import folder holds some files, and applies Add and Ignore to them. */
function importServer(files: TrailImportFile[], extra: Record<string, unknown> = {}) {
  let waiting = [...files];
  const routes: Record<string, unknown> = {
    'GET /api/home': homeSet,
    'GET /api/trail-imports': () => ({ enabled: true, files: waiting }),
    'GET /api/trips': [
      { ...orlando, days: 4, mainPlace: 'Orlando', coverPhotoId: 'c7', keywords: [] },
      {
        id: 8,
        name: 'Lakeside, July 2027',
        startDate: '2027-07-03',
        endDate: '2027-07-05',
        days: 3,
        mainPlace: 'Lakeside',
        coverPhotoId: 'c8',
        keywords: [],
      },
    ],
    ...extra,
  };
  for (const file of files) {
    routes[`POST /api/trail-imports/${file.id}/add`] ??= () => {
      waiting = waiting.filter((other) => other.id !== file.id);
      return { id: 1, originalName: file.name };
    };
    routes[`POST /api/trail-imports/${file.id}/ignore`] = () => {
      waiting = waiting.filter((other) => other.id !== file.id);
      return status(204);
    };
  }
  return fakeServer(routes);
}

function renderInbox() {
  return render(
    <MemoryRouter initialEntries={['/inbox']}>
      <App />
    </MemoryRouter>,
  );
}

beforeEach(() => installMatchMedia(390));

describe('the GPS trails section of the inbox', () => {
  it('isn’t shown when there is no import folder', async () => {
    fakeServer({ 'GET /api/home': homeSet });
    renderInbox();

    await screen.findByText('No possible trips right now');
    expect(screen.queryByRole('heading', { name: 'GPS trails' })).not.toBeInTheDocument();
  });

  it('shows each file with its dates, distance, and the suggested trip', async () => {
    importServer([monday, broken]);
    renderInbox();

    const section = (await screen.findByRole('heading', { name: 'GPS trails' })).closest(
      'section',
    )!;
    const view = within(section);
    expect(view.getByText('2027-03-15.gpx')).toBeInTheDocument();
    expect(view.getByText(/8\.4 km/)).toBeInTheDocument();
    expect(view.getByText('Suggested trip: Orlando, March 2027')).toBeInTheDocument();
    expect(view.getByText('This file isn’t a GPX file Fibotrail can read.')).toBeInTheDocument();
    // A file that can't be read can only be ignored.
    expect(view.queryByRole('button', { name: 'Choose a trip for broken.gpx' })).toBeNull();
    expect(view.getByRole('button', { name: 'Ignore broken.gpx' })).toBeInTheDocument();
    expectNoAccessibilityProblems();
  });

  it('Add to trip adds the file to the suggested trip', async () => {
    const server = importServer([monday]);
    renderInbox();

    await userEvent.click(
      await screen.findByRole('button', { name: 'Add 2027-03-15.gpx to Orlando, March 2027' }),
    );

    expect(await screen.findByText('Added 2027-03-15.gpx.')).toBeInTheDocument();
    const [request] = server.sent('POST', '/api/trail-imports/1/add');
    expect(request!.body).toEqual({ tripId: 7 });
    expect(request!.headers['X-CSRF-Token']).toBe('token-1');
    await waitFor(() =>
      expect(screen.queryByText('Suggested trip: Orlando, March 2027')).toBeNull(),
    );
  });

  it('Choose trip adds the file to another trip of the library', async () => {
    const server = importServer([monday]);
    renderInbox();

    await userEvent.click(
      await screen.findByRole('button', { name: 'Choose a trip for 2027-03-15.gpx' }),
    );
    const sheet = await screen.findByRole('dialog', { name: 'Choose a trip for 2027-03-15.gpx' });
    await userEvent.click(await within(sheet).findByRole('radio', { name: /Lakeside/ }));
    expectNoAccessibilityProblems();
    await userEvent.click(within(sheet).getByRole('button', { name: 'Add trail' }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(server.sent('POST', '/api/trail-imports/1/add')[0]!.body).toEqual({ tripId: 8 });
  });

  it('Choose trip keeps the sheet open with the server’s message when adding fails', async () => {
    importServer([monday], {
      'POST /api/trail-imports/1/add': status(400, {
        detail: 'This file is no longer in the import folder.',
      }),
    });
    renderInbox();

    await userEvent.click(
      await screen.findByRole('button', { name: 'Choose a trip for 2027-03-15.gpx' }),
    );
    const sheet = await screen.findByRole('dialog');
    await within(sheet).findByRole('radio', { name: /Orlando/ });
    await userEvent.click(within(sheet).getByRole('button', { name: 'Add trail' }));

    expect(
      await within(sheet).findByText('This file is no longer in the import folder.'),
    ).toBeInTheDocument();
  });

  it('Ignore hides the file', async () => {
    const server = importServer([monday, broken]);
    renderInbox();

    await userEvent.click(await screen.findByRole('button', { name: 'Ignore broken.gpx' }));

    expect(await screen.findByText('Ignored broken.gpx.')).toBeInTheDocument();
    expect(server.sent('POST', '/api/trail-imports/2/ignore')).toHaveLength(1);
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Ignore broken.gpx' })).toBeNull(),
    );
    expect(screen.getByText('2027-03-15.gpx')).toBeInTheDocument();
  });
});
