import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it } from 'vitest';
import { App } from './App';
import { json, renderWithAuth, signedIn, unauthorized } from './test/auth';

const scorecard = () => json(200, { period: '2026 Q4', hasData: false, organizationName: 'Boreas Mühendislik' });

describe('App', () => {
  beforeEach(() => window.history.replaceState(null, '', '/'));

  it('oturumsuz → giriş', async () => {
    renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => unauthorized() } });

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/giris');
    expect(screen.queryByText('Çeyreğin durumu')).toBeNull();
  });

  it('oturumlu → Karne (giriş ekranı açılsa da)', async () => {
    window.history.replaceState(null, '', '/giris');
    renderWithAuth(<App />, { routes: { '/api/auth/refresh': () => signedIn(), '/api/scorecard': scorecard } });

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
    expect(screen.queryByRole('heading', { name: 'Giriş yap' })).toBeNull();
  });

  it('girişte → Karne', async () => {
    window.history.replaceState(null, '', '/giris');
    const user = userEvent.setup();
    renderWithAuth(<App />, {
      routes: { '/api/auth/refresh': () => unauthorized(), '/api/auth/login': () => signedIn(), '/api/scorecard': scorecard },
    });

    await user.type(await screen.findByLabelText('E-posta'), 'sahip@boreas.test');
    await user.type(screen.getByLabelText('Parola'), 'dogru-parola-123');
    await user.keyboard('{Enter}');

    expect(await screen.findByText('Karne — 2026 Q4')).toBeInTheDocument();
    expect(window.location.pathname).toBe('/');
  });

  it('oturum sona erdi → giriş', async () => {
    const refreshes = [signedIn('access-1'), unauthorized()];
    renderWithAuth(<App />, {
      routes: { '/api/auth/refresh': () => refreshes.shift()!, '/api/scorecard': () => unauthorized() },
    });

    expect(await screen.findByRole('heading', { name: 'Giriş yap' })).toBeInTheDocument();
    expect(window.location.pathname).toBe('/giris');
  });
});
