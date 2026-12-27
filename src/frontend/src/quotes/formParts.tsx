import { useCallback, useEffect, useId, useRef, useState, type ComponentProps, type ReactNode } from 'react';
import { t } from '../strings.tr';
import type { Errors } from '../api';
import { focusIfLost } from '../navigation';
import type { FieldErrors, QuoteField } from './quotesApi';

/** The text beside a refused field: what to do, not what went wrong (spec 0004, Req 1). */
export function errorText(errors: FieldErrors, field: QuoteField): string | undefined {
  const reason = errors[field];
  if (reason === undefined) return undefined;
  const messages: Record<string, string> = t.quotes.fieldErrors[field];
  return messages[reason] ?? messages.other;
}

interface FieldProps {
  label: string;
  error?: string;
  /** The label is only read out: the table's own header shows it. */
  hiddenLabel?: boolean;
  children: (control: { id: string; 'aria-invalid': true | undefined; 'aria-describedby': string | undefined }) => ReactNode;
}

/** Label, control and the error tied to it. */
export function Field({ label, error, hiddenLabel = false, children }: FieldProps) {
  const id = useId();
  const errorId = `${id}-error`;
  return (
    <div className="form-field">
      <label htmlFor={id} className={hiddenLabel ? 'visually-hidden' : 'form-label'}>
        {label}
      </label>
      {children({ id, 'aria-invalid': error ? true : undefined, 'aria-describedby': error ? errorId : undefined })}
      {error && (
        <p id={errorId} className="field-error">
          {error}
        </p>
      )}
    </div>
  );
}

interface TextFieldProps extends Omit<ComponentProps<'input'>, 'onChange' | 'value'> {
  label: string;
  error?: string;
  hiddenLabel?: boolean;
  value: string;
  onChange: (value: string) => void;
}

export function TextField({ label, error, hiddenLabel, onChange, ...input }: TextFieldProps) {
  return (
    <Field label={label} error={error} hiddenLabel={hiddenLabel}>
      {(control) => <input {...input} {...control} className="field" onChange={(event) => onChange(event.target.value)} />}
    </Field>
  );
}

interface NoteFieldProps {
  label: string;
  error?: string;
  rows: number;
  value: string;
  onChange: (value: string) => void;
}

export function NoteField({ label, error, rows, value, onChange }: NoteFieldProps) {
  return (
    <Field label={label} error={error}>
      {(control) => (
        <textarea {...control} className="field field-note" rows={rows} value={value} onChange={(event) => onChange(event.target.value)} />
      )}
    </Field>
  );
}

/** A ref for the form: when the server refuses fields, focus goes to the first of them (AC-15). */
export function useFocusOnError(errors: Errors) {
  const formRef = useRef<HTMLFormElement>(null);
  useEffect(() => {
    if (Object.keys(errors).length > 0) formRef.current?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [errors]);
  return formRef;
}

/**
 * One change at a time: a second click while the first is on its way sends nothing (AC-1), also before the button
 * has re-rendered as disabled. After the user left the screen the answer is no longer shown there, but
 * `onSaved` still runs, so the list learns of the change.
 */
export function useSave<A extends { kind: string }>(onAnswer: (answer: A) => void, onSaved?: () => void) {
  const [pending, setPending] = useState(false);
  const [failed, setFailed] = useState(false);
  const busyRef = useRef(false);
  const mountedRef = useRef(true);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  const run = useCallback(
    async (send: () => Promise<A>) => {
      if (busyRef.current) return;
      busyRef.current = true;
      setPending(true);
      setFailed(false);
      try {
        const answer = await send();
        if (answer.kind === 'ok') onSaved?.();
        if (mountedRef.current) onAnswer(answer);
      } catch {
        setFailed(true);
      } finally {
        busyRef.current = false;
        setPending(false);
      }
    },
    [onAnswer, onSaved],
  );

  return { pending, failed, run };
}

/**
 * A ref for the save button: it is disabled while its request runs, and a browser takes the focus from a disabled
 * button. An answer that leaves the form on the screen gives it back, unless a refused field or the conflict has it.
 */
export function useFocusAfterSave(pending: boolean) {
  const buttonRef = useRef<HTMLButtonElement>(null);
  const wasPendingRef = useRef(false);
  useEffect(() => {
    if (wasPendingRef.current && !pending) focusIfLost(buttonRef.current);
    wasPendingRef.current = pending;
  }, [pending]);
  return buttonRef;
}

/**
 * Shown before the form in the page, so it takes a lost focus before the form's own button does. It also takes it from
 * the button that brought the conflict: browsers differ in how soon a disabled button loses its focus.
 */
export function ConflictAlert({ onReload }: { onReload: () => void }) {
  const boxRef = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (document.activeElement?.matches('[type="submit"]')) boxRef.current?.focus();
    else focusIfLost(boxRef.current);
  }, []);
  return (
    <div ref={boxRef} tabIndex={-1} role="alert" className="alert-box">
      <p>{t.quotes.conflict}</p>
      <button type="button" className="secondary-button" onClick={onReload}>
        {t.quotes.loadCurrent}
      </button>
    </div>
  );
}
