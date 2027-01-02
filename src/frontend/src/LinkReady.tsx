import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { formatMoment } from './invitations/invitationsApi';
import { t } from './strings.tr';

interface LinkReadyProps {
  title: string;
  message: string;
  label: string;
  link: string;
  expiresAt: string;
  /** The way back, next to the copy button. */
  children: ReactNode;
}

/** A secret link, shown this once (specs 0008 and 0011): the one who made it takes it to the person. */
export function LinkReady({ title, message, label, link, expiresAt, children }: LinkReadyProps) {
  const texts = t.linkReady;
  const [copy, setCopy] = useState<'copied' | 'failed' | null>(null);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const linkRef = useRef<HTMLInputElement>(null);
  const linkId = useId();

  // The button that brought this went away with its page.
  useEffect(() => headingRef.current?.focus(), []);

  const copyLink = async () => {
    setCopy(null);
    try {
      await navigator.clipboard.writeText(link); // missing over plain http: throws, as a refusal does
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
        {title}
      </h1>
      <p role="status" className="form-done">
        {message}
      </p>
      <div className="form-field">
        <label htmlFor={linkId} className="form-label">
          {label}
        </label>
        <input ref={linkRef} id={linkId} className="field" type="text" readOnly value={link} />
      </div>
      <p className="notice-body">
        {texts.info(formatMoment(expiresAt))} <strong>{texts.shownOnce}</strong>
      </p>
      <p role="status" className={copy === null ? 'visually-hidden' : 'copy-result'}>
        {copy === 'copied' && texts.copied}
        {copy === 'failed' && texts.copyFailed}
      </p>
      <div className="button-row">
        <button type="button" className="primary-button" onClick={() => void copyLink()}>
          {texts.copy}
        </button>
        {children}
      </div>
    </section>
  );
}
