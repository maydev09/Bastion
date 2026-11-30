import { Toggle } from "@base-ui/react/toggle";
import styles from "./ToggleGroup.module.css";

type Props<Value extends string> = {
  // The accessible name of the group.
  label: string;
  // A disabled item shows grayed out, e.g. a choice that makes no sense yet.
  // A hint is a small line under the label, e.g. how many rows the choice matches.
  items: { value: Value; label: string; hint?: string; disabled?: boolean }[];
  // The values whose buttons are pressed.
  pressed: Value[];
  onToggle: (value: Value) => void;
  // One under the other, e.g. in a narrow panel; side by side otherwise.
  vertical?: boolean;
};

// Joined buttons that stay pressed, e.g. a choice of one mode or a few numbers next to each other.
// What a click does is the caller's: it may press one button only, or several.
export function ToggleGroup<Value extends string>({
  label,
  items,
  pressed,
  onToggle,
  vertical = false,
}: Props<Value>) {
  return (
    <div
      role="group"
      aria-label={label}
      className={vertical ? `${styles.group} ${styles.vertical}` : styles.group}
    >
      {items.map((item) => (
        <Toggle
          key={item.value}
          className={
            item.hint === undefined ? styles.toggle : `${styles.toggle} ${styles.withHint}`
          }
          pressed={pressed.includes(item.value)}
          disabled={item.disabled}
          onPressedChange={() => onToggle(item.value)}
        >
          {item.hint === undefined ? (
            item.label
          ) : (
            <>
              <span>{item.label}</span>
              <span className={styles.hint} data-hint>
                {item.hint}
              </span>
            </>
          )}
        </Toggle>
      ))}
    </div>
  );
}
