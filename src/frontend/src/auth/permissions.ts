import type { Profile } from './authClient';

/** The permission codes of the RBAC matrix (spec 0003; server: Permission.Code). */
export const PERMISSIONS = {
  scorecardRead: 'scorecard.read',
  usersRead: 'users.read',
  quotesRead: 'quotes.read',
  jobsRead: 'jobs.read',
  expensesRead: 'expenses.read',
  targetsWrite: 'targets.write',
  quotesWrite: 'quotes.write',
  usersWrite: 'users.write',
} as const;

export type PermissionCode = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];

/** Visibility only: what the menu and the routes show. Every request is still checked by the server. */
export function can(profile: Profile | null | undefined, permission: PermissionCode): boolean {
  return profile?.permissions.includes(permission) ?? false;
}
