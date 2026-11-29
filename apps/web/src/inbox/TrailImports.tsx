import { useEffect, useRef, useState, type KeyboardEvent } from 'react';

import { apiSend } from '../api/client';
import type { components } from '../api/schema';
import { useApi } from '../api/useApi';
import { formatKm } from '../trip/format';
import { trailDates } from '../trip/TrailSheet';
import { formatDateRange } from '../trips/dates';

export type TrailImportFile = components['schemas']['TrailImportInfo'];

interface TrailImportsProps {
  csrfToken: string | null;
  /** Changes when the inbox reads again, so the section reads again too. */
  refreshKey: unknown;
}

/**
 * The GPS trails section of the inbox: the GPX files in the watched import folder, each with the
 * trip it most likely belongs to. Nothing is added without a tap. With no import folder, the
 * section isn't shown. See docs/specs/gps-trails.md#watched-folder.
 */
export function TrailImports({ csrfToken, refreshKey }: TrailImportsProps) {
  const [version, setVersion] = useState(0);
  const imports = useApi('/api/trail-imports', undefined, `${String(refreshKey)}:${version}`);
  const [busy, setBusy] = useState<number | null>(null);
  const [choosing, setChoosing] = useState<TrailImportFile | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [done, setDone] = useState<string | null>(null);

  if (!imports.data?.enabled || (imports.data.files.length === 0 && !done)) return null;

  async function act(file: TrailImportFile, action: 'add' | 'ignore', tripId?: number) {
    if (!csrfToken) return false;
    setBusy(file.id);
    setProblem(null);
    setDone(null);
    try {
      await apiSend(
        'POST',
        `/api/trail-imports/${file.id}/${action}`,
        csrfToken,
        action === 'add' ? { tripId } : undefined,
      );
      setDone(action === 'add' ? `Added ${file.name}.` : `Ignored ${file.name}.`);
      setVersion((current) => current + 1);
      return true;
    } catch (failure) {
      setProblem(failure instanceof Error ? failure.message : 'That didn’t work. Try again.');
      return false;
    } finally {
      setBusy(null);
    }
  }

  return (
    <section className="trail-imports" aria-labelledby="trail-imports-heading">
      <h2 className="trail-imports__heading" id="trail-imports-heading">
        GPS trails
      </h2>
      <p role="status" className="trail-imports__status">
        {done}
      </p>
      {problem && !choosing && <p role="alert">{problem}</p>}
      <ul className="trail-imports__list">
        {imports.data.files.map((file) => (
          <li key={file.id} className="trail-imports__file">
            <span className="trail-imports__name">{file.name}</span>
            {file.problem ? (
              <span className="trail-imports__detail">{file.problem}</span>
            ) : (
              <>
                {file.startUtc && file.endUtc && file.distanceKm !== null && (
                  <span className="trail-imports__detail">
                    {trailDates({ startUtc: file.startUtc, endUtc: file.endUtc })} ·{' '}
                    {formatKm(file.distanceKm)}
                  </span>
                )}
                <span className="trail-imports__detail">
                  {file.suggested
                    ? `Suggested trip: ${file.suggested.name}`
                    : 'No trip in your library has these dates.'}
                </span>
              </>
            )}
            <div className="trail-imports__actions">
              {!file.problem && file.suggested && (
                <button
                  type="button"
                  className="button"
                  aria-label={`Add ${file.name} to ${file.suggested.name}`}
                  disabled={busy !== null || !csrfToken}
                  onClick={() => void act(file, 'add', file.suggested!.id)}
                >
                  Add to trip
                </button>
              )}
              {!file.problem && (
                <button
                  type="button"
                  className="button button--secondary"
                  aria-label={`Choose a trip for ${file.name}`}
                  disabled={busy !== null || !csrfToken}
                  onClick={() => {
                    setProblem(null);
                    setChoosing(file);
                  }}
                >
                  Choose trip
                </button>
              )}
              <button
                type="button"
                className="button button--text"
                aria-label={`Ignore ${file.name}`}
                disabled={busy !== null || !csrfToken}
                onClick={() => void act(file, 'ignore')}
              >
                Ignore
              </button>
            </div>
          </li>
        ))}
      </ul>
      {choosing && (
        <ChooseTripSheet
          file={choosing}
          busy={busy !== null}
          problem={problem}
          onCancel={() => {
            setChoosing(null);
            setProblem(null);
          }}
          onChoose={(tripId) =>
            void act(choosing, 'add', tripId).then((added) => added && setChoosing(null))
          }
        />
      )}
    </section>
  );
}

interface ChooseTripSheetProps {
  file: TrailImportFile;
  busy: boolean;
  problem: string | null;
  onChoose: (tripId: number) => void;
  onCancel: () => void;
}

/** The sheet that opens for Choose trip: the trips of your library, newest first. */
function ChooseTripSheet({ file, busy, problem, onChoose, onCancel }: ChooseTripSheetProps) {
  const trips = useApi('/api/trips');
  const [chosen, setChosen] = useState<number | null>(file.suggested?.id ?? null);
  const sheet = useRef<HTMLDivElement>(null);

  // Focus starts in the sheet, and returns to where it was when the sheet closes.
  useEffect(() => {
    const before = document.activeElement as HTMLElement | null;
    sheet.current?.querySelector<HTMLElement>('input, button')?.focus();
    return () => before?.focus?.();
  }, [trips.data]);

  function onKeyDown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      onCancel();
      return;
    }
    if (event.key !== 'Tab') return;
    // Tab stays inside the sheet while it's open.
    const controls = sheet.current!.querySelectorAll<HTMLElement>('input, button:not([disabled])');
    const first = controls[0]!;
    const last = controls[controls.length - 1]!;
    if (event.shiftKey && document.activeElement === first) {
      event.preventDefault();
      last.focus();
    } else if (!event.shiftKey && document.activeElement === last) {
      event.preventDefault();
      first.focus();
    }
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
      {/* eslint-disable-next-line jsx-a11y/no-noninteractive-element-interactions -- Escape and Tab are handled for the whole dialog. */}
      <div
        className="sheet"
        role="dialog"
        aria-modal="true"
        aria-labelledby="choose-trip-title"
        ref={sheet}
        onKeyDown={onKeyDown}
      >
        <h2 className="state__title" id="choose-trip-title">
          Choose a trip for {file.name}
        </h2>
        {trips.loading && <p role="status">Loading your trips…</p>}
        {trips.error && <p role="alert">{trips.error}</p>}
        {trips.data && trips.data.length === 0 && (
          <p>Your library has no trips yet. Add a trip from the inbox first.</p>
        )}
        {trips.data && trips.data.length > 0 && (
          <fieldset className="trail-imports__trips">
            <legend>Trip</legend>
            {trips.data.map((trip) => (
              <label key={trip.id} className="trail-imports__trip">
                <input
                  type="radio"
                  name="choose-trip"
                  value={trip.id}
                  checked={chosen === trip.id}
                  onChange={() => setChosen(trip.id)}
                />
                <span>
                  {trip.name}
                  <span className="trail-imports__detail">
                    {' '}
                    · {formatDateRange(trip.startDate, trip.endDate)}
                  </span>
                </span>
              </label>
            ))}
          </fieldset>
        )}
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
          <button type="button" className="button button--secondary" onClick={onCancel}>
            Cancel
          </button>
        </div>
      </div>
    </div>
  );
}
