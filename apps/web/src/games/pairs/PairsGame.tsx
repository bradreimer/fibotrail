import {
  useEffect,
  useRef,
  useState,
  type KeyboardEvent,
  type PointerEvent,
  type ReactNode,
} from 'react';
import { Link } from 'react-router-dom';

import { apiSend } from '../../api/client';
import type { components } from '../../api/schema';
import { useSession } from '../../api/session';
import { useApi } from '../../api/useApi';
import { ErrorState } from '../../states/ErrorState';
import { countOf } from '../../trips/dates';
import { GameEnd } from '../GameEnd';
import { localDate } from '../today';
import { matched, missed, START, turnUp, type Board, type Card } from './turns';
import './pairs.css';

type Puzzle = components['schemas']['PairsPuzzleView'];
type Result = components['schemas']['PairsResultView'];

/** How long a missed pair stays face up. */
export const MISS_MS = 1200;
/** How long to hold a face-up card to see the whole photo. */
export const PEEK_MS = 500;
/** How long the finished board shows before the album opens. */
export const REVEAL_MS = 900;

const COLUMNS = 3;
const ARROWS: Record<string, number> = {
  ArrowLeft: -1,
  ArrowRight: 1,
  ArrowUp: -COLUMNS,
  ArrowDown: COLUMNS,
};

/**
 * The Pairs game: two photos from each of up to six trips, face down. Turn up two at a time to find
 * the two from the same trip. It ends on an album of the photos. See docs/specs/pairs-game.md.
 */
export default function PairsGame() {
  const date = localDate();
  const puzzle = useApi('/api/games/pairs/puzzle', `/api/games/pairs/puzzle?date=${date}`);
  const [finished, setFinished] = useState<Result | null>(null);

  if (puzzle.loading) {
    return (
      <div role="status" aria-busy="true">
        <span className="visually-hidden">Loading today's puzzle</span>
        <span className="skeleton skeleton--card" aria-hidden="true" />
      </div>
    );
  }
  if (puzzle.error) return <ErrorState message={puzzle.error} onRetry={puzzle.reload} />;
  if (!puzzle.data) return null;

  const data = puzzle.data;
  const heading = (
    <h2 className="timeline__title">
      Pairs <span className="timeline__number">#{data.number}</span>
    </h2>
  );

  if (data.tripsNeeded > 0) {
    return (
      <section className="pairs">
        {heading}
        <p className="games-page__lead">
          Pairs needs {countOf(data.tripsNeeded, 'more trip')} with at least 2 photos.{' '}
          <Link to="/inbox">Open the inbox</Link>
        </p>
      </section>
    );
  }

  const result = finished ?? data.result;
  if (result) return <PairsResult heading={heading} result={result} />;
  return <PairsPlay heading={heading} puzzle={data} onFinish={setFinished} />;
}

