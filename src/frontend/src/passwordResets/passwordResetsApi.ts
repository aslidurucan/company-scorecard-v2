import { isBody, texts } from '../api';
import { previewLink, sendPassword } from '../invitations/invitationsApi';

/** Whose password the link renews. */
export interface PasswordResetPreview {
  organizationName: string;
  name: string;
  email: string;
}

type LinkRefusal = { kind: 'invalid' } | { kind: 'rate-limited' };

const REFUSALS: Record<string, LinkRefusal> = {
  'urn:scorecard:password-resets:invalid': { kind: 'invalid' },
  'urn:scorecard:password-resets:rate-limited': { kind: 'rate-limited' },
};

const isPreview = (body: unknown): body is PasswordResetPreview => isBody(body) && texts(body, 'organizationName', 'name', 'email');

export const previewPasswordReset = (token: string) => previewLink('/api/password-resets/preview', token, isPreview, REFUSALS);

export const completePasswordReset = (token: string, password: string) =>
  sendPassword('/api/password-resets/complete', token, password, REFUSALS);
