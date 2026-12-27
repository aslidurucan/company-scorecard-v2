import { useEffect, useRef, useState, type FormEvent } from 'react';
import type { Errors } from '../api';
import { useAuth } from '../auth/AuthProvider';
import { t } from '../strings.tr';
import { Field, NoteField, useFocusAfterSave, useFocusOnError, useSave } from './formParts';
import { abandonQuote, LOSS_REASONS, loseQuote, type QuoteDetail, type SaveAnswer } from './quotesApi';

interface OutcomeFormProps {
  quote: QuoteDetail;
  outcome: 'lose' | 'abandon';
  /** Every answer but "these fields are wrong", which the form shows itself. */
  onAnswer: (answer: Exclude<SaveAnswer, { kind: 'invalid' }>) => void;
  /** The quote is closed, whether or not this form is still on the screen. */
  onSaved: () => void;
  onCancel: () => void;
}

/** "Kaybedildi" and "Vazgeçildi" (spec 0006, Req 3): a loss needs its reason, the note is optional in both. */
export function OutcomeForm({ quote: latest, outcome, onAnswer, onSaved, onCancel }: OutcomeFormProps) {
  const { client } = useAuth();
  // The version sent is the one the user decided on: a later one would hide a change from the server (Req 11).
  const [quote] = useState(latest);
  const [reason, setReason] = useState('');
  const [note, setNote] = useState('');
  const [errors, setErrors] = useState<Errors>({});
  const form = useFocusOnError(errors);
  const headingRef = useRef<HTMLHeadingElement>(null);
  const { pending, failed, run } = useSave(
    (answer: SaveAnswer) => (answer.kind === 'invalid' ? setErrors(answer.errors) : onAnswer(answer)),
    onSaved,
  );
  const submitRef = useFocusAfterSave(pending);
  const texts = t.quotes.outcome;

  useEffect(() => headingRef.current?.focus(), []);

  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run(() =>
      outcome === 'lose'
        ? loseQuote(client, quote.id, quote.version, reason || null, note)
        : abandonQuote(client, quote.id, quote.version, note),
    );
  };

  return (
    <section aria-label={texts[outcome].title} className="panel">
      <form ref={form} className="form" noValidate onSubmit={submit}>
        <h3 ref={headingRef} tabIndex={-1} className="form-title">
          {texts[outcome].title}
        </h3>
        {failed && (
          <p role="alert" className="form-alert">
            {texts.failed}
          </p>
        )}
        {outcome === 'lose' ? (
          <Field label={texts.reason} error={errors.reason && texts.reasonError}>
            {(control) => (
              <select {...control} className="field" value={reason} onChange={(event) => setReason(event.target.value)}>
                <option value="">{texts.chooseReason}</option>
                {LOSS_REASONS.map((code) => (
                  <option key={code} value={code}>
                    {t.quotes.lossReasons[code]}
                  </option>
                ))}
              </select>
            )}
          </Field>
        ) : (
          <p className="hint">{texts.notInRate}</p>
        )}
        <NoteField label={texts.note} rows={3} value={note} onChange={setNote} error={errors.note && texts.noteError} />
        <p className="hint">{texts.final}</p>
        <div className="button-row">
          <button ref={submitRef} type="submit" className="primary-button" disabled={pending}>
            {pending ? t.quotes.saving : texts[outcome].submit}
          </button>
          <button type="button" className="secondary-button" disabled={pending} onClick={onCancel}>
            {t.quotes.goBack}
          </button>
        </div>
      </form>
    </section>
  );
}
