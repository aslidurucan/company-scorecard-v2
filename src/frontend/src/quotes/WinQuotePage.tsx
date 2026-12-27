import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import type { Errors, SaveAnswer } from '../api';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { FOCUS_LOST, focusIfLost, jobPath, navigate, quotePath, QUOTES_PATH, takeFocusLost } from '../navigation';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { formatAmount, formatDay } from './amount';
import { ConflictAlert, useFocusAfterSave, useFocusOnError, useSave } from './formParts';
import { DistributionFields, fromMonth, newPlan, PlanTable, toPlanInput, withoutEmptyFields, type PlanDraft } from './PlanEditor';
import { fetchQuote, previewWin, winQuote, type JobRef, type PlanPreview, type QuoteDetail } from './quotesApi';

type WinAnswer = SaveAnswer<{ id: string; job: JobRef }>;
/** An answer that is about the quote, not about the plan: the page shows it. */
type QuoteAnswer = Exclude<SaveAnswer<never>, { kind: 'ok' | 'invalid' }>;

type State =
  | { kind: 'loading' }
  | { kind: 'ready'; quote: QuoteDetail }
  | { kind: 'not-possible' }
  | { kind: 'not-found' }
  | { kind: 'forbidden' }
  | { kind: 'error' };

/** A choice is previewed once the user has paused this long. */
export const PREVIEW_DELAY_MS = 300;

const NO_ERRORS: Errors = {};

interface WinFormProps {
  quote: QuoteDetail;
  plan: PlanDraft;
  /** The quote is being read again: nothing may be saved from the old one (Req 11). */
  rereading: boolean;
  onPlanChange: (plan: PlanDraft) => void;
  onAnswer: (answer: QuoteAnswer) => void;
}

function WinForm({ quote, plan, rereading, onPlanChange, onAnswer }: WinFormProps) {
  const { client } = useAuth();
  const [shown, setShown] = useState<{ request: string; preview: PlanPreview } | null>(null);
  const [errors, setErrors] = useState(NO_ERRORS);
  /** The errors a press brought: only these move the focus. */
  const [pressErrors, setPressErrors] = useState(NO_ERRORS);
  /** The last preview could not be fetched: after a pause in typing, or for a press. */
  const [previewFailed, setPreviewFailed] = useState<'typing' | 'press' | null>(null);
  /** The request that was answered without a plan: nothing is on its way any more. */
  const [refusedRequest, setRefusedRequest] = useState<string | null>(null);
  /** A press found an old plan on the screen and brought the current one instead of saving (plan 0006, Risks 5). */
  const [askedToCheck, setAskedToCheck] = useState(false);
  const form = useFocusOnError(pressErrors);
  const boxRef = useRef<HTMLElement>(null);
  const mismatchRef = useRef<HTMLParagraphElement>(null);
  const latestRef = useRef(0); // only the newest preview's answer counts
  const timerRef = useRef<ReturnType<typeof setTimeout>>(undefined);

  const input = toPlanInput(plan);
  const request = JSON.stringify([quote.version, input]); // what the plan on the screen has to answer
  const fresh = shown?.request === request;

  const refuse = (refused: Errors) => {
    setRefusedRequest(request);
    setErrors(refused);
    setPressErrors(refused);
    setShown(null);
  };
  const { pending, failed, run } = useSave((answer: WinAnswer) => {
    if (answer.kind === 'ok') navigate(jobPath(answer.data.job.id), FOCUS_LOST);
    else if (answer.kind === 'invalid') refuse(answer.errors);
    else onAnswer(answer);
  });
  const submitRef = useFocusAfterSave(pending);

  const preview = (byPress: boolean) => {
    const mine = ++latestRef.current;
    setPreviewFailed(null);
    setRefusedRequest(null);
    previewWin(client, quote.id, quote.version, input).then(
      (answer) => {
        if (latestRef.current !== mine) return;
        if (answer.kind !== 'ok') setRefusedRequest(request);
        if (answer.kind === 'ok') {
          setShown({ request, preview: answer.data });
          setErrors(NO_ERRORS);
          setAskedToCheck(byPress);
          if (byPress) boxRef.current?.focus();
        } else if (answer.kind !== 'invalid') onAnswer(answer);
        else if (byPress) refuse(answer.errors);
        else {
          setErrors(withoutEmptyFields(answer.errors, plan));
          setShown(null);
        }
      },
      () => {
        if (latestRef.current !== mine) return;
        setRefusedRequest(request);
        setPreviewFailed(byPress ? 'press' : 'typing');
      },
    );
  };
  const previewRef = useRef(preview);
  useEffect(() => {
    previewRef.current = preview;
  });

  useEffect(() => {
    const latest = latestRef;
    timerRef.current = setTimeout(() => previewRef.current(false), PREVIEW_DELAY_MS);
    return () => {
      latest.current++; // an answer still on its way is about another choice
      clearTimeout(timerRef.current);
    };
  }, [request]);

  const change = (next: PlanDraft) => {
    setAskedToCheck(false);
    onPlanChange(next);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (pending || rereading) return;
    if (!fresh) {
      clearTimeout(timerRef.current);
      preview(true);
    } else if (shown.preview.direction) mismatchRef.current?.focus();
    else {
      setPreviewFailed(null);
      void run(() => winQuote(client, quote.id, quote.version, input));
    }
  };

  const current = quote.revisions[0]!;
  return (
    <form ref={form} className="split" noValidate onSubmit={submit}>
      <section aria-label={t.win.distributionLabel} className="panel win-choices">
        {(failed || previewFailed === 'press') && (
          <p role="alert" className="form-alert">
            {t.win.failed}
          </p>
        )}
        <dl className="detail-list">
          <dt>{t.win.contractAmount}</dt>
          <dd className="strong">{t.quotes.withoutVat(formatAmount(current.amount))}</dd>
          <dt>{t.win.owner}</dt>
          <dd>{quote.owner}</dd>
        </dl>
        {quote.expired && <p className="warning">{t.win.expired(formatDay(current.validUntil))}</p>}
        <DistributionFields draft={plan} preview={shown?.preview ?? null} errors={errors} onChange={change} />
        <p className="hint">{t.win.final}</p>
        <div className="button-row">
          <button ref={submitRef} type="submit" className="primary-button" disabled={pending || rereading}>
            {pending ? t.quotes.saving : t.win.submit}
          </button>
          <AppLink className="secondary-button" to={quotePath(quote.id)} movesFocus>
            {t.quotes.goBack}
          </AppLink>
        </div>
      </section>
      <PlanTable
        draft={plan}
        preview={shown?.preview ?? null}
        fresh={fresh}
        waiting={!fresh && refusedRequest !== request}
        contractAmount={current.amount}
        errors={errors}
        notice={previewFailed === 'typing' ? t.win.planFailed : askedToCheck && fresh ? t.win.checkPlan : null}
        boxRef={boxRef}
        mismatchRef={mismatchRef}
        onChange={change}
      />
    </form>
  );
}

