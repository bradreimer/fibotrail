import { fireEvent, render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { expectNoAccessibilityProblems } from '../../accessibility/accessibility';
import { App } from '../../App';
import { fakeServer } from '../../test/server';
import { installMatchMedia } from '../../test/window';
import { localDate } from '../today';

/** Cards 0 and 2 match, and so do 1 and 3. */
const puzzle = {
  number: 40,
  date: localDate(),
  tripsNeeded: 0,
  cards: [0, 1, 0, 1].map((pair, at) => ({ photoId: `photo-${at}`, pair })),
  result: null,
};

const result = {
  solved: true,
  turns: 3,
  share: 'Fibotrail Pairs #40 3 turns',
  album: [
    {
      tripId: 12,
      tripName: 'Kyoto, April 2025',
      startDate: '2025-04-01',
      endDate: '2025-04-08',
      photos: [
        { photoId: 'photo-0', immichUrl: 'https://photos.example.com/photos/photo-0' },
        { photoId: 'photo-2', immichUrl: null },
      ],
    },
  ],
  stats: { played: 1, winPercent: 100, currentStreak: 1, bestStreak: 1, tries: [1] },
};

function renderGame() {
  return render(
    <MemoryRouter initialEntries={['/games/pairs']}>
      <App />
    </MemoryRouter>,
  );
}

const card = (row: number, column: number) =>
  screen.getByRole('button', { name: new RegExp(`^Row ${row}, column ${column},`) });

beforeEach(() => installMatchMedia(390));
afterEach(() => vi.restoreAllMocks());

describe('the Pairs game', () => {
  it('plays a miss and two matches, sends the turns, and shows the album', async () => {
    const server = fakeServer({
      'GET /api/games/pairs/puzzle': puzzle,
      'POST /api/games/pairs/results': result,
    });
    const { container } = renderGame();
    await screen.findByRole('heading', { name: 'Pairs #40' });
    await expectNoAccessibilityProblems(container);

    fireEvent.click(card(1, 1));
    fireEvent.click(card(1, 2));
    expect(card(1, 2)).toHaveAccessibleName('Row 1, column 2, face up');
    // A third tap turns the missed pair back and turns up the third card.
    fireEvent.click(card(1, 3));
    expect(card(1, 2)).toHaveAccessibleName('Row 1, column 2, face down');
    fireEvent.click(card(1, 1));
    expect(card(1, 1)).toHaveAccessibleName('Row 1, column 1, matched');
    fireEvent.click(card(1, 2));
    fireEvent.click(card(2, 1));

    expect(
      await screen.findByText('Solved in 3 turns.', {}, { timeout: 3000 }),
    ).toBeInTheDocument();
    const post = server.requests.find((request) => request.method === 'POST');
    expect(post?.body).toEqual({
      date: localDate(),
      turns: [
        [0, 1],
        [2, 0],
        [1, 3],
      ],
    });
    expect(screen.getByRole('link', { name: 'Kyoto, April 2025' })).toHaveAttribute(
      'href',
      '/trips/12',
    );
    expect(screen.getByText('Apr 2025')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /Open photo 1 from Kyoto/ })).toBeInTheDocument();
    await expectNoAccessibilityProblems(container);
  });

  it('shows the whole photo while a face-up card is held', async () => {
    fakeServer({ 'GET /api/games/pairs/puzzle': puzzle });
    renderGame();
    await screen.findByRole('heading', { name: 'Pairs #40' });
    fireEvent.click(card(1, 1));

    fireEvent.pointerDown(card(1, 1), { clientX: 10, clientY: 10 });
    await vi.waitFor(() => expect(document.querySelector('.pairs-peek')).toBeInTheDocument());
    fireEvent.pointerUp(card(1, 1));

    expect(document.querySelector('.pairs-peek')).not.toBeInTheDocument();
  });

  it('says how many trips are needed', async () => {
    fakeServer({ 'GET /api/games/pairs/puzzle': { ...puzzle, tripsNeeded: 2, cards: [] } });
    renderGame();

    expect(await screen.findByText(/Pairs needs 2 more trips/)).toBeInTheDocument();
  });
});
