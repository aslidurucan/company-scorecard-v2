import { HOME_PATH, navigate } from '../navigation';
import { t } from '../strings.tr';
import { AppShell } from './AppShell';

/** The panel alone: a page whose request came back 403 shows it in its own shell. */
export function ForbiddenNotice() {
  return (
    <section className="notice-box">
      <h1>{t.forbidden.heading}</h1>
      <p className="notice-body">{t.forbidden.body}</p>
      <a
        className="primary-link"
        href={HOME_PATH}
        onClick={(event) => {
          event.preventDefault();
          navigate(HOME_PATH);
        }}
      >
        {t.forbidden.back}
      </a>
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
