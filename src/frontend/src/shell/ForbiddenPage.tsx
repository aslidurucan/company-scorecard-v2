import type { Ref } from 'react';
import { AppLink } from '../AppLink';
import { HOME_PATH } from '../navigation';
import { t } from '../strings.tr';
import { AppShell } from './AppShell';

/** The panel alone: a page whose request came back 403 shows it in its own shell. */
export function ForbiddenNotice({ headingRef }: { headingRef?: Ref<HTMLHeadingElement> }) {
  return (
    <section className="notice-box">
      <h1 ref={headingRef} tabIndex={-1}>{t.forbidden.heading}</h1>
      <p className="notice-body">{t.forbidden.body}</p>
      <AppLink className="primary-link" to={HOME_PATH}>
        {t.forbidden.back}
      </AppLink>
    </section>
  );
}

/** "Yetki yok" (spec 0003, Req 7): the role cannot see this page; the way back is Karne. */
export function ForbiddenPage({ title }: { title: string }) {
  return (
    <AppShell title={title}>
      <ForbiddenNotice />
    </AppShell>
  );
}
