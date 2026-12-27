import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react';
import { AppLink } from '../AppLink';
import { useAuth } from '../auth/AuthProvider';
import type { AuthClient } from '../auth/authClient';
import { FOCUS_LOST, navigate, quotePath, QUOTES_PATH, redirect } from '../navigation';
import { AppShell } from '../shell/AppShell';
import { ForbiddenNotice } from '../shell/ForbiddenPage';
import { t } from '../strings.tr';
import { toApiAmount, toTypedAmount } from './amount';
import { CustomerPicker, type CustomerChoice } from './CustomerPicker';
import { ConflictAlert, errorText, Field, NoteField, TextField, useFocusOnError, useSave } from './formParts';
import {
  editDraft,
  fetchOwners,
  fetchQuote,
  openQuote,
  type Answer,
  type FieldErrors,
  type Owner,
  type QuoteDetail,
  type SaveAnswer,
} from './quotesApi';

interface FormData {
  draft: QuoteDetail | null;
  owners: Owner[];
}

type State = { kind: 'loading' } | { kind: 'ready'; data: FormData } | { kind: 'forbidden' } | { kind: 'not-found' } | { kind: 'error' };

async function read(client: AuthClient, id: string | null): Promise<Answer<FormData>> {
  const [owners, draft] = await Promise.all([fetchOwners(client), id === null ? null : fetchQuote(client, id)]);
  if (owners.kind !== 'ok') return owners;
  if (draft && draft.kind !== 'ok') return draft;
  return { kind: 'ok', data: { draft: draft?.data ?? null, owners: owners.data.selectable } };
}

interface QuoteFormProps extends FormData {
  onAnswer: (answer: Exclude<SaveAnswer, { kind: 'invalid' }>) => void;
}

function QuoteForm({ draft, owners, onAnswer }: QuoteFormProps) {
  const { client } = useAuth();
  const current = draft?.revisions[0];
  const [customer, setCustomer] = useState<CustomerChoice | null>(draft && { id: draft.customerId, title: draft.customer });
  const [title, setTitle] = useState(draft?.title ?? '');
  const [amount, setAmount] = useState(() => (current ? toTypedAmount(current.amount) : ''));
  const [validUntil, setValidUntil] = useState(current?.validUntil ?? '');
  const [note, setNote] = useState(current?.note ?? '');
  const [ownerId, setOwnerId] = useState(draft?.ownerId ?? owners[0]?.id ?? null);
  const [errors, setErrors] = useState<FieldErrors>({});
  const form = useFocusOnError(errors);
  const { pending, failed, run } = useSave((answer: SaveAnswer) =>
    answer.kind === 'invalid' ? setErrors(answer.errors) : onAnswer(answer),
  );

  // A draft's owner stays on offer when their role no longer allows choosing them (plan 0004, Risks 8).
  const choices = draft && !owners.some((owner) => owner.id === draft.ownerId) ? [...owners, { id: draft.ownerId, name: draft.owner }] : owners;

  const submit = (event: FormEvent) => {
    event.preventDefault();
    const fields = {
      customerId: customer?.id ?? null,
      customerTitle: customer && customer.id === null ? customer.title : null,
      title,
      amount: toApiAmount(amount), // null when it cannot be read: the server refuses it with the other fields
      validUntil: validUntil || null,
      note,
      ownerId,
    };
    void run(() => (draft ? editDraft(client, draft.id, draft.version, fields) : openQuote(client, fields)));
  };

  return (
    <form ref={form} className="form" noValidate onSubmit={submit}>
      {failed && (
        <p role="alert" className="form-alert">
          {t.quotes.saveFailed}
        </p>
      )}
      <CustomerPicker value={customer} onChange={setCustomer} error={errorText(errors, 'customer')} />
      <TextField label={t.quotes.fields.title} autoComplete="off" value={title} onChange={setTitle} error={errorText(errors, 'title')} />
      <div className="form-pair">
        <TextField label={t.quotes.fields.amount} inputMode="decimal" autoComplete="off" value={amount} onChange={setAmount} error={errorText(errors, 'amount')} />
        <TextField label={t.quotes.fields.validUntil} type="date" value={validUntil} onChange={setValidUntil} error={errorText(errors, 'validUntil')} />
      </div>
      <NoteField label={t.quotes.fields.note} rows={4} value={note} onChange={setNote} error={errorText(errors, 'note')} />
      {choices.length > 1 && (
        <Field label={t.quotes.fields.owner} error={errorText(errors, 'owner')}>
          {(control) => (
            <select {...control} className="field" value={ownerId ?? ''} onChange={(event) => setOwnerId(event.target.value)}>
              {choices.map((owner) => (
                <option key={owner.id} value={owner.id}>
                  {owner.name}
                </option>
              ))}
            </select>
          )}
        </Field>
      )}
      <div className="button-row">
        <button type="submit" className="primary-button" disabled={pending}>
          {pending ? t.quotes.saving : t.quotes.saveDraft}
        </button>
        {pending ? (
          <button type="button" className="secondary-button" disabled>
            {t.quotes.cancel}
          </button>
        ) : (
          <AppLink className="secondary-button" to={draft ? quotePath(draft.id) : QUOTES_PATH}>
            {t.quotes.cancel}
          </AppLink>
        )}
      </div>
    </form>
  );
}

