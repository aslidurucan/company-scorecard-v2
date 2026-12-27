import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { editQuotePath, focusIfLost, jobPath, takeFocusLost, winQuotePath } from '../navigation';
import { t } from '../strings.tr';
import { formatAmount, formatDay } from './amount';
import { ConflictAlert, useSave } from './formParts';
import { OutcomeForm } from './OutcomeForm';
import { fetchQuote, sendQuote, type QuoteDetail as Quote, type SaveAnswer } from './quotesApi';
import { RevisionForm } from './RevisionForm';

type State = { kind: 'loading' } | { kind: 'ready'; quote: Quote } | { kind: 'not-found' } | { kind: 'error' };

interface QuoteDetailProps {
  id: string;
  /** The quote changed, or is not what the list says: the list reads itself again. */
  onChanged: () => void;
}

/** The chosen quote beside the list: fields, what can be done now, every revision (spec 0004, Req 10; closing: spec 0006). */
export function QuoteDetail({ id, onChanged }: QuoteDetailProps) {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  /** The quote on the screen is being read again: nothing may be changed from the old one (Req 11). */
  const [rereading, setRereading] = useState(false);
  const [form, setForm] = useState<'revise' | 'lose' | 'abandon' | null>(null);
  const [conflict, setConflict] = useState(false);
  const [refused, setRefused] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  /** What was on the screen may have held the focus: the quote or a pressed "Tekrar dene". */
  const replacedRef = useRef(false);

  const load = useCallback(() => {
    let active = true;
    fetchQuote(client, id).then(
      (answer) => {
        if (!active) return;
        setRereading(false);
        if (answer.kind === 'ok') setState({ kind: 'ready', quote: answer.data });
        else setState({ kind: answer.kind === 'not-found' ? 'not-found' : 'error' });
      },
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client, id]);

  useEffect(() => load(), [load]);

  // Opened by saving the form or by "Geri dön": the focus goes to the quote, unless the user has already moved it elsewhere.
  useEffect(() => {
    if (state.kind === 'ready' && takeFocusLost()) focusIfLost(headingRef.current);
  }, [state.kind]);

  // An answer put another screen in the place of the one that was used (spec 0006, AC-18).
  useEffect(() => {
    if (state.kind === 'loading') return;
    if (replacedRef.current) focusIfLost(headingRef.current);
    replacedRef.current = state.kind === 'ready';
  }, [state.kind]);

  const reload = () => {
    setConflict(false);
    setRefused(false);
    setForm(null);
    headingRef.current?.focus(); // the button that was pressed goes away
    setRereading(true);
    load();
  };

  const onAnswer = (answer: SaveAnswer) => {
    if (answer.kind === 'ok') reload();
    else if (answer.kind === 'conflict') setConflict(true);
    else if (answer.kind === 'invalid') setRefused(true);
    else setState({ kind: answer.kind === 'not-found' ? 'not-found' : 'error' });
  };
  const { pending, failed, run } = useSave(onAnswer, onChanged);

  if (state.kind === 'loading') {
    return (
      <section className="panel" aria-busy="true">
        <p role="status" className="visually-hidden">
          {t.quotes.detailLoading}
        </p>
        <div className="form">
          <div className="skeleton skeleton-value" />
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </div>
      </section>
    );
  }

  if (state.kind === 'error') {
    return (
      <div role="alert" className="error-box">
        <p ref={headingRef} tabIndex={-1} className="error-title">{t.quotes.detailErrorTitle}</p>
        <p className="muted">{t.quotes.errorBody}</p>
        <button
          type="button"
          className="primary-button"
          onClick={() => {
            replacedRef.current = true;
            setState({ kind: 'loading' });
            load();
          }}
        >
          {t.quotes.retry}
        </button>
      </div>
    );
  }

  if (state.kind === 'not-found') {
    return (
      <section className="notice-box">
        <h2 ref={headingRef} tabIndex={-1}>
          {t.quotes.notFoundTitle}
        </h2>
        <p className="notice-body">{t.quotes.notFoundBody}</p>
      </section>
    );
  }

  const { quote } = state;
  const current = quote.revisions[0]!;
  const canSend = quote.actions.includes('send');
  const canWin = quote.outcomes.includes('win');
  const cancelForm = () => {
    setForm(null);
    headingRef.current?.focus();
  };
  return (
    <>
      <section aria-label={t.quotes.detailLabel} className="panel quote-detail" aria-busy={rereading}>
        {rereading && (
          <p role="status" className="hint">
            {t.quotes.detailLoading}
          </p>
        )}
        <div>
          <p className="quote-number">{t.quotes.numberAndRevision(quote.number, current.number)}</p>
          <h2 ref={headingRef} tabIndex={-1}>
            {quote.title}
          </h2>
        </div>
        <dl className="detail-list">
          <dt>{t.quotes.details.customer}</dt>
          <dd>{quote.customer}</dd>
          <dt>{t.quotes.details.amount}</dt>
          <dd className="strong">{t.quotes.withoutVat(formatAmount(current.amount))}</dd>
          <dt>{t.quotes.details.status}</dt>
          <dd>{t.quotes.statusNames[quote.status]}</dd>
          {quote.closedOn ? (
            <>
              <dt>{t.quotes.details.closedOn}</dt>
              <dd>{formatDay(quote.closedOn)}</dd>
            </>
          ) : (
            <>
              <dt>{t.quotes.details.validUntil}</dt>
              <dd>{quote.expired ? t.quotes.expiredDay(formatDay(current.validUntil)) : formatDay(current.validUntil)}</dd>
            </>
          )}
          {quote.lossReason && (
            <>
              <dt>{t.quotes.details.lossReason}</dt>
              <dd>{t.quotes.lossReasons[quote.lossReason]}</dd>
            </>
          )}
          {quote.closingNote && (
            <>
              <dt>{t.quotes.details.closingNote}</dt>
              <dd className="multiline">{quote.closingNote}</dd>
            </>
          )}
          <dt>{t.quotes.details.owner}</dt>
          <dd>{quote.owner}</dd>
        </dl>
        {quote.job && (
          <AppLink className="secondary-button" to={jobPath(quote.job.id)}>
            {t.quotes.openJob(quote.job.number)}
          </AppLink>
        )}
        {form === null && quote.actions.length > 0 && (
          <div className="button-row">
            {quote.actions.includes('edit') && (
              <AppLink className="secondary-button" to={editQuotePath(quote.id)}>
                {t.quotes.edit}
              </AppLink>
            )}
            {quote.actions.includes('revise') && (
              <button type="button" className="secondary-button" disabled={pending || rereading} onClick={() => setForm('revise')}>
                {t.quotes.revise}
              </button>
            )}
            {canSend && (
              <button
                type="button"
                className="primary-button"
                disabled={pending || rereading}
                onClick={() => {
                  setRefused(false);
                  void run(() => sendQuote(client, quote.id, quote.version));
                }}
              >
                {pending ? t.quotes.saving : t.quotes.send}
              </button>
            )}
          </div>
        )}
        {form === null && canSend && <p className="hint">{t.quotes.sendHint}</p>}
        {refused && (
          <p role="alert" className="form-alert">
            {quote.actions.includes('edit') ? t.quotes.expiredDraft : t.quotes.expiredRevision}
          </p>
        )}
        {failed && (
          <p role="alert" className="form-alert">
            {t.quotes.sendFailed}
          </p>
        )}
        {form === null && quote.outcomes.length > 0 && (
          <div className="outcomes">
            <h3 className="outcomes-title">{t.quotes.closeTitle}</h3>
            <div className="button-row">
              {canWin && (
                <AppLink className="primary-link" to={winQuotePath(quote.id)} movesFocus>
                  {t.quotes.statusNames.KAZANILDI}
                </AppLink>
              )}
              {quote.outcomes.includes('lose') && (
                <button type="button" className="secondary-button" disabled={pending || rereading} onClick={() => setForm('lose')}>
                  {t.quotes.statusNames.KAYBEDILDI}
                </button>
              )}
              {quote.outcomes.includes('abandon') && (
                <button type="button" className="secondary-button" disabled={pending || rereading} onClick={() => setForm('abandon')}>
                  {t.quotes.statusNames.VAZGECILDI}
                </button>
              )}
            </div>
            {quote.status === 'REVIZYONDA' && <p className="hint">{t.quotes.sendBeforeWin}</p>}
          </div>
        )}
      </section>
      {conflict && (
        <ConflictAlert
          onReload={() => {
            reload();
            onChanged();
          }}
        />
      )}
      {form === 'revise' && (
        <RevisionForm
          quote={quote}
          onAnswer={onAnswer}
          onSaved={onChanged}
          onCancel={cancelForm}
        />
      )}
      {(form === 'lose' || form === 'abandon') && (
        <OutcomeForm quote={quote} outcome={form} onAnswer={onAnswer} onSaved={onChanged} onCancel={cancelForm} />
      )}
      <section aria-label={t.quotes.history} className="panel">
        <h3 className="history-title">{t.quotes.history}</h3>
        <ol className="history">
          {quote.revisions.map((revision) => (
            <li key={revision.number}>
              <span className="history-number">{t.quotes.revision(revision.number)}</span>
              <div>
                <p className="history-text">
                  <span className="strong">{formatAmount(revision.amount)}</span> · {revision.note ?? t.quotes.noNote}
                </p>
                <p className="hint">{t.quotes.revisionDays(formatDay(revision.date), formatDay(revision.validUntil))}</p>
              </div>
            </li>
          ))}
        </ol>
        <p className="hint">{t.quotes.historyHint}</p>
      </section>
    </>
  );
}
