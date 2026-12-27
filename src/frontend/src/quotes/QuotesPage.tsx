import { useCallback, useEffect, useRef, useState } from 'react';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import type { AuthClient } from '../auth/authClient';
import { can, PERMISSIONS } from '../auth/permissions';
import { NEW_QUOTE_PATH, quotePath } from '../navigation';
import { formatQuarter } from '../months';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { formatAmount } from './amount';
import {
  ALL_CLOSED,
  CLOSED_STATUSES,
  fetchOwners,
  fetchQuotes,
  isClosedView,
  OPEN_STATUSES,
  type Answer,
  type Owner,
  type QuoteFilter,
  type QuoteList,
  type QuoteRow,
} from './quotesApi';
import { QuoteDetail } from './QuoteDetail';

interface Loaded {
  /** What the list answers: as asked, with the quarter named. */
  filter: QuoteFilter;
  list: QuoteList;
  owners: Owner[];
}

/** loading: the rows wait for an answer; the heading keeps the total it had. */
type Phase = 'loading' | 'ready' | 'error' | 'forbidden';

const NO_FILTER: QuoteFilter = { status: '', owner: '', period: '' };
const SKELETON_ROWS = 4;

/** The first page, then more until the rows already on screen are there again. */
async function read(client: AuthClient, wanted: QuoteFilter, atLeast: number): Promise<Answer<Loaded>> {
  let filter = wanted;
  if (filter.period === null) {
    const any = await fetchQuotes(client, NO_FILTER);
    if (any.kind !== 'ok') return any;
    filter = { ...filter, period: any.data.quarters[0] ?? '' };
  }
  const [first, owners] = await Promise.all([fetchQuotes(client, filter), fetchOwners(client)]);
  if (first.kind !== 'ok') return first;
  if (owners.kind !== 'ok') return owners;
  const list = first.data;
  while (list.next && list.items.length < atLeast) {
    const page = await fetchQuotes(client, filter, list.next);
    if (page.kind !== 'ok') return page;
    list.items = [...list.items, ...page.data.items];
    list.next = page.data.next;
  }
  return { kind: 'ok', data: { filter, list, owners: owners.data.filter } };
}

function StatusChips({ row }: { row: QuoteRow }) {
  return (
    <span className="chips">
      <span className={`chip chip-${row.status.toLowerCase()}`}>{t.quotes.chip(row.status, row.job?.number)}</span>
      {row.expired && <span className="chip chip-expired">{t.quotes.expired}</span>}
    </span>
  );
}

interface QuotesTableProps {
  rows: QuoteRow[] | null;
  caption: string;
  selectedId: string | null;
  showOwner: boolean;
}

