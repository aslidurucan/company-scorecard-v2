import type { ComponentProps, MouseEvent } from 'react';
import { FOCUS_LOST, navigate } from './navigation';

interface AppLinkProps extends Omit<ComponentProps<'a'>, 'href' | 'onClick'> {
  to: string;
  /** Runs after the app itself navigated (the phone menu closes). */
  onNavigate?: () => void;
  /** The page opened puts the focus on its heading: this link goes away with its own page. */
  movesFocus?: boolean;
}

/** A link inside the app: a plain click navigates without a page load; "open in a new tab" stays the browser's. */
export function AppLink({ to, onNavigate, movesFocus = false, children, ...rest }: AppLinkProps) {
  const onClick = (event: MouseEvent) => {
    if (event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    event.preventDefault();
    navigate(to, movesFocus ? FOCUS_LOST : null);
    onNavigate?.();
  };
  return (
    <a {...rest} href={to} onClick={onClick}>
      {children}
    </a>
  );
}
