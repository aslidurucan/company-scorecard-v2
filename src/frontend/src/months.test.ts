import { describe, expect, it } from 'vitest';
import { addMonths, formatMonth, formatQuarter, monthsFrom } from './months';

describe('aylar (spec 0006)', () => {
  it('ay ve çeyrek adları', () => {
    expect(['2026-01', '2026-08', '2026-12'].map(formatMonth)).toEqual(['Ocak 2026', 'Ağustos 2026', 'Aralık 2026']);
    expect(formatQuarter('2026-Q4')).toBe('2026 4. çeyrek');
  });

  it('ay ekleme yıl döner', () => {
    expect(monthsFrom('2026-11', 4)).toEqual(['2026-11', '2026-12', '2027-01', '2027-02']);
    expect(addMonths('2026-12', 59)).toBe('2031-11');
  });
});