/** Today's deal while you play it. */
function PairsPlay({
  heading,
  puzzle,
  onFinish,
}: {
  heading: ReactNode;
  puzzle: Puzzle;
  onFinish: (result: Result) => void;
}) {
  const session = useSession();
  const cards: Card[] = puzzle.cards;
  const [board, setBoard] = useState<Board>(START);
  const [showMiss, setShowMiss] = useState(false);
  const [peek, setPeek] = useState<string | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState('');
  const buttons = useRef<(HTMLButtonElement | null)[]>([]);
  const timers = useRef({ miss: 0, peek: 0, reveal: 0 });
  const press = useRef({ x: 0, y: 0, peeked: false });

  useEffect(() => {
    const pending = timers.current;
    return () => {
      window.clearTimeout(pending.miss);
      window.clearTimeout(pending.peek);
      window.clearTimeout(pending.reveal);
    };
  }, []);

  const found = matched(cards, board.turns);
  const up = new Set(found);
  if (board.first !== null) up.add(board.first);
  if (showMiss) for (const at of missed(cards, board.turns)) up.add(at);

  async function send(turns: number[][]) {
    if (!session) return;
    setProblem(null);
    try {
      onFinish(
        await apiSend<Result>('POST', '/api/games/pairs/results', session.csrfToken, {
          date: puzzle.date,
          turns,
        }),
      );
    } catch (error) {
      setProblem(error instanceof Error ? error.message : 'Something went wrong. Try again.');
    }
  }

  function turn(at: number) {
    const next = turnUp(cards, board, at);
    if (next === board) return;
    window.clearTimeout(timers.current.miss);
    setShowMiss(false);
    setBoard(next);
    if (next.first !== null) {
      setAnnouncement('Card turned up.');
    } else if (missed(cards, next.turns).length > 0) {
      setAnnouncement('No match.');
      setShowMiss(true);
      timers.current.miss = window.setTimeout(() => setShowMiss(false), MISS_MS);
    } else if (matched(cards, next.turns).size === cards.length) {
      setAnnouncement('Solved. Every pair is found.');
      timers.current.reveal = window.setTimeout(() => void send(next.turns), REVEAL_MS);
    } else {
      setAnnouncement('Match.');
    }
  }

  function pressDown(event: PointerEvent, photoId: string, faceUp: boolean) {
    press.current = { x: event.clientX, y: event.clientY, peeked: false };
    if (!faceUp) return;
    timers.current.peek = window.setTimeout(() => {
      press.current.peeked = true;
      setPeek(photoId);
    }, PEEK_MS);
  }

  function release() {
    window.clearTimeout(timers.current.peek);
    setPeek(null);
  }

  function move(event: PointerEvent) {
    const { x, y } = press.current;
    if (Math.hypot(event.clientX - x, event.clientY - y) > 6)
      window.clearTimeout(timers.current.peek);
  }

  function arrow(event: KeyboardEvent, at: number) {
    const step = ARROWS[event.key];
    if (step === undefined) return;
    const next = at + step;
    const sameRow = Math.floor(next / COLUMNS) === Math.floor(at / COLUMNS);
    if (next < 0 || next >= cards.length || (Math.abs(step) === 1 && !sameRow)) return;
    event.preventDefault();
    buttons.current[next]?.focus();
  }

  return (
    <section className="pairs">
      {heading}
      <p className="games-page__lead">
        Find the two photos from each trip. Hold a face-up card to see the whole photo.
      </p>
      <div className="pairs-board">
        {cards.map((card, at) => {
          const faceUp = up.has(at);
          const state = found.has(at) ? 'matched' : faceUp ? 'face up' : 'face down';
          return (
            <button
              key={card.photoId}
              ref={(button) => {
                buttons.current[at] = button;
              }}
              type="button"
              className={`pairs-card${faceUp ? ' pairs-card--up' : ''}${found.has(at) ? ' pairs-card--matched' : ''}`}
              aria-label={`Row ${Math.floor(at / COLUMNS) + 1}, column ${(at % COLUMNS) + 1}, ${state}`}
              onPointerDown={(event) => pressDown(event, card.photoId, faceUp)}
              onPointerMove={move}
              onPointerUp={release}
              onPointerCancel={release}
              onPointerLeave={release}
              onContextMenu={(event) => event.preventDefault()}
              onClick={() => {
                // A hold that opened the photo isn't a tap.
                if (press.current.peeked) press.current.peeked = false;
                else turn(at);
              }}
              onKeyDown={(event) => arrow(event, at)}
            >
              {faceUp && (
                <img
                  className="pairs-card__photo"
                  src={`/api/photos/${card.photoId}/preview`}
                  alt=""
                  draggable={false}
                />
              )}
            </button>
          );
        })}
      </div>
      <p className="pairs__turns" aria-hidden="true">
        {countOf(board.turns.length, 'turn')}
      </p>
      <p className="visually-hidden" role="status">
        {announcement}
      </p>
      {peek && (
        <div className="pairs-peek" aria-hidden="true">
          <img className="pairs-peek__photo" src={`/api/photos/${peek}/preview`} alt="" />
        </div>
      )}
      {problem && (
        <p className="timeline__problem" role="alert">
          {problem}{' '}
          <button type="button" className="button" onClick={() => void send(board.turns)}>
            Try again
          </button>
        </p>
      )}
    </section>
  );
}

const month = new Intl.DateTimeFormat('en-US', {
  month: 'short',
  year: 'numeric',
  timeZone: 'UTC',
});

/** The end of the game: each trip's two photos, with its name and month. */
function PairsResult({ heading, result }: { heading: ReactNode; result: Result }) {
  return (
    <section className="pairs">
      {heading}
      <p className="timeline__verdict">Solved in {countOf(result.turns, 'turn')}.</p>
      <ul className="pairs-album">
        {result.album.map((trip) => (
          <li key={trip.tripId}>
            <p className="pairs-album__caption">
              <Link to={`/trips/${trip.tripId}`}>{trip.tripName}</Link>
              <span>{month.format(new Date(trip.startDate))}</span>
            </p>
            <div className="pairs-album__photos">
              {trip.photos.map((photo, index) => {
                const image = (
                  <img
                    className="pairs-album__photo"
                    src={`/api/photos/${photo.photoId}/preview`}
                    alt={`${trip.tripName}, ${index + 1} of 2`}
                  />
                );
                return photo.immichUrl ? (
                  <a
                    key={photo.photoId}
                    href={photo.immichUrl}
                    target="_blank"
                    rel="noopener noreferrer"
                    aria-label={`Open photo ${index + 1} from ${trip.tripName} in Immich`}
                  >
                    {image}
                  </a>
                ) : (
                  <div key={photo.photoId}>{image}</div>
                );
              })}
            </div>
          </li>
        ))}
      </ul>
      <GameEnd game="pairs" share={result.share} stats={result.stats} />
    </section>
  );
}
