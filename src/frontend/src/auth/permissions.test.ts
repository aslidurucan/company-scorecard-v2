import { describe, expect, it } from 'vitest';
import { profileOf } from '../test/auth';
import { can, PERMISSIONS } from './permissions';

describe('izin kodları (spec 0005, 0010)', () => {
  // Written out, not derived: the same list the server's RolePermissionsTests.Codes_AreStableAndUnique pins.
  it('istemcinin kodları sunucudakilerle aynı (CB-3)', () => {
    expect(Object.values(PERMISSIONS)).toEqual([
      'scorecard.read',
      'users.read',
      'quotes.read',
      'jobs.read',
      'expenses.read',
      'targets.write',
      'quotes.write',
      'users.write',
    ]);
  });

  it('teklif yazma yalnız Sahip ve Satış profilinde var (CB-1, CB-3)', () => {
    expect(can(profileOf('Sahip'), PERMISSIONS.quotesWrite)).toBe(true);
    expect(can(profileOf('Satış'), PERMISSIONS.quotesWrite)).toBe(true);
    expect(can(profileOf('Finans'), PERMISSIONS.quotesWrite)).toBe(false);
    expect(can(profileOf('Görüntüleyici'), PERMISSIONS.quotesWrite)).toBe(false);
    expect(can(null, PERMISSIONS.quotesWrite)).toBe(false);
  });

  it('kullanıcı yönetimi yazma yalnız Sahip profilinde var (0010 CB-1, CB-3)', () => {
    expect(can(profileOf('Sahip'), PERMISSIONS.usersWrite)).toBe(true);
    expect(can(profileOf('Satış'), PERMISSIONS.usersWrite)).toBe(false);
    expect(can(profileOf('Finans'), PERMISSIONS.usersWrite)).toBe(false);
    expect(can(profileOf('Görüntüleyici'), PERMISSIONS.usersWrite)).toBe(false);
    expect(can(null, PERMISSIONS.usersWrite)).toBe(false);
  });
});
