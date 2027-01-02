import { useEffect, useId, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { invitationLink, USERS_PATH } from '../navigation';
import { t } from '../strings.tr';
import { formatMoment, type InvitationReadyData } from './invitationsApi';

/** "Davet hazır": the link, shown this once, after an invitation is made or renewed (spec 0008, Req 2 and 4). */
export function InvitationReady({ message, ready }: { message: string; ready: InvitationReadyData }) {
  const texts = t.invitations;
  const [copy, setCopy] = useState<'copied' | 'failed' | null>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const linkRef = useRef<HTMLInputElement>(null);
  const linkId = useId();

  // The button that brought this went away with its page.
  useEffect(() => headingRef.current?.focus(), []);

  const copyLink = async () => {
    setCopy(null);
    try {
      await navigator.clipboard.writeText(invitationLink(ready.token)); // missing over plain http: throws, as a refusal does
      setCopy('copied');
    } catch {
      linkRef.current?.focus();
      linkRef.current?.select();
      setCopy('failed');
    }
  };

  return (
    <section className="panel form-panel">
      <h1 ref={headingRef} tabIndex={-1}>
        {texts.readyTitle}
      </h1>
      <p role="status" className="form-done">
        {message}
      </p>
      <div className="form-field">
        <label htmlFor={linkId} className="form-label">
          {texts.link}
        </label>
        <input ref={linkRef} id={linkId} className="field" type="text" readOnly value={invitationLink(ready.token)} />
      </div>
      <p className="notice-body">
        {texts.linkInfo(formatMoment(ready.expiresAt))} <strong>{texts.shownOnce}</strong>
      </p>
      <p role="status" className={copy === null ? 'visually-hidden' : 'copy-result'}>
        {copy === 'copied' && texts.copied}
        {copy === 'failed' && texts.copyFailed}
      </p>
      <div className="button-row">
        <button type="button" className="primary-button" onClick={() => void copyLink()}>
          {texts.copy}
        </button>
        <AppLink className="secondary-button" to={USERS_PATH}>
          {texts.backToUsers}
        </AppLink>
      </div>
    </section>
  );
}
