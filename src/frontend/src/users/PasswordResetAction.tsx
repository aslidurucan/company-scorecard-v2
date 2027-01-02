import { useAuth } from '../auth/AuthProvider';
import { LinkReady } from '../LinkReady';
import { passwordResetLink } from '../navigation';
import { t } from '../strings.tr';
import { Question, type Refused } from './Question';
import { createPasswordResetLink, type PasswordResetReadyData, type UserDetail } from './usersApi';

const texts = t.users.passwordReset;

interface PasswordResetQuestionProps {
  user: UserDetail;
  onReady: (ready: PasswordResetReadyData) => void;
  onRefused: (answer: Refused) => void;
  onDismiss: () => void;
}

/** Asks before a link is made, and says so when it replaces one that is still pending (spec 0011, Req 1). */
export function PasswordResetQuestion({ user, onReady, onRefused, onDismiss }: PasswordResetQuestionProps) {
  const { client } = useAuth();
  return (
    <Question
      label={texts.make}
      question={user.passwordReset ? `${texts.question(user.name)} ${texts.replaces}` : texts.question(user.name)}
      confirm={texts.confirm}
      confirming={texts.making}
      failedTitle={texts.failedTitle}
      send={() => createPasswordResetLink(client, user)}
      onDone={onReady}
      onRefused={onRefused}
      onDismiss={onDismiss}
    />
  );
}

/** "Parola yenileme bağlantısı hazır": the link, this once; the way back shows the user as they are now. */
export function PasswordResetReady({ name, ready, onBack }: { name: string; ready: PasswordResetReadyData; onBack: () => void }) {
  return (
    <LinkReady title={texts.readyTitle} message={texts.created(name)} label={texts.link} link={passwordResetLink(ready.token)} expiresAt={ready.expiresAt}>
      <button type="button" className="secondary-button" onClick={onBack}>
        {texts.backToUser}
      </button>
    </LinkReady>
  );
}
