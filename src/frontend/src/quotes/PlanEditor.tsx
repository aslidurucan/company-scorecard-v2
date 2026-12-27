import { useEffect, useRef, type Ref } from 'react';
import type { Errors } from '../api';
import { addMonths, formatMonth, monthsFrom } from '../months';
import { t } from '../strings.tr';
import { formatAmount, toApiAmount, toTypedAmount } from './amount';
import { Field, TextField } from './formParts';
import type { Distribution, PlanInput, PlanPreview } from './quotesApi';

const DISTRIBUTIONS = ['TEK_SEFERLIK', 'ESIT_TAKSIT', 'ELLE'] as const;
/** Spec 0006, Req 5: the server refuses anything beyond; here they only bound what is offered. */
const LATEST_START = 24;
const MAX_ROWS = 60;

/** The plan as typed: what the other distributions hold stays when the user looks at another one. */
export interface PlanDraft {
  /** The month to offer first, by the server's clock (Req 10). */
  thisMonth: string;
  distribution: Distribution;
  firstMonth: string;
  count: string;
  rows: { key: number; month: string; amount: string }[];
}

/** Spec 0006, dağıtım sayfası: opens with two installments from this month. */
export const newPlan = (thisMonth: string): PlanDraft => ({
  thisMonth,
  distribution: 'ESIT_TAKSIT',
  firstMonth: thisMonth,
  count: '2',
  rows: [],
});

/** The quote was read again: a month that has passed since moves up to this one. */
export function fromMonth(draft: PlanDraft, thisMonth: string): PlanDraft {
  const upTo = (month: string) => (month < thisMonth ? thisMonth : month);
  return {
    ...draft,
    thisMonth,
    firstMonth: upTo(draft.firstMonth),
    rows: draft.rows.map((row) => ({ ...row, month: upTo(row.month) })),
  };
}

/** What the server is asked: only the fields the distribution uses; an amount that cannot be read goes as null. */
export function toPlanInput(draft: PlanDraft): PlanInput {
  const manual = draft.distribution === 'ELLE';
  return {
    distribution: draft.distribution,
    firstMonth: manual ? null : draft.firstMonth,
    count: draft.distribution === 'ESIT_TAKSIT' ? draft.count.trim() : null,
    lines: manual ? draft.rows.map(({ month, amount }) => ({ month, amount: toApiAmount(amount) })) : null,
  };
}

/** The errors to show while the user is still typing: a field left empty is not wrong yet. */
export function withoutEmptyFields(errors: Errors, draft: PlanDraft): Errors {
  const empty = new Set(draft.rows.flatMap((row, i) => (row.amount.trim() === '' ? [`lines.${i}.amount`] : [])));
  if (draft.count.trim() === '') empty.add('count');
  return Object.fromEntries(Object.entries(errors).filter(([field]) => !empty.has(field)));
}

type PlanField = keyof typeof t.win.fieldErrors;

/** The text beside a refused field: what to do, not what went wrong. */
function planError(errors: Errors, field: string, kind: PlanField): string | undefined {
  const reason = errors[field];
  if (reason === undefined) return undefined;
  const messages: Record<string, string> = t.win.fieldErrors[kind];
  return messages[reason] ?? messages.other;
}

function MonthOptions({ first, count }: { first: string; count: number }) {
  return monthsFrom(first, count).map((month) => (
    <option key={month} value={month}>
      {formatMonth(month)}
    </option>
  ));
}

interface DistributionFieldsProps {
  draft: PlanDraft;
  /** The plan on the screen: "Elle" starts from its lines (Req 5). */
  preview: PlanPreview | null;
  errors: Errors;
  onChange: (draft: PlanDraft) => void;
}

export function DistributionFields({ draft, preview, errors, onChange }: DistributionFieldsProps) {
  const choose = (distribution: Distribution) => {
    if (distribution !== 'ELLE') return onChange({ ...draft, distribution });
    const lines = preview?.lines ?? [{ period: draft.firstMonth, amount: null }];
    const rows = lines.map(({ period, amount }, key) => ({ key, month: period, amount: amount === null ? '' : toTypedAmount(amount) }));
    onChange({ ...draft, distribution, rows });
  };

  return (
    <>
      <fieldset className="choices">
        <legend>{t.win.question}</legend>
        {DISTRIBUTIONS.map((distribution) => (
          <label key={distribution} className="choice">
            <input
              type="radio"
              name="distribution"
              checked={draft.distribution === distribution}
              onChange={() => choose(distribution)}
            />
            <span>
              <span className="strong">{t.win.distributions[distribution].name}</span>
              <span className="choice-body">{t.win.distributions[distribution].body}</span>
            </span>
          </label>
        ))}
      </fieldset>
      {draft.distribution !== 'ELLE' && (
        <div className="form-pair">
          <Field
            label={draft.distribution === 'TEK_SEFERLIK' ? t.win.month : t.win.firstMonth}
            error={planError(errors, 'firstMonth', 'firstMonth')}
          >
            {(control) => (
              <select
                {...control}
                className="field"
                value={draft.firstMonth}
                onChange={(event) => onChange({ ...draft, firstMonth: event.target.value })}
              >
                <MonthOptions first={draft.thisMonth} count={LATEST_START + 1} />
              </select>
            )}
          </Field>
          {draft.distribution === 'ESIT_TAKSIT' && (
            <TextField
              label={t.win.count}
              inputMode="numeric"
              autoComplete="off"
              value={draft.count}
              onChange={(count) => onChange({ ...draft, count })}
              error={planError(errors, 'count', 'count')}
            />
          )}
        </div>
      )}
    </>
  );
}