/** "Teklif kazanıldı: işi aç" (spec 0006, Req 4 and 5). The plan lives here, so reading the quote again keeps it. */
export function WinQuotePage({ id }: { id: string }) {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [plan, setPlan] = useState<PlanDraft | null>(null);
  const [conflict, setConflict] = useState(false);
  const [rereading, setRereading] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  /** The heading of the notice that took the form's place. */
  const noticeRef = useRef<HTMLHeadingElement>(null);
  const formShownRef = useRef(false);

  const load = useCallback(() => {
    let active = true;
    fetchQuote(client, id).then(
      (answer) => {
        if (!active) return;
        setRereading(false);
        if (answer.kind !== 'ok') setState(answer);
        else {
          const { thisMonth, outcomes } = answer.data;
          setPlan((current) => (current ? fromMonth(current, thisMonth) : newPlan(thisMonth)));
          setState(outcomes.includes('win') ? { kind: 'ready', quote: answer.data } : { kind: 'not-possible' });
        }
      },
      () => {
        if (!active) return;
        setRereading(false);
        setState({ kind: 'error' });
      },
    );
    return () => {
      active = false;
    };
  }, [client, id]);

  useEffect(() => load(), [load]);

  // Opened by "Kazanıldı", which went away with its page.
  useEffect(() => {
    if (takeFocusLost()) headingRef.current?.focus();
  }, []);

  // An answer took the form away, and the focus with it (AC-18); a focus that is elsewhere stays there.
  useEffect(() => {
    const formGone = formShownRef.current && state.kind !== 'ready';
    formShownRef.current = state.kind === 'ready';
    if (formGone) focusIfLost(noticeRef.current ?? headingRef.current);
  }, [state.kind]);

  const reload = () => {
    setConflict(false);
    setRereading(true);
    headingRef.current?.focus(); // the button that was pressed goes away
    load();
  };

  const onAnswer = (answer: QuoteAnswer) => {
    if (answer.kind !== 'conflict') setState(answer);
    else if (answer.reason === 'stale') setConflict(true);
    else setState({ kind: 'not-possible' });
  };

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.quotes.pageTitle}>
        <ForbiddenNotice headingRef={noticeRef} />
      </AppShell>
    );
  }

  const quote = state.kind === 'ready' ? state.quote : null;
  return (
    <AppShell title={t.quotes.pageTitle}>
      <AppLink className="back-link" to={QUOTES_PATH}>
        {t.quotes.back}
      </AppLink>
      <div className="page-heading">
        <h1 ref={headingRef} tabIndex={-1}>
          {t.win.title}
        </h1>
        {quote && (
          <p className="muted">
            {t.win.subtitle(t.quotes.numberAndRevision(quote.number, quote.revisions[0]!.number), quote.title, quote.customer)}
          </p>
        )}
      </div>
      {(state.kind === 'loading' || rereading) && (
        <p role="status" className="hint">
          {t.win.loading}
        </p>
      )}
      {state.kind === 'loading' && (
        <section className="panel form" aria-busy="true">
          <div className="skeleton skeleton-value" />
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </section>
      )}
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p className="error-title">{t.quotes.detailErrorTitle}</p>
          <p className="muted">{t.quotes.errorBody}</p>
          <button
            type="button"
            className="primary-button"
            onClick={() => {
              setState({ kind: 'loading' });
              reload();
            }}
          >
            {t.quotes.retry}
          </button>
        </div>
      )}
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h2 ref={noticeRef} tabIndex={-1}>
            {t.quotes.notFoundTitle}
          </h2>
          <p className="notice-body">{t.quotes.notFoundBody}</p>
        </section>
      )}
      {state.kind === 'not-possible' && (
        <section role="alert" className="notice-box">
          <h2 ref={noticeRef} tabIndex={-1}>
            {t.win.notPossible}
          </h2>
          <AppLink className="secondary-button" to={quotePath(id)} movesFocus>
            {t.win.openQuote}
          </AppLink>
        </section>
      )}
      {conflict && state.kind === 'ready' && <ConflictAlert onReload={reload} />}
      {quote && plan && <WinForm quote={quote} plan={plan} rereading={rereading} onPlanChange={setPlan} onAnswer={onAnswer} />}
    </AppShell>
  );
}
