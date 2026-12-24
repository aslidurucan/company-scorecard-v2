import type { ComponentProps, MouseEvent } from 'react';
import { navigate } from './navigation';

interface AppLinkProps extends Omit<ComponentProps<'a'>, 'href' | 'onClick'> {
  to: string;
  /** Runs after the app itself navigated (the phone menu closes). */
  onNavigate?: () => void;
}

/** A link inside the app: a plain click navigates without a page load; "open in a new tab" stays the browser's. */
export function AppLink({ to, onNavigate, children, ...rest }: AppLinkProps) {
  const onClick = (event: MouseEvent) => {
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    navigate(to);
    onNavigate?.();
  };
  return (
    <a {...rest} href={to} onClick={onClick}>
      {children}
    </a>
  );
}
