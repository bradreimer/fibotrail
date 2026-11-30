import type { CSSProperties } from 'react';

// Widths of the display font's glyphs, in em, measured in Chromium from the bundled Fraunces
// Variable on 2026-11-29. The digits range from 0.45 em ("1") to 0.65 em ("0"), so every digit
// counts as the widest one, and a value never comes out narrower than it draws.
const GLYPH_EMS: Record<string, number> = { ',': 0.26, '.': 0.26, ' ': 0.23, '/': 0.5 };
const WIDEST_EMS = 0.65;

/** The width of a stat value in the display font, in em. An estimate that errs wide. See #229. */
export function statValueEms(value: string): number {
  return [...value].reduce((sum, glyph) => sum + (GLYPH_EMS[glyph] ?? WIDEST_EMS), 0);
}

/**
 * The value of a stat tile, with an optional unit. It hands its width to the CSS in
 * `--stat-value-ems`, so `.stat__value` can shrink a long number to fit the tile and keep a short
 * one at full size (#229).
 */
export function StatValue({ value, unit }: { value: string; unit?: string }) {
  const style = { '--stat-value-ems': statValueEms(value).toFixed(2) } as CSSProperties;
  return (
    <span className="stat__value" style={style}>
      {value}
      {unit && <span className="stat__unit"> {unit}</span>}
    </span>
  );
}