function QuotesTable({ rows, caption, selectedId, showOwner }: QuotesTableProps) {
  const { columns } = t.quotes;
  return (
    <table className="data-table quotes-table">
      <caption>{caption}</caption>
      <thead>
        <tr>
          <th scope="col">{columns.quote}</th>
          <th scope="col">{columns.customer}</th>
          <th scope="col" className="cell-number">
            {columns.amount}
          </th>
          <th scope="col">{columns.status}</th>
          <th scope="col" className="cell-number">
            {columns.age}
          </th>
        </tr>
      </thead>
      <tbody>
        {rows
          ? rows.map((row) => (
              <tr key={row.id} className={row.id === selectedId ? 'row-selected' : undefined}>
                <td>
                  <AppLink className="row-link strong" to={quotePath(row.id)} aria-current={row.id === selectedId ? 'true' : undefined}>
                    {row.title}
                  </AppLink>
                  <p className="row-meta">
                    {t.quotes.numberAndRevision(row.number, row.revision)}
                    {showOwner && ` · ${row.owner}`}
                  </p>
                </td>
                <td>{row.customer}</td>
                <td className="cell-number strong">{formatAmount(row.amount)}</td>
                <td>
                  <StatusChips row={row} />
                </td>
                <td className="cell-number">{row.closedOn ? t.quotes.noValue : t.quotes.age(row.ageDays)}</td>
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

/**
 * Teklif Hattı (spec 0004, Req 8 and 10). The list and a quote's own address are one component: choosing a quote
 * keeps the filter and the rows already loaded.
 */
export function QuotesPage({ selectedId }: { selectedId: string | null }) {
  const { client, session } = useAuth();
  const [phase, setPhase] = useState<Phase>('loading');
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [filter, setFilter] = useState(NO_FILTER);
  const [more, setMore] = useState<'idle' | 'loading' | 'failed'>('idle');
  const statusRef = useRef<HTMLSelectElement>(null);
  const requestRef = useRef({ latest: 0 }); // only the newest request's answer counts

  const load = useCallback(
    (wanted: QuoteFilter, atLeast: number) => {
      const mine = ++requestRef.current.latest;
      read(client, wanted, atLeast).then(
        (answer) => {
          if (requestRef.current.latest !== mine) return;
          if (answer.kind === 'ok') {
            setLoaded(answer.data);
            setFilter(answer.data.filter);
          }
          setPhase(answer.kind === 'ok' ? 'ready' : answer.kind === 'forbidden' ? 'forbidden' : 'error');
        },
        () => requestRef.current.latest === mine && setPhase('error'),
      );
    },
    [client],
  );

  useEffect(() => {
    const requests = requestRef.current;
    load(NO_FILTER, 0);
    return () => {
      requests.latest++;
    };
  }, [load]);

  const show = (wanted: QuoteFilter) => {
    setFilter(wanted);
    setPhase('loading');
    setMore('idle');
    load(wanted, 0);
  };

  /** Closed quotes open on this quarter, unless a period is already chosen; open ones have no period. */
  const showStatus = (status: string) => {
    const period = isClosedView(filter.status) ? filter.period : (loaded?.list.quarters[0] ?? null);
    show({ ...filter, status, period: isClosedView(status) ? period : '' });
  };

  /** The buttons beside "no rows" go away with them: the focus goes to the filter they changed (AC-18). */
  const fromEmptyList = (change: () => void) => {
    statusRef.current?.focus();
    change();
  };

  const showMore = () => {
    if (!loaded?.list.next || more === 'loading') return;
    const mine = ++requestRef.current.latest;
    setMore('loading');
    fetchQuotes(client, filter, loaded.list.next).then(
      (answer) => {
        if (requestRef.current.latest !== mine) return;
        if (answer.kind !== 'ok') return setMore('failed');
        setLoaded({ ...loaded, list: { ...answer.data, items: [...loaded.list.items, ...answer.data.items] } });
        setMore('idle');
      },
      () => requestRef.current.latest === mine && setMore('failed'),
    );
  };

  // A change may be answered after the filter moved on: refresh reads what is on the screen now.
  const shownRef = useRef({ filter, rows: 0 });
  useEffect(() => {
    shownRef.current = { filter, rows: loaded?.list.items.length ?? 0 };
  }, [filter, loaded]);
  const refresh = useCallback(() => {
    setMore('idle');
    load(shownRef.current.filter, shownRef.current.rows);
  }, [load]);

  if (phase === 'forbidden') {
    return (
      <AppShell title={t.quotes.pageTitle}>
        <ForbiddenNotice />
      </AppShell>
    );
  }

  const canWrite = can(session?.profile, PERMISSIONS.quotesWrite);
  const list = phase === 'error' ? undefined : loaded?.list;
  const owners = loaded?.owners ?? [];
  const rows = phase === 'ready' && list ? list.items : null;
  const empty = phase === 'ready' && list?.hasAny === false;
  const closedView = isClosedView(filter.status);
  const noneOpen = !closedView && list?.count === 0;
  const filtered = filter.status !== '' || filter.owner !== '';
  const detail = selectedId !== null && <QuoteDetail key={selectedId} id={selectedId} onChanged={refresh} />;

  return (
    <AppShell title={t.quotes.pageTitle}>
      <div className="heading-row">
        <div className="page-heading">
          <h1>{list ? t.quotes.headingWithTotal(formatAmount(list.total)) : t.quotes.heading}</h1>
          <p className="muted">{list ? t.quotes.summary(list.count) : t.quotes.vatNote}</p>
          {list && <p className="muted">{t.quotes.winRate(list.rate)}</p>}
        </div>
        {canWrite && (
          <AppLink className="primary-link" to={NEW_QUOTE_PATH}>
            {t.quotes.newQuote}
          </AppLink>
        )}
      </div>
      {phase === 'error' && (
        <div role="alert" className="error-box">
          <p className="error-title">{t.quotes.errorTitle}</p>
          <p className="muted">{t.quotes.errorBody}</p>
          <button type="button" className="primary-button" onClick={() => show(filter)}>
            {t.quotes.retry}
          </button>
        </div>
      )}
      {empty && (
        <section className="notice-box">
          <h2>{t.quotes.emptyTitle}</h2>
          <p className="notice-body">{canWrite ? t.quotes.emptyWriter : t.quotes.emptyReader}</p>
        </section>
      )}
      {phase !== 'error' && !empty && (
        <div className="filters">
          <label className="form-field">
            <span className="form-label">{t.quotes.filters.status}</span>
            <select ref={statusRef} className="field" value={filter.status} onChange={(event) => showStatus(event.target.value)}>
              <option value="">{t.quotes.filters.allStatuses}</option>
              {OPEN_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t.quotes.statusNames[status]}
                </option>
              ))}
              <option value={ALL_CLOSED}>{t.quotes.filters.allClosed}</option>
              {CLOSED_STATUSES.map((status) => (
                <option key={status} value={status}>
                  {t.quotes.statusNames[status]}
                </option>
              ))}
            </select>
          </label>
          {closedView && filter.period !== null && (
            <label className="form-field">
              <span className="form-label">{t.quotes.filters.period}</span>
              <select className="field" value={filter.period} onChange={(event) => show({ ...filter, period: event.target.value })}>
                {loaded?.list.quarters.map((quarter) => (
                  <option key={quarter} value={quarter}>
                    {formatQuarter(quarter)}
                  </option>
                ))}
                <option value="">{t.quotes.filters.allPeriods}</option>
              </select>
            </label>
          )}
          {owners.length > 0 && (
            <label className="form-field">
              <span className="form-label">{t.quotes.filters.owner}</span>
              <select className="field" value={filter.owner} onChange={(event) => show({ ...filter, owner: event.target.value })}>
                <option value="">{t.quotes.filters.allOwners}</option>
                {owners.map((owner) => (
                  <option key={owner.id} value={owner.id}>
                    {owner.name}
                  </option>
                ))}
              </select>
            </label>
          )}
        </div>
      )}
      {phase !== 'error' && (
        <div className="split">
          {/* The detail keeps its place when the list turns out empty: it is asked for once. */}
          {!empty && (
            <div className="split-list">
              <div className="table-box" aria-busy={rows === null}>
                {rows === null && (
                  <p role="status" className="visually-hidden">
                    {t.quotes.loading}
                  </p>
                )}
                {rows?.length === 0 && noneOpen ? (
                  <p className="no-match">
                    {t.quotes.noneOpen}{' '}
                    <button type="button" className="link-button" onClick={() => fromEmptyList(() => showStatus(ALL_CLOSED))}>
                      {t.quotes.showClosed}
                    </button>
                  </p>
                ) : rows?.length === 0 && filtered ? (
                  <p className="no-match">
                    {t.quotes.noMatch}{' '}
                    <button type="button" className="link-button" onClick={() => fromEmptyList(() => show(NO_FILTER))}>
                      {t.quotes.clearFilter}
                    </button>
                  </p>
                ) : (
                  <QuotesTable
                    rows={rows}
                    caption={rows && list ? t.quotes.caption(list.matching) : t.quotes.loading}
                    selectedId={selectedId}
                    showOwner={owners.length > 0}
                  />
                )}
              </div>
              {rows && list?.next && (
                <button type="button" className="secondary-button" disabled={more === 'loading'} onClick={showMore}>
                  {more === 'loading' ? t.quotes.loadingMore : t.quotes.showMore}
                </button>
              )}
              {more === 'failed' && (
                <p role="alert" className="form-alert">
                  {t.quotes.moreFailed}
                </p>
              )}
            </div>
          )}
          <div className="split-detail">
            {detail || (!empty && <section className="panel notice-body">{t.quotes.noSelection}</section>)}
          </div>
        </div>
      )}
    </AppShell>
  );
}
