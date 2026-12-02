import type { RefObject } from "react";
import styles from "./SearchInput.module.css";
import { Icon } from "./Icon";

type Props = {
  // The accessible name; the placeholder shows what to type.
  label: string;
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
  inputRef?: RefObject<HTMLInputElement | null>;
};

// A text field that narrows what is shown below it as the user types.
export function SearchInput({ label, placeholder, value, onChange, inputRef }: Props) {
  return (
    <div className={styles.root}>
      <span className={styles.icon}>
        <Icon name="search" size={16} />
      </span>
      <input
        ref={inputRef}
        type="search"
        className={styles.input}
        aria-label={label}
        placeholder={placeholder}
        value={value}
        onChange={(event) => onChange(event.target.value)}
      />
    </div>
  );
}
