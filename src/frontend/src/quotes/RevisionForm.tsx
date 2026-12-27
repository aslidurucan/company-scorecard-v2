import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { t } from '../strings.tr';
import { toApiAmount, toTypedAmount } from './amount';
import { errorText, NoteField, TextField, useFocusOnError, useSave } from './formParts';
import { addRevision, type FieldErrors, type QuoteDetail, type SaveAnswer } from './quotesApi';

interface RevisionFormProps {
  quote: QuoteDetail;
  /** Every answer but "these fields are wrong", which the form shows itself. */
  onAnswer: (answer: Exclude<SaveAnswer, { kind: 'invalid' }>) => void;
  /** The revision is kept, whether or not this form is still on the screen. */
  onSaved: () => void;
  onCancel: () => void;
}

/** "Revizyon ekle" (spec 0004, Req 7): starts from the current amount and validity; the note is always new. */
export function RevisionForm({ quote: latest, onAnswer, onSaved, onCancel }: RevisionFormProps) {
  const { client } = useAuth();
  // The version sent is the one the fields were filled from: a later one would hide a change from the server (Req 11).
  const [quote] = useState(latest);
  const current = quote.revisions[0]!;
  const [amount, setAmount] = useState(() => toTypedAmount(current.amount));
  const [validUntil, setValidUntil] = useState(current.validUntil);
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<FieldErrors>({});
  const form = useFocusOnError(errors);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const { pending, failed, run } = useSave(
    (answer: SaveAnswer) => (answer.kind === 'invalid' ? setErrors(answer.errors) : onAnswer(answer)),
    onSaved,
  );

  useEffect(() => headingRef.current?.focus(), []);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run(() =>
      addRevision(client, quote.id, quote.version, { amount: toApiAmount(amount), validUntil: validUntil || null, note }),
    );
  };

  return (
    <section aria-label={t.quotes.revise} className="panel">
      <form ref={form} className="form" noValidate onSubmit={submit}>
        <h3 ref={headingRef} tabIndex={-1} className="form-title">
          {t.quotes.newRevision(current.number + 1)}
        </h3>
        {failed && (
          <p role="alert" className="form-alert">
            {t.quotes.saveFailed}
          </p>
        )}
        <TextField label={t.quotes.fields.amount} inputMode="decimal" autoComplete="off" value={amount} onChange={setAmount} error={errorText(errors, 'amount')} />
        <TextField label={t.quotes.fields.validUntil} type="date" value={validUntil} onChange={setValidUntil} error={errorText(errors, 'validUntil')} />
        <NoteField label={t.quotes.fields.revisionNote} rows={3} value={note} onChange={setNote} error={errorText(errors, 'note')} />
        <div className="button-row">
          <button type="submit" className="primary-button" disabled={pending}>
            {pending ? t.quotes.saving : t.quotes.saveRevision}
          </button>
          <button type="button" className="secondary-button" disabled={pending} onClick={onCancel}>
            {t.quotes.cancel}
          </button>
        </div>
      </form>
    </section>
  );
}
