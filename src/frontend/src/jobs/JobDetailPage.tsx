import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { formatMonth } from '../months';
import { focusIfLost, JOBS_PATH, quotePath, takeFocusLost } from '../navigation';
import { formatAmount, formatDay } from '../quotes/amount';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { fetchJob, type JobDetail } from './jobsApi';

type State = { kind: 'loading' } | { kind: 'ready'; job: JobDetail } | { kind: 'not-found' } | { kind: 'forbidden' } | { kind: 'error' };

function PlanTable({ job, distribution }: { job: JobDetail; distribution: string }) {
  const { planColumns } = t.jobs;
  return (
    <div className="split-list">
      <div className="table-box">
        <table className="data-table plan-table">
          <caption>{t.jobs.plan(distribution)}</caption>
          <thead>
            <tr>
              <th scope="col">{planColumns.period}</th>
              <th scope="col" className="cell-number">
                {planColumns.amount}
              </th>
              <th scope="col">{planColumns.status}</th>
            </tr>
          </thead>
          <tbody>
            {job.lines.map((line) => (
              <tr key={line.period}>
                <td>{formatMonth(line.period)}</td>
                <td className="cell-number">{formatAmount(line.amount)}</td>
                <td>
                  <span className={`chip chip-${line.status.toLowerCase()}`}>{t.jobs.lineStatuses[line.status]}</span>
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <td>{t.jobs.total}</td>
              <td className="cell-number">{formatAmount(job.total)}</td>
              <td />
            </tr>
          </tfoot>
        </table>
      </div>
    </div>
  );
}

/** One job with its revenue plan (spec 0006, Req 7). Its quote and owner show only to who may see the quote. */
export function JobDetailPage({ id }: { id: string }) {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const headingRef = useRef<HTMLHeadingElement>(null);
  const retriedRef = useRef(false);

  const load = useCallback(() => {
    let active = true;
    fetchJob(client, id).then(
      (answer) => active && setState(answer.kind === 'ok' ? { kind: 'ready', job: answer.data } : answer),
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client, id]);

  useEffect(() => load(), [load]);

  // Opened by winning a quote, or answered after "Tekrar dene" went away: the focus goes to what is shown now.
  useEffect(() => {
    if (state.kind === 'loading') return;
    if ((state.kind === 'ready' && takeFocusLost()) || retriedRef.current) focusIfLost(headingRef.current);
    retriedRef.current = false;
  }, [state.kind]);

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.jobs.pageTitle}>
        <ForbiddenNotice headingRef={headingRef} />
      </AppShell>
    );
  }

  const job = state.kind === 'ready' ? state.job : null;
  const distribution = job ? t.jobs.distribution(job.distribution, job.lines.length) : '';
  return (
    <AppShell title={t.jobs.pageTitle}>
      <AppLink className="back-link" to={JOBS_PATH}>
        {t.jobs.back}
      </AppLink>
      {state.kind === 'loading' && (
        <section className="panel form" aria-busy="true">
          <p role="status" className="visually-hidden">
            {t.jobs.detailLoading}
          </p>
          <div className="skeleton skeleton-value" />
          <div className="skeleton skeleton-line" />
          <div className="skeleton skeleton-line" />
        </section>
      )}
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p ref={headingRef} tabIndex={-1} className="error-title">{t.jobs.detailErrorTitle}</p>
          <p className="muted">{t.jobs.errorBody}</p>
          <button
            type="button"
            className="primary-button"
            onClick={() => {
              retriedRef.current = true;
              setState({ kind: 'loading' });
              load();
            }}
          >
            {t.jobs.retry}
          </button>
        </div>
      )}
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h1 ref={headingRef} tabIndex={-1}>
            {t.jobs.notFoundTitle}
          </h1>
          <p className="notice-body">{t.jobs.notFoundBody}</p>
        </section>
      )}
      {job && (
        <>
          <div className="page-heading">
            <h1 ref={headingRef} tabIndex={-1}>
              {t.jobs.title(job.number, job.title)}
            </h1>
            <p className="muted">
              {job.quote && (
                <>
                  {t.jobs.sourceQuote}{' '}
                  <AppLink className="inline-link" to={quotePath(job.quote.id)}>
                    {t.quotes.numberAndRevision(job.quote.number, job.quote.revision)}
                  </AppLink>
                  {' · '}
                </>
              )}
              {job.customer}
              {job.owner !== null && ` · ${t.jobs.owner(job.owner)}`}
            </p>
          </div>
          <div className="split">
            <PlanTable job={job} distribution={distribution} />
            <section aria-label={t.jobs.info} className="panel job-info">
              <h2>{t.jobs.info}</h2>
              <dl className="detail-list">
                <dt>{t.jobs.details.status}</dt>
                <dd>{t.jobs.statusNames[job.status]}</dd>
                <dt>{t.jobs.details.amount}</dt>
                <dd className="strong">{t.quotes.withoutVat(formatAmount(job.contractAmount))}</dd>
                <dt>{t.jobs.details.openedOn}</dt>
                <dd>{formatDay(job.openedOn)}</dd>
                <dt>{t.jobs.details.firstMonth}</dt>
                <dd>{formatMonth(job.lines[0]!.period)}</dd>
                <dt>{t.jobs.details.distribution}</dt>
                <dd>{distribution}</dd>
              </dl>
            </section>
          </div>
          <p className="hint">{t.jobs.collectingSoon}</p>
        </>
      )}
    </AppShell>
  );
}
