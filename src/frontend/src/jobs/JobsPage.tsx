import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import { focusIfLost, jobPath } from '../navigation';
import { formatAmount } from '../quotes/amount';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { fetchJobs, type JobList, type JobRow } from './jobsApi';

type State = { kind: 'loading' } | { kind: 'ready'; list: JobList } | { kind: 'forbidden' } | { kind: 'error' };

const SKELETON_ROWS = 4;

function JobsTable({ rows, caption }: { rows: JobRow[] | null; caption: string }) {
  const { columns } = t.jobs;
  return (
    <table className="data-table jobs-table">
      <caption>{caption}</caption>
      <thead>
        <tr>
          <th scope="col">{columns.job}</th>
          <th scope="col">{columns.customer}</th>
          <th scope="col" className="cell-number">
            {columns.amount}
          </th>
          <th scope="col">{columns.distribution}</th>
          <th scope="col">{columns.status}</th>
        </tr>
      </thead>
      <tbody>
        {rows
          ? rows.map((row) => (
              <tr key={row.id}>
                <td>
                  <AppLink className="row-link strong" to={jobPath(row.id)}>
                    {row.title}
                  </AppLink>
                  <p className="row-meta">
                    {row.number}
                    {row.owner !== null && ` · ${row.owner}`}
                  </p>
                </td>
                <td>{row.customer}</td>
                <td className="cell-number strong">{formatAmount(row.contractAmount)}</td>
                <td>{t.jobs.distribution(row.distribution, row.lineCount)}</td>
                <td>
                  <span className={`chip chip-${row.status.toLowerCase()}`}>{t.jobs.statusChips[row.status]}</span>
                </td>
              </tr>
            ))
          : Array.from({ length: SKELETON_ROWS }, (_, index) => (
              <tr key={index} data-testid="skeleton-row">
                {Object.keys(columns).map((column) => (
                  <td key={column}>
                    <div className="skeleton skeleton-cell-short skeleton-cell" />
                  </td>
                ))}
              </tr>
            ))}
      </tbody>
    </table>
  );
}

/** İşler ve Gelir (spec 0006, Req 7): the organization's jobs, newest first. */
export function JobsPage() {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [more, setMore] = useState<'idle' | 'loading' | 'failed'>('idle');
  const mountedRef = useRef(true);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const retriedRef = useRef(false);
  const tableRef = useRef<HTMLDivElement>(null);
  const moreRef = useRef<HTMLButtonElement>(null);
  /** The first row "Daha fazla göster" was asked to bring. */
  const nextRowRef = useRef<number | null>(null);

  const load = useCallback(() => {
    let active = true;
    fetchJobs(client).then(
      (answer) => {
        if (!active) return;
        if (answer.kind === 'ok') setState({ kind: 'ready', list: answer.data });
        else setState({ kind: answer.kind === 'forbidden' ? 'forbidden' : 'error' });
      },
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client]);

  useEffect(() => load(), [load]);

  // "Tekrar dene" went away with the error, and "yetki yok" has its own heading (AC-18).
  useEffect(() => {
    if (state.kind === 'loading') return;
    if (retriedRef.current) focusIfLost(headingRef.current);
    retriedRef.current = false;
  }, [state.kind]);

  // "Daha fazla göster" is disabled while it runs and goes away on the last page: on to the first new row.
  useEffect(() => {
    if (more === 'loading' || nextRowRef.current === null) return;
    focusIfLost(more === 'failed' ? moreRef.current : tableRef.current?.querySelectorAll<HTMLElement>('.row-link')[nextRowRef.current]);
    nextRowRef.current = null;
  }, [more]);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.jobs.pageTitle}>
        <ForbiddenNotice headingRef={headingRef} />
      </AppShell>
    );
  }

  const list = state.kind === 'ready' ? state.list : null;

  const showMore = () => {
    if (!list?.next || more === 'loading') return;
    nextRowRef.current = list.items.length;
    setMore('loading');
    fetchJobs(client, list.next).then(
      (answer) => {
        if (!mountedRef.current) return;
        if (answer.kind !== 'ok') return setMore('failed');
        setState({ kind: 'ready', list: { ...answer.data, items: [...list.items, ...answer.data.items] } });
        setMore('idle');
      },
      () => mountedRef.current && setMore('failed'),
    );
  };

  return (
    <AppShell title={t.jobs.pageTitle}>
      <div className="page-heading">
        <h1 ref={headingRef} tabIndex={-1}>
          {t.jobs.heading}
        </h1>
        <p className="muted">{t.jobs.vatNote}</p>
      </div>
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p className="error-title">{t.jobs.errorTitle}</p>
          <p className="muted">{t.jobs.errorBody}</p>
          <button
            type="button"
            className="primary-button"
            onClick={() => {
              retriedRef.current = true;
              headingRef.current?.focus();
              setState({ kind: 'loading' });
              load();
            }}
          >
            {t.jobs.retry}
          </button>
        </div>
      )}
      {list?.count === 0 && (
        <section className="notice-box">
          <h2>{t.jobs.emptyTitle}</h2>
          <p className="notice-body">{t.jobs.emptyBody}</p>
        </section>
      )}
      {state.kind !== 'error' && list?.count !== 0 && (
        <div className="split-list">
          <div ref={tableRef} className="table-box" aria-busy={list === null}>
            {list === null && (
              <p role="status" className="visually-hidden">
                {t.jobs.loading}
              </p>
            )}
            <JobsTable rows={list?.items ?? null} caption={list ? t.jobs.caption(list.count) : t.jobs.loading} />
          </div>
          {list?.next && (
            <button ref={moreRef} type="button" className="secondary-button" disabled={more === 'loading'} onClick={showMore}>
              {more === 'loading' ? t.jobs.loadingMore : t.jobs.showMore}
            </button>
          )}
          {more === 'failed' && (
            <p role="alert" className="form-alert">
              {t.jobs.moreFailed}
            </p>
          )}
        </div>
      )}
    </AppShell>
  );
}
