import { useCallback } from 'react';
import { NewPasswordPage, type Notice } from '../auth/NewPasswordForm';
import { t } from '../strings.tr';
import { acceptInvitation, previewInvitation, type InvitationPreview } from './invitationsApi';

const texts = t.accept;
const fields = t.invitations.fields;

const NOTICES: Record<'ok' | 'invalid' | 'unusable', Notice> = {
  ok: { title: texts.doneTitle, body: texts.doneBody, signIn: true },
  invalid: { title: texts.invalidTitle, body: texts.invalidBody },
  unusable: { title: texts.unusableTitle, body: texts.unusableBody },
};

const describe = ({ organizationName, name, email, role }: InvitationPreview) => ({
  intro: texts.invitedBy(organizationName),
  email,
  details: [
    [fields.name, name],
    [fields.email, email],
    [fields.role, role],
  ] as [string, string][],
});

/** The invited person's page (spec 0008, Req 3). `token` is what follows the # in the link. */
export function AcceptInvitationPage({ token }: { token: string }) {
  const preview = useCallback(() => previewInvitation(token), [token]);
  return (
    <NewPasswordPage texts={texts} preview={preview} describe={describe} save={(password) => acceptInvitation(token, password)} notices={NOTICES} />
  );
}
