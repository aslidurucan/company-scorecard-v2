import { useEffect, useId, useRef, useState } from 'react';
import type { SaveAnswer } from '../api';
import { useAuth } from '../auth/AuthProvider';
import { ROLE_CODES, type RoleCode } from '../invitations/invitationsApi';
import { focusIfLost } from '../navigation';
import { Field, useFocusAfterSave, useSave } from '../quotes/formParts';
import { t } from '../strings.tr';
import { changeRole, disableUser, enableUser, type UserDetail } from './usersApi';

interface ActionsProps {
  user: UserDetail;
  /** The user as they are now, and what to say about it. */
  onSaved: (user: UserDetail, message: string) => void;
  /** Any answer but success: the record is no longer what this page shows. */
  onRefused: (answer: Exclude<SaveAnswer<unknown>, { kind: 'ok' }>) => void;
}

const texts = t.users.actions;

function SaveFailed() {
  return (
    <p role="alert" className="form-alert">
      <strong>{texts.failedTitle}</strong> {t.users.errorBody}
    </p>
  );
}

interface QuestionProps extends ActionsProps {
  label: string;
  question: string;
  danger?: boolean;
  send: () => Promise<SaveAnswer<UserDetail>>;
  message: (user: UserDetail) => string;
  onDismiss: () => void;
}

/** Asked anew each time: a request that failed in an earlier question is not shown again. */
function Question({ user, label, question, danger = false, send, message, onSaved, onRefused, onDismiss }: QuestionProps) {
  const questionRef = useRef<HTMLDivElement>(null);
  const textId = useId();
  const { pending, failed, run } = useSave((answer: SaveAnswer<UserDetail>) =>
    answer.kind === 'ok' ? onSaved(answer.data, message(answer.data)) : onRefused(answer),
  );
  const confirmRef = useFocusAfterSave(pending);

  useEffect(() => questionRef.current?.focus(), []);

  return (
    <div ref={questionRef} tabIndex={-1} role="group" aria-label={label} aria-describedby={textId} className="question">
      <p id={textId}>
        {question}
        {user.roleCode === 'sahip' && ` ${texts.invitationsCancelled}`}
      </p>
      {failed && <SaveFailed />}
      <div className="button-row">
        <button
          ref={confirmRef}
          type="button"
          className={danger ? 'secondary-button danger-button' : 'primary-button'}
          disabled={pending}
          onClick={() => void run(send)}
        >
          {pending ? texts.saving : label}
        </button>
        <button type="button" className="secondary-button" disabled={pending} onClick={onDismiss}>
          {texts.dismiss}
        </button>
      </div>
    </div>
  );
}

function EnableAction({ user, onSaved, onRefused }: ActionsProps) {
  const { client } = useAuth();
  const { pending, failed, run } = useSave((answer: SaveAnswer<UserDetail>) =>
    answer.kind === 'ok' ? onSaved(answer.data, texts.enabled(answer.data.name)) : onRefused(answer),
  );
  const buttonRef = useFocusAfterSave(pending);
  return (
    <div className="question">
      {failed && <SaveFailed />}
      <div className="button-row">
        <button ref={buttonRef} type="button" className="primary-button" disabled={pending} onClick={() => void run(() => enableUser(client, user))}>
          {pending ? texts.saving : texts.enable}
        </button>
      </div>
    </div>
  );
}

type Ask = 'role' | 'disable';

/** "Rolü değiştir" and "Devre dışı bırak"; both ask first, and the focus comes back to the button that asked. */
function ActiveActions(props: ActionsProps) {
  const { user } = props;
  const { client } = useAuth();
  const [role, setRole] = useState<RoleCode>(user.roleCode);
  const [asking, setAsking] = useState<Ask | null>(null);
  const [sameRole, setSameRole] = useState(false);
  const askedRef = useRef<Ask | null>(null);
  const roleRef = useRef<HTMLButtonElement>(null);
  const disableRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    if (asking === null) focusIfLost((askedRef.current === 'role' ? roleRef : askedRef.current === 'disable' ? disableRef : null)?.current);
  }, [asking]);

  const ask = (what: Ask) => {
    askedRef.current = what;
    setSameRole(false);
    setAsking(what);
  };
  const dismiss = () => setAsking(null);

  if (asking === 'role') {
    return (
      <Question
        {...props}
        label={texts.changeRole}
        question={texts.roleQuestion(user.name, user.role, t.invitations.roles[role])}
        send={() => changeRole(client, user, role)}
        message={(saved) => texts.roleChanged(saved.name, saved.role)}
        onDismiss={dismiss}
      />
    );
  }

  if (asking === 'disable') {
    return (
      <Question
        {...props}
        label={texts.disable}
        question={texts.disableQuestion(user.name)}
        danger
        send={() => disableUser(client, user)}
        message={(saved) => texts.disabled(saved.name)}
        onDismiss={dismiss}
      />
    );
  }

  return (
    <div className="question">
      <Field label={texts.newRole}>
        {(control) => (
          <select
            {...control}
            className="field"
            value={role}
            onChange={(event) => {
              setSameRole(false);
              setRole(event.target.value as RoleCode);
            }}
          >
            {ROLE_CODES.map((code) => (
              <option key={code} value={code}>
                {t.invitations.roles[code]}
              </option>
            ))}
          </select>
        )}
      </Field>
      {/* Always there, so a screen reader hears the text when it comes. */}
      <p role="status" className="hint">
        {sameRole ? texts.sameRole : ''}
      </p>
      <div className="button-row">
        <button ref={roleRef} type="button" className="primary-button" onClick={() => (role === user.roleCode ? setSameRole(true) : ask('role'))}>
          {texts.changeRole}
        </button>
        <button ref={disableRef} type="button" className="secondary-button danger-button" onClick={() => ask('disable')}>
          {texts.disable}
        </button>
      </div>
    </div>
  );
}

/** What an owner may do with a user (spec 0009): no one changes their own role or access; a disabled user's role stays. */
export function UserActions(props: ActionsProps) {
  if (props.user.isSelf) return <p className="question hint">{texts.ownRecord}</p>;
  return props.user.status === 'active' ? <ActiveActions {...props} /> : <EnableAction {...props} />;
}
