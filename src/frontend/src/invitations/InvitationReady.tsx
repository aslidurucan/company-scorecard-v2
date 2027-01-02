import { AppLink } from '../AppLink';
import { LinkReady } from '../LinkReady';
import { invitationLink, USERS_PATH } from '../navigation';
import { t } from '../strings.tr';
import type { InvitationReadyData } from './invitationsApi';

/** "Davet hazır": after an invitation is made or renewed (spec 0008, Req 2 and 4). */
export function InvitationReady({ message, ready }: { message: string; ready: InvitationReadyData }) {
  const texts = t.invitations;
  return (
    <LinkReady title={texts.readyTitle} message={message} label={texts.link} link={invitationLink(ready.token)} expiresAt={ready.expiresAt}>
      <AppLink className="secondary-button" to={USERS_PATH}>
        {texts.backToUsers}
      </AppLink>
    </LinkReady>
  );
}