/** "Yeni teklif" (id null) and "Taslağı düzenle" (spec 0004, Req 1 and 6). */
export function QuoteFormPage({ id }: { id: string | null }) {
  const { client } = useAuth();
  const [state, setState] = useState<State>({ kind: 'loading' });
  const [conflict, setConflict] = useState(false);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const reloadedRef = useRef(false);

  const load = useCallback(() => {
    let active = true;
    read(client, id).then(
      (answer) => {
        if (!active) return;
        const draft = answer.kind === 'ok' ? answer.data.draft : null;
        if (draft && !draft.actions.includes('edit')) redirect(quotePath(draft.id)); // sent meanwhile: frozen (Req 6)
        else setState(answer.kind === 'ok' ? { kind: 'ready', data: answer.data } : answer);
      },
      () => active && setState({ kind: 'error' }),
    );
    return () => {
      active = false;
    };
  }, [client, id]);

  useEffect(() => load(), [load]);

  // The button that was pressed goes away with its alert: focus moves to the form's heading.
  useEffect(() => {
    if (!reloadedRef.current) return;
    reloadedRef.current = false;
    headingRef.current?.focus();
  }, [state.kind]);

  const reload = () => {
    reloadedRef.current = true;
    setConflict(false);
    setState({ kind: 'loading' });
    load();
  };

  if (state.kind === 'forbidden') {
    return (
      <AppShell title={t.quotes.pageTitle}>
        <ForbiddenNotice />
      </AppShell>
    );
  }

  const draft = state.kind === 'ready' ? state.data.draft : null;
  return (
    <AppShell title={t.quotes.pageTitle}>
      <AppLink className="back-link" to={QUOTES_PATH}>
        {t.quotes.back}
      </AppLink>
      {state.kind === 'not-found' && (
        <section className="notice-box">
          <h1>{t.quotes.notFoundTitle}</h1>
          <p className="notice-body">{t.quotes.notFoundBody}</p>
        </section>
      )}
      {state.kind === 'error' && (
        <div role="alert" className="error-box">
          <p className="error-title">{t.quotes.formErrorTitle}</p>
          <p className="muted">{t.quotes.errorBody}</p>
          <button type="button" className="primary-button" onClick={reload}>
            {t.quotes.retry}
          </button>
        </div>
      )}
      {conflict && <ConflictAlert onReload={reload} />}
      {(state.kind === 'loading' || state.kind === 'ready') && (
        <section className="panel form-panel" aria-busy={state.kind === 'loading'}>
          <div className="page-heading">
            <h1 ref={headingRef} tabIndex={-1}>
              {draft ? t.quotes.editTitle(draft.number) : id === null ? t.quotes.newTitle : t.quotes.editTitleLoading}
            </h1>
            <p className="muted">{id === null ? t.quotes.newSubtitle : t.quotes.editSubtitle}</p>
          </div>
          {state.kind === 'loading' ? (
            <>
              <p role="status" className="visually-hidden">
                {t.quotes.formLoading}
              </p>
              <div className="skeleton skeleton-value" />
              <div className="skeleton skeleton-value" />
            </>
          ) : (
            <QuoteForm
              {...state.data}
              onAnswer={(answer) => {
                if (answer.kind === 'ok') navigate(quotePath(answer.data.id), FOCUS_LOST);
                else if (answer.kind === 'conflict') setConflict(true);
                else setState(answer);
              }}
            />
          )}
        </section>
      )}
    </AppShell>
  );
}
