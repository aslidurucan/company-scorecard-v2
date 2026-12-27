import '@testing-library/jest-dom/vitest';
import { cleanup } from '@testing-library/react';
import { afterEach, beforeEach, vi } from 'vitest';

/**
 * A browser takes the focus from a control that is disabled while it has it; jsdom leaves it there, which hid a lost
 * focus behind green tests (spec 0006, VERIFY round 1, M-1). A disabled control cannot be blurred in jsdom, so the
 * focus leaves with an element that is removed.
 */
new MutationObserver(() => {
  if (!document.activeElement?.matches(':disabled')) return;
  const passing = document.body.appendChild(document.createElement('button'));
  passing.focus();
  passing.remove();
}).observe(document, { subtree: true, attributes: true, attributeFilter: ['disabled'] });

let phone = false;

/** Simulate a phone (≤ 480 px) or a desktop viewport; jsdom has no layout (plan 0001, AC-7). */
export function setPhone(value: boolean): void {
  phone = value;
}

beforeEach(() => {
  phone = false;
  vi.stubGlobal(
    'matchMedia',
    vi.fn((query: string) => ({
      matches: query === '(max-width: 480px)' ? phone : false,
      media: query,
      onchange: null,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
      addListener: vi.fn(),
      removeListener: vi.fn(),
      dispatchEvent: vi.fn(),
    })),
  );
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.useRealTimers();
});
