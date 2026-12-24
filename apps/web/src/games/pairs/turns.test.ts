import { describe, expect, it } from 'vitest';

import { matched, missed, START, turnUp } from './turns';

const cards = [0, 1, 0, 1].map((pair, at) => ({ photoId: `photo-${at}`, pair }));

describe('turns in Pairs', () => {
  it('records a turn for every second card, matched or missed', () => {
    const miss = turnUp(cards, turnUp(cards, START, 0), 1);
    expect(miss).toEqual({ turns: [[0, 1]], first: null });
    expect(missed(cards, miss.turns)).toEqual([0, 1]);

    const match = turnUp(cards, turnUp(cards, miss, 0), 2);
    expect(missed(cards, match.turns)).toEqual([]);
    expect(matched(cards, match.turns)).toEqual(new Set([0, 2]));
    expect(turnUp(cards, match, 2)).toBe(match);
  });

  it('ignores a second tap on the first card', () => {
    const one = turnUp(cards, START, 0);
    expect(turnUp(cards, one, 0)).toBe(one);
  });
});