interface PlanTableProps {
  draft: PlanDraft;
  preview: PlanPreview | null;
  /** The plan shown answers what is chosen now. */
  fresh: boolean;
  /** Its answer is still awaited. */
  waiting: boolean;
  contractAmount: string;
  errors: Errors;
  /** Said beside the plan: what to do with it. */
  notice: string | null;
  /** Takes the focus when a press only brought the plan up to date. */
  boxRef: Ref<HTMLElement>;
  /** Takes the focus when the total keeps the plan from being saved. */
  mismatchRef: Ref<HTMLParagraphElement>;
  onChange: (draft: PlanDraft) => void;
}

/** The plan to be saved, line by line: the server's own, or the user's rows with the server's total (Req 4, 5, 13). */
export function PlanTable({ draft, preview, fresh, waiting, contractAmount, errors, notice, boxRef, mismatchRef, onChange }: PlanTableProps) {
  const manual = draft.distribution === 'ELLE';
  const bodyRef = useRef<HTMLTableSectionElement>(null);
  /** The row whose month gets the focus after rows were added or removed. */
  const focusRowRef = useRef<number | null>(null);

  useEffect(() => {
    if (focusRowRef.current === null) return;
    bodyRef.current?.querySelectorAll('select')[focusRowRef.current]?.focus();
    focusRowRef.current = null;
  }, [draft.rows]);

  const setRow = (index: number, change: { month?: string; amount?: string }) =>
    onChange({ ...draft, rows: draft.rows.map((row, i) => (i === index ? { ...row, ...change } : row)) });

  const addRow = () => {
    const last = draft.rows.at(-1);
    focusRowRef.current = draft.rows.length;
    const key = Math.max(-1, ...draft.rows.map((row) => row.key)) + 1;
    onChange({ ...draft, rows: [...draft.rows, { key, month: last ? nextMonth(last.month) : draft.thisMonth, amount: '' }] });
  };

  const latestMonth = addMonths(draft.thisMonth, LATEST_START + MAX_ROWS - 1);
  const nextMonth = (month: string) => (month < latestMonth ? addMonths(month, 1) : month);

  const removeRow = (index: number) => {
    focusRowRef.current = Math.min(index, draft.rows.length - 2);
    onChange({ ...draft, rows: draft.rows.filter((_, i) => i !== index) });
  };

  return (
    <section ref={boxRef} tabIndex={-1} aria-label={t.win.plan} aria-busy={waiting} className="plan-box">
      <table className="data-table plan-table">
        <caption>{t.win.plan}</caption>
        <thead>
          <tr>
            <th scope="col">{t.win.columns.period}</th>
            <th scope="col" className="cell-number">
              {t.win.columns.amount}
            </th>
          </tr>
        </thead>
        <tbody ref={bodyRef} className={manual || fresh ? undefined : 'plan-stale'}>
          {manual
            ? draft.rows.map((row, i) => (
                <tr key={row.key} className="plan-row">
                  <td>
                    <Field label={t.win.rowMonth(i + 1)} hiddenLabel error={planError(errors, `lines.${i}.month`, 'month')}>
                      {(control) => (
                        <select {...control} className="field" value={row.month} onChange={(event) => setRow(i, { month: event.target.value })}>
                          <MonthOptions first={draft.thisMonth} count={LATEST_START + MAX_ROWS} />
                        </select>
                      )}
                    </Field>
                  </td>
                  <td className="cell-number">
                    <div className="plan-amount">
                      <TextField
                        label={t.win.rowAmount(i + 1)}
                        hiddenLabel
                        inputMode="decimal"
                        autoComplete="off"
                        value={row.amount}
                        onChange={(amount) => setRow(i, { amount })}
                        error={planError(errors, `lines.${i}.amount`, 'amount')}
                      />
                      <button
                        type="button"
                        className="secondary-button"
                        aria-label={t.win.removeRow(i + 1)}
                        disabled={draft.rows.length === 1}
                        onClick={() => removeRow(i)}
                      >
                        {t.win.remove}
                      </button>
                    </div>
                  </td>
                </tr>
              ))
            : preview?.lines.map((line) => (
                <tr key={line.period}>
                  <td>{formatMonth(line.period)}</td>
                  <td className="cell-number">{formatAmount(line.amount)}</td>
                </tr>
              ))}
        </tbody>
        <tfoot>
          <tr>
            <td>{t.win.total}</td>
            <td className={fresh ? 'cell-number' : 'cell-number plan-stale'}>{preview ? formatAmount(preview.total) : t.quotes.noValue}</td>
          </tr>
        </tfoot>
      </table>
      <div className="plan-foot">
        {manual && (
          <button type="button" className="secondary-button" disabled={draft.rows.length >= MAX_ROWS} onClick={addRow}>
            {t.win.addMonth}
          </button>
        )}
        {/* Always there, so a screen reader hears what appears in it. */}
        <div role="status">
          {fresh && preview?.direction && (
            <p ref={mismatchRef} tabIndex={-1} className="field-error">
              {t.win.mismatch(preview.direction, formatAmount(preview.difference), formatAmount(contractAmount))}
            </p>
          )}
          {notice && <p className="hint">{notice}</p>}
        </div>
        {draft.distribution === 'ESIT_TAKSIT' && <p className="hint">{t.win.rounding}</p>}
      </div>
    </section>
  );
}
