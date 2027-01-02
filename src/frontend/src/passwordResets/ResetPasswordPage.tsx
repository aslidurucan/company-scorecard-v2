import { useCallback, useRef } from 'react';
import { NewPasswordPage, type Notice } from '../auth/NewPasswordForm';
import { t } from '../strings.tr';
import { completePasswordReset, previewPasswordReset, type PasswordResetPreview } from './passwordResetsApi';

const texts = t.resetPassword;
const fields = t.invitations.fields;

const NOTICES: Record<'ok' | 'invalid' | 'uncertain', Notice> = {
  ok: { title: texts.doneTitle, body: texts.doneBody, signIn: true },
  invalid: { title: texts.invalidTitle, body: texts.invalidBody },
  uncertain: { title: texts.uncertainTitle, body: texts.uncertainBody, signIn: true },
};

const describe = ({ organizationName, name, email }: PasswordResetPreview) => ({
  intro: texts.intro,
  email,
  details: [
    [fields.name, name],
    [fields.email, email],
    [fields.organization, organizationName],
  ] as [string, string][],
});

/** The page of someone who forgot their password (spec 0011, Req 4). `token` is what follows the # in the link. */
export function ResetPasswordPage({ token }: { token: string }) {
  const unansweredRef = useRef(false);
  const preview = useCallback(() => previewPasswordReset(token), [token]);

  /** An earlier try without an answer may have saved the password and used the link up: then "invalid" does not say it failed. */
  const save = async (password: string) => {
    try {
      const answer = await completePasswordReset(token, password);
      return answer.kind === 'invalid' && unansweredRef.current ? ({ kind: 'uncertain' } as const) : answer;
    } catch (error) {
      unansweredRef.current = true;
      throw error;
    }
  };

  return <NewPasswordPage texts={texts} preview={preview} describe={describe} save={save} notices={NOTICES} />;
}
