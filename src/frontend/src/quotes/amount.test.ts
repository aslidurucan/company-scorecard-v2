import { describe, expect, it } from 'vitest';
import { formatAmount, formatDay, toApiAmount, toTypedAmount } from './amount';

describe('tutar yazımı (spec 0004, Req 1 ve 13)', () => {
  it.each([
    ['1250000', '1250000'],
    ['1.250.000', '1250000'],
    ['1.250.000,50', '1250000.50'],
    ['1250000,5', '1250000.5'],
    [' 0,01 ', '0.01'],
    ['999.999.999,99', '999999999.99'],
    ['0', '0'], // readable; the server refuses its size
    ['1.000.000.000', '1000000000'],
  ])('%s kabul edilir', (typed, api) => expect(toApiAmount(typed)).toBe(api));

  it.each(['', ' ', '1250.50', '1,250.50', '1.25', '1.2500', '12.50.000', '0.500', '1,234', '1,', ',5', '-5', '+5', '1e5', '₺5', '1 250', 'beş', '٣'])(
    '"%s" tahmin edilmez, reddedilir',
    (typed) => expect(toApiAmount(typed)).toBeNull(),
  );

  it.each([
    ['395000.00', '₺395.000'],
    ['395000.50', '₺395.000,50'],
    ['0.01', '₺0,01'],
    ['999.00', '₺999'],
    ['1000.00', '₺1.000'],
    ['1999999999999.98', '₺1.999.999.999.999,98'], // a total beyond what a number holds exactly in kuruş arithmetic
    ['0.00', '₺0'],
  ])('%s → %s', (api, shown) => expect(formatAmount(api)).toBe(shown));

  it.each(['395000.50', '1250000.00', '7.05'])('forma dolan %s aynı tutarla geri gider', (api) =>
    expect(Number(toApiAmount(toTypedAmount(api)))).toBe(Number(api)),
  );

  it('gün: gg.aa.yyyy', () => expect(formatDay('2026-12-31')).toBe('31.12.2026'));
});
