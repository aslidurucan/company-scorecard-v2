import { useCallback, useEffect, useState } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { AppShell } from '../shell/AppShell';
import { t } from '../strings.tr';
import { fetchScorecard, type ScorecardDto } from './scorecardApi';

type State = { kind: 'loading' } | { kind: 'ready'; data: ScorecardDto } | { kind: 'error' };

const currentMonthName = () =>
  new Intl.DateTimeFormat('tr-TR', { month: 'long', timeZone: 'Europe/Istanbul' }).format(new Date()).toLocaleUpperCase('tr-TR');

function Cards({ loading }: { loading: boolean }) {
  return (
    <div className="cards">
      {t.scorecard.cards.map((card, index) => (
        <section key={card.title} className={card.dark ? 'card card-dark' : 'card'} aria-labelledby={`card-title-${index}`}>
          <h2 id={`card-title-${index}`} className="card-title">
            {card.title}
          </h2>
          {loading ? (
            <>
              <div className="skeleton skeleton-value" />
              <div className="skeleton skeleton-line" />
            </>
          ) : (
            <>
              <p className="card-value">{t.scorecard.empty}</p>
              <p className="card-hint">{card.hint}</p>
            </>
          )}
        </section>
      ))}
    </div>
  );
}

function Panels({ loading }: { loading: boolean }) {
  return (
    <div className="panels">
      <section className="panel panel-wide" aria-labelledby="chart-title">
        <h2 id="chart-title" className="panel-title">
          {t.scorecard.chartTitle}
        </h2>
        {loading ? (
          <div className="skeleton skeleton-chart" />
        ) : (
          <div className="chart-empty">
            <p className="chart-empty-title">{t.scorecard.chartEmptyTitle}</p>
            <p className="chart-empty-body">{t.scorecard.chartEmptyBody}</p>
          </div>
        )}
      </section>
      <div className="panel-column">
        <section className="panel" aria-labelledby="overdue-title">
          <h2 id="overdue-title" className="panel-title">
            {t.scorecard.overdueTitle}
          </h2>
          {!loading && <p className="panel-empty">{t.scorecard.overdueEmpty}</p>}
        </section>
        <section className="panel" aria-labelledby="expenses-title">
          <h2 id="expenses-title" className="panel-title">
            {t.scorecard.expensesTitle(currentMonthName())}
          </h2>
          {!loading && <p className="panel-empty">{t.scorecard.expensesEmpty}</p>}
        </section>
      </div>
    </div>
  );
}

export function ScorecardPage() {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });

  // Fetches and stores the answer; state is set only in the promise callbacks (never synchronously in the effect).
  const fetchIntoState = useCallback(() => {
    let active = true;
    // A refused refresh (SessionEndedError) signs the client out: the app then shows the sign-in screen.
    fetchScorecard(client).then(
      (data) => active && setState({ kind: 'ready', data }),
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client]);

  useEffect(() => fetchIntoState(), [fetchIntoState]);

  const retry = () => {
    setState({ kind: 'loading' });
    fetchIntoState();
  };

  const title = state.kind === 'ready' ? t.scorecard.titleWithPeriod(state.data.period) : t.scorecard.title;

  return (
    <AppShell title={title}>
      <div className="page-heading">
        <h1>{t.scorecard.heading}</h1>
        <p className="muted">{t.scorecard.vatNote}</p>
        {state.kind === 'ready' && <p className="organization-name">{state.data.organizationName}</p>}
      </div>
      {state.kind === 'error' ? (
        <div role="alert" className="error-box">
          <p className="error-title">{t.scorecard.errorTitle}</p>
          <p className="muted">{t.scorecard.errorBody}</p>
          <button type="button" className="primary-button" onClick={retry}>
            {t.scorecard.retry}
          </button>
        </div>
      ) : (
        <div className="board" aria-busy={state.kind === 'loading'}>
          {state.kind === 'loading' && (
            <p role="status" className="visually-hidden">
              {t.scorecard.loading}
            </p>
          )}
          <Cards loading={state.kind === 'loading'} />
          <Panels loading={state.kind === 'loading'} />
        </div>
      )}
    </AppShell>
  );
}
