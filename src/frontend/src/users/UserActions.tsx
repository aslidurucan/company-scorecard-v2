import { useEffect, useRef, useState } from 'react';
import type { SaveAnswer } from '../api';
import { useAuth } from '../auth/AuthProvider';
import { ROLE_CODES, type RoleCode } from '../invitations/invitationsApi';
import { focusIfLost } from '../navigation';
import { Field, useFocusAfterSave, useSave } from '../quotes/formParts';
import { t } from '../strings.tr';
import { PasswordResetQuestion } from './PasswordResetAction';
import { ActionFailed, Question, type Refused } from './Question';
import { changeRole, disableUser, enableUser, type PasswordResetReadyData, type UserDetail } from './usersApi';

interface ActionsProps {
  user: UserDetail;
  /** The user as they are now, and what to say about it. */
  onSaved: (user: UserDetail, message: string) => void;
  onLinkReady: (ready: PasswordResetReadyData) => void;
  onRefused: (answer: Refused) => void;
}

const texts = t.users.actions;

/** What a change ends besides the session: the person's own pending link, and what an owner made (spec 0011, Req 3). */
const withCancelled = (question: string, user: UserDetail) =>
  [question, user.passwordReset && texts.linkCancelled, user.roleCode === 'sahip' && texts.ownerLeaves].filter(Boolean).join(' ');

function EnableAction({ user, onSaved, onRefused }: ActionsProps) {
  const { client } = useAuth();
  const { pending, failed, run } = useSave((answer: SaveAnswer<UserDetail>) =>
    answer.kind === 'ok' ? onSaved(answer.data, texts.enabled(answer.data.name)) : onRefused(answer),
  );
  const buttonRef = useFocusAfterSave(pending);
  return (
    <div className="question">
      {failed && <ActionFailed title={texts.failedTitle} />}
      <div className="button-row">
        <button ref={buttonRef} type="button" className="primary-button" disabled={pending} onClick={() => void run(() => enableUser(client, user))}>
          {pending ? texts.saving : texts.enable}
        </button>
      </div>
    </div>
  );
}

type Ask = 'role' | 'disable' | 'reset';

/** "Rolü değiştir", "Devre dışı bırak" and "Parola yenileme bağlantısı üret"; each asks first, and the focus comes back to the button that asked. */
function ActiveActions(props: ActionsProps) {
  const { user, onSaved, onLinkReady, onRefused } = props;
  const { client } = useAuth();
  const [role, setRole] = useState<RoleCode>(user.roleCode);
  const [asking, setAsking] = useState<Ask | null>(null);
  const [sameRole, setSameRole] = useState(false);
  const askedRef = useRef<Ask | null>(null);
  const roleRef = useRef<HTMLButtonElement>(null);
  const disableRef = useRef<HTMLButtonElement>(null);
  const resetRef = useRef<HTMLButtonElement>(null);

  useEffect(() => {
    const buttons = { role: roleRef, disable: disableRef, reset: resetRef };
    if (asking === null && askedRef.current) focusIfLost(buttons[askedRef.current].current);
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
        label={texts.changeRole}
        question={withCancelled(texts.roleQuestion(user.name, user.role, t.invitations.roles[role]), user)}
        send={() => changeRole(client, user, role)}
        onDone={(saved) => onSaved(saved, texts.roleChanged(saved.name, saved.role))}
        onRefused={onRefused}
        onDismiss={dismiss}
      />
    );
  }

  if (asking === 'disable') {
    return (
      <Question
        label={texts.disable}
        question={withCancelled(texts.disableQuestion(user.name), user)}
        danger
        send={() => disableUser(client, user)}
        onDone={(saved) => onSaved(saved, texts.disabled(saved.name))}
        onRefused={onRefused}
        onDismiss={dismiss}
      />
    );
  }

  if (asking === 'reset') return <PasswordResetQuestion user={user} onReady={onLinkReady} onRefused={onRefused} onDismiss={dismiss} />;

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
        <button ref={resetRef} type="button" className="secondary-button" onClick={() => ask('reset')}>
          {t.users.passwordReset.make}
        </button>
      </div>
    </div>
  );
}

/** What an owner may do with a user (specs 0009 and 0011): no one changes their own role, access or password here; a disabled user's role stays. */
export function UserActions(props: ActionsProps) {
  if (props.user.isSelf) return <p className="question hint">{texts.ownRecord}</p>;
  return props.user.status === 'active' ? <ActiveActions {...props} /> : <EnableAction {...props} />;
}
