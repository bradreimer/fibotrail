// Stat tile values. Intention: a long number stays inside its tile on a phone, and a short one keeps
// the full size (#229). Method: StatValue hands an estimate of the value's width to the CSS, and
// trip.css caps the font size by the tile's width divided by that estimate.

import { readFileSync } from 'node:fs';
import path from 'node:path';

import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { StatValue, statValueEms } from './StatValue';

const css = readFileSync(path.join(import.meta.dirname, '../styles/trip.css'), 'utf8').replace(
  /\/\*[\s\S]*?\*\//g,
  '',
);

function rule(selector: string): string {
  const escaped = selector.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  return css.match(new RegExp(`(?:^|\\})\\s*${escaped}\\s*\\{([^}]*)\\}`))?.[1] ?? '';
}

describe('statValueEms', () => {
  it('counts each digit as the widest digit, 0.65 em', () => {
    expect(statValueEms('8')).toBeCloseTo(0.65);
    expect(statValueEms('111')).toBeCloseTo(1.95);
  });

  it('counts commas, spaces, and slashes as narrower', () => {
    // Measured in Chromium: "28,838" draws at 3.13 em, and "3 / 7" at 1.99 em.
    expect(statValueEms('28,838')).toBeCloseTo(3.51);
    expect(statValueEms('3 / 7')).toBeCloseTo(2.26);
  });

  it('is never narrower than the measured width', () => {
    const measured: [string, number][] = [
      ['28,838', 3.129],
      ['3 / 7', 1.985],
      ['1,234,567', 4.345],
      ['00000', 3.243],
    ];
    for (const [value, ems] of measured) expect(statValueEms(value)).toBeGreaterThanOrEqual(ems);
  });

  it('is 0 for an empty value', () => {
    expect(statValueEms('')).toBe(0);
  });
});

describe('StatValue', () => {
  it('renders the value and its unit, and hands its width to the CSS', () => {
    const { container } = render(<StatValue value="28,838" unit="km" />);
    const value = container.querySelector('.stat__value') as HTMLElement;
    expect(value.textContent).toBe('28,838 km');
    expect(value.style.getPropertyValue('--stat-value-ems')).toBe('3.51');
    expect(value.querySelector('.stat__unit')?.textContent).toBe(' km');
  });

  it('renders no unit when there is none', () => {
    const { container } = render(<StatValue value="8" />);
    expect(container.querySelector('.stat__unit')).toBeNull();
  });
});

describe('stat tile layout', () => {
  it('makes each tile a size container that can shrink', () => {
    expect(rule('.stat')).toMatch(/container-type:\s*inline-size/);
    expect(rule('.stat')).toMatch(/min-width:\s*0/);
  });

  it('caps the value size by the tile width over the value width', () => {
    expect(rule('.stat__value')).toMatch(
      /font-size:\s*min\(var\(--fibo-text-h2\),\s*calc\(100cqi \/ var\(--stat-value-ems, 1\)\)\)/,
    );
  });
});
