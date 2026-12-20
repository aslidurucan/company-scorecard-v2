/** GET /api/scorecard (spec 0001). Money never arrives here yet; when it does it is a string. */
export interface ScorecardDto {
  period: string;
  hasData: boolean;
}

/** After this long without an answer the screen shows the error state (spec 0001, AC-6). */
export const SCORECARD_TIMEOUT_MS = 10_000;

function isScorecardDto(value: unknown): value is ScorecardDto {
  if (typeof value !== 'object' || value === null) return false;
  const candidate = value as Record<string, unknown>;
  return typeof candidate.period === 'string' && typeof candidate.hasData === 'boolean';
}

export async function fetchScorecard(): Promise<ScorecardDto> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), SCORECARD_TIMEOUT_MS);
  try {
    const response = await fetch('/api/scorecard', {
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
