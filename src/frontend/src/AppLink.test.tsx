import { createEvent, fireEvent, render, screen } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { AppLink } from './AppLink';

/** Clicks the link; true when the app took the click over from the browser. */
function click(init: MouseEventInit = {}) {
  const link = screen.getByRole('link', { name: 'Ayarlar' });
  const event = createEvent.click(link, init);
  let taken = false;
  // Seen after React's handler; then stopped, because jsdom cannot navigate.
  const observe = (seen: Event) => {
    taken = seen.defaultPrevented;
    seen.preventDefault();
  };
  window.addEventListener('click', observe, { once: true });
  fireEvent(link, event);
  return taken;
}

describe('AppLink (spec 0003, review round 1, L-2)', () => {
  beforeEach(() => window.history.replaceState(null, '', '/'));

  it('düz tıklama → sayfa yenilenmeden gezinir', () => {
    const onNavigate = vi.fn();
    render(
      <AppLink to="/ayarlar/kullanicilar" onNavigate={onNavigate}>
        Ayarlar
      </AppLink>,
    );

    expect(click()).toBe(true);
    expect(window.location.pathname).toBe('/ayarlar/kullanicilar');
    expect(onNavigate).toHaveBeenCalledOnce();
  });

  it.each([
    ['Ctrl', { ctrlKey: true }],
    ['Cmd', { metaKey: true }],
    ['Shift', { shiftKey: true }],
    ['Alt', { altKey: true }],
    ['orta tuş', { button: 1 }],
  ])('%s + tıklama tarayıcıya kalır', (_, init) => {
    const onNavigate = vi.fn();
    render(
      <AppLink to="/ayarlar/kullanicilar" onNavigate={onNavigate}>
        Ayarlar
      </AppLink>,
    );

    expect(click(init)).toBe(false);
    expect(window.location.pathname).toBe('/');
    expect(onNavigate).not.toHaveBeenCalled();
  });
});
