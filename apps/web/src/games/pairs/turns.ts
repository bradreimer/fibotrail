/** A card as the server deals it. Two cards to match share a pair number. */
export interface Card {
  photoId: string;
  pair: number;
}

/** The board: the turns so far (two positions each), and a first card waiting for its second. */
export interface Board {
  turns: number[][];
  first: number | null;
}

export const START: Board = { turns: [], first: null };

/** The positions that are matched, and so stay face up. */
export function matched(cards: readonly Card[], turns: readonly number[][]): Set<number> {
  const found = new Set<number>();
  for (const [a, b] of turns as [number, number][]) {
    if (cards[a]?.pair === cards[b]?.pair) found.add(a).add(b);
  }
  return found;
}

/** The two cards of the last turn when it was a miss, or an empty list. */
export function missed(cards: readonly Card[], turns: readonly number[][]): number[] {
  const last = turns[turns.length - 1];
  if (!last) return [];
  const [a, b] = last as [number, number];
  return cards[a]?.pair === cards[b]?.pair ? [] : [a, b];
}

/** The board after a tap on a card. A matched card, or the waiting first card, changes nothing. */
export function turnUp(cards: readonly Card[], board: Board, at: number): Board {
  if (at === board.first || matched(cards, board.turns).has(at)) return board;
  if (board.first === null) return { turns: board.turns, first: at };
  return { turns: [...board.turns, [board.first, at]], first: null };
}
