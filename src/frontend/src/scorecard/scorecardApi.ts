import type { AuthClient } from '../auth/authClient';

/** GET /api/scorecard (spec 0001; spec 0002: needs a session, names its organization). Money arrives as a string. */
export interface ScorecardDto {
  period: string;
  hasData: boolean;
  organizationName: string;
}

/** After this long without an answer the screen shows the error state (spec 0001, AC-6). */
export const SCORECARD_TIMEOUT_MS = 10_000;

function isScorecardDto(value: unknown): value is ScorecardDto {
  if (typeof value !== 'object' || value === null) return false;
  const candidate = value as Record<string, unknown>;
  return (
    typeof candidate.period === 'string' &&
    typeof candidate.hasData === 'boolean' &&
    typeof candidate.organizationName === 'string'
  );
}

/** Through the auth client: a 401 refreshes and retries once; a refused refresh ends the session. */
export async function fetchScorecard(client: AuthClient): Promise<ScorecardDto> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), SCORECARD_TIMEOUT_MS);
  try {
    const response = await client.fetch('/api/scorecard', {
      headers: { Accept: 'application/json' },
      signal: controller.signal,
    });
    if (!response.ok) throw new Error(`scorecard request failed: ${response.status}`);
    const body: unknown = await response.json();
    if (!isScorecardDto(body)) throw new Error('scorecard response has an unexpected shape');
    return body;
  } finally {
    clearTimeout(timer);
  }
}
