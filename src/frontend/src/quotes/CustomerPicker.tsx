import { useEffect, useId, useRef, useState, type KeyboardEvent } from 'react';
import { useAuth } from '../auth/AuthProvider';
import { t } from '../strings.tr';
import { Field } from './formParts';
import { searchCustomers, type Customer } from './quotesApi';

/** An existing customer (id) or a new one, opened together with the quote (id null). */
export interface CustomerChoice {
  id: string | null;
  title: string;
}

export const SEARCH_DELAY_MS = 200;

const sameTitle = (a: string, b: string) =>
  a.trim().replace(/\s+/g, ' ').toLocaleLowerCase('tr-TR') === b.trim().replace(/\s+/g, ' ').toLocaleLowerCase('tr-TR');

interface CustomerPickerProps {
  value: CustomerChoice | null;
  /** null while the text is only typed: a customer counts once it is chosen from the list. */
  onChange: (choice: CustomerChoice | null) => void;
  error?: string;
}

/** Search and choose, or add by title (spec 0004, Req 3): arrows move, Enter chooses, Esc closes. */
export function CustomerPicker({ value, onChange, error }: CustomerPickerProps) {
  const { client } = useAuth();
  const listId = useId();
  const [text, setText] = useState(value?.title ?? '');
  const [options, setOptions] = useState<CustomerChoice[]>([]);
  const [active, setActive] = useState(0);
  const [failed, setFailed] = useState(false);
  const searchRef = useRef(0);
  const timerRef = useRef<ReturnType<typeof setTimeout>>(undefined);
  const open = options.length > 0;

  const stopSearch = () => {
    searchRef.current++;
    clearTimeout(timerRef.current);
  };
  useEffect(
    () => () => {
      searchRef.current++;
      clearTimeout(timerRef.current);
    },
    [],
  );

  const offer = (typed: string, found: Customer[]) => {
    const isKnown = found.some((customer) => sameTitle(customer.title, typed));
    setOptions(isKnown ? found : [...found, { id: null, title: typed }]);
    setActive(0);
  };

  const type = (typed: string) => {
    stopSearch();
    setText(typed);
    setOptions([]);
    setFailed(false);
    onChange(null);
    const wanted = typed.trim();
    if (!wanted) return;
    const mine = searchRef.current;
    timerRef.current = setTimeout(() => {
      searchCustomers(client, wanted).then(
        (answer) => searchRef.current === mine && offer(wanted, answer.kind === 'ok' ? answer.data : []),
        () => {
          if (searchRef.current !== mine) return;
          setFailed(true);
          offer(wanted, []); // the server still finds an existing customer of the same title
        },
      );
    }, SEARCH_DELAY_MS);
  };

  const close = () => {
    stopSearch();
    setOptions([]);
  };

  const choose = (choice: CustomerChoice) => {
    close();
    setText(choice.title);
    onChange(choice);
  };

  const onKeyDown = (event: KeyboardEvent) => {
    if (event.key === 'Enter' && value === null && text.trim()) {
      event.preventDefault(); // Enter chooses; it never submits a half-chosen customer
      if (open) choose(options[active]!);
    } else if (event.key === 'Escape' && open) {
      event.preventDefault();
      close();
    } else if ((event.key === 'ArrowDown' || event.key === 'ArrowUp') && open) {
      event.preventDefault();
      setActive((active + (event.key === 'ArrowDown' ? 1 : options.length - 1)) % options.length);
    }
  };

  return (
    <Field label={t.quotes.fields.customer} error={error}>
      {(control) => (
        <>
          <input
            {...control}
            className="field"
            role="combobox"
            autoComplete="off"
            aria-autocomplete="list"
            aria-expanded={open}
            aria-controls={open ? listId : undefined}
            aria-activedescendant={open ? `${listId}-${active}` : undefined}
            value={text}
            onChange={(event) => type(event.target.value)}
            onKeyDown={onKeyDown}
            onBlur={close}
          />
          {open && (
            <ul id={listId} role="listbox" aria-label={t.quotes.customers} className="options">
              {options.map((option, index) => (
                <li
                  key={option.id ?? 'new'}
                  id={`${listId}-${index}`}
                  role="option"
                  aria-selected={index === active}
                  className={option.id ? 'option' : 'option option-new'}
                  onMouseDown={(event) => event.preventDefault()} // keeps the focus in the input
                  onClick={() => choose(option)}
                >
                  {option.id ? option.title : t.quotes.addCustomer(option.title)}
                </li>
              ))}
            </ul>
          )}
          {failed && (
            <p role="status" className="hint">
              {t.quotes.searchFailed}
            </p>
          )}
          {value !== null && value.id === null && (
            <p role="status" className="hint">
              {t.quotes.newCustomerHint}
            </p>
          )}
        </>
      )}
    </Field>
  );
}
