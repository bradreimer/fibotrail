import { useEffect, useRef, useState, type KeyboardEvent } from 'react';

import { apiSend } from '../api/client';
import type { components } from '../api/schema';
import { useSession } from '../api/session';
import { useApi } from '../api/useApi';
import { formatKm } from '../trip/format';
import { trailDates } from '../trip/TrailSheet';
import { formatDateRange } from '../trips/dates';

type TrailImport = components['schemas']['TrailImportInfo'];
type TripChoice = components['schemas']['TripChoice'];

interface ChooseTripSheetProps {
  fileName: string;
  busy: boolean;
  problem: string | null;
  onChoose: (tripId: number) => void;
  onCancel: () => void;
}

/** Choose trip: the trips in your library, newest first, to add a file to. */
function ChooseTripSheet({ fileName, busy, problem, onChoose, onCancel }: ChooseTripSheetProps) {
  const trips = useApi('/api/trips');
  const [chosen, setChosen] = useState<number | null>(null);
  const sheet = useRef<HTMLDivElement>(null);
  const cancel = useRef<HTMLButtonElement>(null);

  // Focus starts in the sheet, and returns to where it was when the sheet closes.
  useEffect(() => {
    const before = document.activeElement as HTMLElement | null;
    cancel.current?.focus();
    return () => before?.focus?.();
  }, []);

  function onKeyDown(event: KeyboardEvent) {
    if (event.key === 'Escape') onCancel();
  }

  return (
    <div className="sheet-backdrop">
      {/* The backdrop is a button for a pointer only. The keyboard uses Cancel or Escape. */}
      <button
        type="button"
        className="sheet-backdrop__close"
        tabIndex={-1}
        aria-hidden="true"
        onClick={onCancel}
      />
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions -- Escape closes the sheet. */}
      <div
        className="sheet"
        role="dialog"
        aria-modal="true"
        aria-labelledby="choose-trip-title"
        ref={sheet}
        onKeyDown={onKeyDown}
      >
        <h2 className="state__title" id="choose-trip-title">
          Choose a trip
        </h2>
        <p>Add {fileName} to one of your trips.</p>
        {trips.error && <p role="alert">{trips.error}</p>}
        <fieldset className="trip-choices">
          <legend className="visually-hidden">Trips</legend>
          {(trips.data ?? []).map((trip) => (
            <label key={trip.id} className="setting-row">
              <span>
                {trip.name}
                <span className="trip-choices__dates">
                  {formatDateRange(trip.startDate, trip.endDate)}
                </span>
              </span>
              <input
                type="radio"
                name="choose-trip"
                checked={chosen === trip.id}
                onChange={() => setChosen(trip.id)}
              />
            </label>
          ))}
        </fieldset>
        {problem && <p role="alert">{problem}</p>}
        <div className="sheet__actions">
          <button
            type="button"
            className="button"
            disabled={busy || chosen === null}
            onClick={() => chosen !== null && onChoose(chosen)}
          >
            Add trail
          </button>
          <button
            type="button"
            className="button button--secondary"
            ref={cancel}
            onClick={onCancel}
          >
            Cancel
          </button>
        </div>
      </div>
    </div>
  );
}

function suggestionText(trip: TripChoice | null): string {
  return trip
    ? `Suggested trip: ${trip.name}, ${formatDateRange(trip.startDate, trip.endDate)}`
    : 'No trip in your library covers these dates.';
}

/**
 * GPX files from the watched folder, waiting in the Inbox. Nothing is added without your tap. The
 * section is hidden when the folder is off or nothing is waiting. See docs/specs/gps-trails.md#watched-folder.
 */
export function ImportedTrails() {
  const session = useSession();
  const [version, setVersion] = useState(0);
  const imports = useApi('/api/trail-imports', undefined, version);
  const [choosing, setChoosing] = useState<TrailImport | null>(null);
  const [busy, setBusy] = useState<number | null>(null);
  const [problem, setProblem] = useState<{ id: number; text: string } | null>(null);

  const waiting = imports.data?.enabled ? imports.data.waiting : [];
  if (waiting.length === 0) return null;

  async function act(item: TrailImport, action: 'add' | 'ignore', tripId?: number) {
    if (!session) return;
    setBusy(item.id);
    setProblem(null);
    try {
      await apiSend(
        'POST',
        `/api/trail-imports/${item.id}/${action}`,
        session.csrfToken,
        action === 'add' ? { tripId } : undefined,
      );
      setChoosing(null);
      setVersion((current) => current + 1);
    } catch (error) {
      setProblem({
        id: item.id,
        text: error instanceof Error ? error.message : 'That didn’t work. Try again.',
      });
    } finally {
      setBusy(null);
    }
  }

  return (
    <section className="imported-trails" aria-labelledby="imported-trails">
      <h2 className="imported-trails__heading" id="imported-trails">
        GPS trails
      </h2>
      <p className="imported-trails__hint">
        New files in your import folder. Add each one to its trip.
      </p>
      <ul className="imported-trails__list">
        {waiting.map((item) => (
          <li key={item.id} className="imported-trail">
            <h3 className="imported-trail__name">{item.fileName}</h3>
            {item.problem ? (
              <p className="imported-trail__problem">{item.problem}</p>
            ) : (
              <>
                <p className="imported-trail__detail">
                  {item.startUtc && item.endUtc
                    ? trailDates({ startUtc: item.startUtc, endUtc: item.endUtc })
                    : ''}
                  {item.distanceKm !== null ? ` · ${formatKm(item.distanceKm)}` : ''}
                </p>
                <p className="imported-trail__detail">{suggestionText(item.suggestedTrip)}</p>
              </>
            )}
            {problem?.id === item.id && !choosing && <p role="alert">{problem.text}</p>}
            <div className="suggestion__actions">
              {!item.problem && item.suggestedTrip && (
                <button
                  type="button"
                  className="button"
                  disabled={busy === item.id}
                  aria-label={`Add ${item.fileName} to ${item.suggestedTrip.name}`}
                  onClick={() => void act(item, 'add', item.suggestedTrip!.id)}
                >
                  Add to trip
                </button>
              )}
              {!item.problem && (
                <button
                  type="button"
                  className="button button--secondary"
                  disabled={busy === item.id}
                  aria-label={`Choose a trip for ${item.fileName}`}
                  onClick={() => setChoosing(item)}
                >
                  Choose trip
                </button>
              )}
              <button
                type="button"
                className="button button--text"
                disabled={busy === item.id}
                aria-label={`Ignore ${item.fileName}`}
                onClick={() => void act(item, 'ignore')}
              >
                Ignore
              </button>
            </div>
          </li>
        ))}
      </ul>
      {choosing && (
        <ChooseTripSheet
          fileName={choosing.fileName}
          busy={busy === choosing.id}
          problem={problem?.id === choosing.id ? problem.text : null}
          onCancel={() => setChoosing(null)}
          onChoose={(tripId) => void act(choosing, 'add', tripId)}
        />
      )}
    </section>
  );
}
