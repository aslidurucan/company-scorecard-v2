import { useEffect, useId, useRef } from 'react';
import type { SaveAnswer } from '../api';
import { useFocusAfterSave, useSave } from '../quotes/formParts';
import { t } from '../strings.tr';

/** Any answer but success: the record is no longer what the page shows. */
export type Refused = Exclude<SaveAnswer<unknown>, { kind: 'ok' }>;

export function ActionFailed({ title }: { title: string }) {
  return (
    <p role="alert" className="form-alert">
      <strong>{title}</strong> {t.users.errorBody}
    </p>
  );
}

interface QuestionProps<T> {
  /** What is asked about: the name of the button that asked. */
  label: string;
  question: string;
  confirm?: string;
  confirming?: string;
  failedTitle?: string;
  danger?: boolean;
  send: () => Promise<SaveAnswer<T>>;
  onDone: (data: T) => void;
  onRefused: (answer: Refused) => void;
  onDismiss: () => void;
}

const texts = t.users.actions;

/** Asked anew each time: a request that failed in an earlier question is not shown again. */
export function Question<T>({
  label,
  question,
  confirm = label,
  confirming = texts.saving,
  failedTitle = texts.failedTitle,
  danger = false,
  send,
  onDone,
  onRefused,
  onDismiss,
}: QuestionProps<T>) {
  const questionRef = useRef<HTMLDivElement>(null);
  const textId = useId();
  const { pending, failed, run } = useSave((answer: SaveAnswer<T>) => (answer.kind === 'ok' ? onDone(answer.data) : onRefused(answer)));
  const confirmRef = useFocusAfterSave(pending);

  useEffect(() => questionRef.current?.focus(), []);

  return (
    <div ref={questionRef} tabIndex={-1} role="group" aria-label={label} aria-describedby={textId} className="question">
      <p id={textId}>{question}</p>
      {failed && <ActionFailed title={failedTitle} />}
      <div className="button-row">
        <button
          ref={confirmRef}
          type="button"
          className={danger ? 'secondary-button danger-button' : 'primary-button'}
          disabled={pending}
          onClick={() => void run(send)}
        >
          {pending ? confirming : confirm}
        </button>
        <button type="button" className="secondary-button" disabled={pending} onClick={onDismiss}>
          {texts.dismiss}
        </button>
      </div>
    </div>
  );
}
