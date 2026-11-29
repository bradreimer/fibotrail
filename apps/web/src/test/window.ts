import { act } from '@testing-library/react';

type Listener = () => void;

const listeners = new Set<Listener>();
let width = 1024;
let reduceMotion = true;

/**
 * Stands in for window.matchMedia, which jsdom doesn't have. It answers min-width queries, and
 * the reduced motion query with `reducedMotion`, which is on unless a test turns it off.
 */
export function installMatchMedia(initialWidth: number, reducedMotion = true): void {
  width = initialWidth;
  reduceMotion = reducedMotion;
  listeners.clear();
  window.matchMedia = ((query: string) => {
    const min = Number(/min-width:\s*(\d+)px/.exec(query)?.[1] ?? 0);
    return {
      media: query,
      get matches() {
        if (query.includes('prefers-reduced-motion')) return reduceMotion;
        return width >= min;
      },
      addEventListener: (_: string, listener: Listener) => listeners.add(listener),
      removeEventListener: (_: string, listener: Listener) => listeners.delete(listener),
    };
  }) as unknown as typeof window.matchMedia;
}

/** Changes the window width, as a rotation or a resize does. */
export function resizeTo(newWidth: number): void {
  act(() => {
    width = newWidth;
    listeners.forEach((listener) => listener());
  });
}
