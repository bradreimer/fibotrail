import { readFileSync } from 'node:fs';
import path from 'node:path';

import { describe, expect, it } from 'vitest';

import { contrastRatio, declarations, resolve } from '../../accessibility/contrast';

/*
 * The selected ring and the hint ring must show on every region color. Each ring is two tones, so
 * the check is that at least one tone reaches 3:1 (WCAG 2.2 AA for the edges of controls) on each
 * region, and that the colored tone does in particular.
 */
const css = readFileSync(path.join(import.meta.dirname, 'stamps.css'), 'utf8');
const darkStart = css.indexOf('@media (prefers-color-scheme: dark)');
const light = declarations(css.slice(0, darkStart));
const dark = new Map([
  ...light,
  ...declarations(css.slice(darkStart, css.indexOf('}', css.indexOf('.stamps {', darkStart)))),
]);

const CONTROL = 3;
const REGIONS = Array.from({ length: 8 }, (_, i) => `--stamps-region-${i}`);
const RINGS = ['--stamps-ring-select', '--stamps-ring-hint'];

describe.each([
  ['light', light],
  ['dark', dark],
] as const)('Stamps rings in %s mode', (_mode, tokens) => {
  it.each(RINGS.flatMap((ring) => REGIONS.map((region) => ({ ring, region }))))(
    '$ring on $region is at least 3:1',
    ({ ring, region }) => {
      const ratio = contrastRatio(resolve(ring, tokens), resolve(region, tokens));
      expect(ratio).toBeGreaterThanOrEqual(CONTROL);
    },
  );

  it.each(RINGS)('%s stands out from its inner ring', (ring) => {
    const ratio = contrastRatio(resolve(ring, tokens), resolve('--stamps-ring-inner', tokens));
    expect(ratio).toBeGreaterThanOrEqual(CONTROL);
  });
});
