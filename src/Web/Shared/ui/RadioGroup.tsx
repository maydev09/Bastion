import { Radio } from "@base-ui/react/radio";
import { RadioGroup as BaseRadioGroup } from "@base-ui/react/radio-group";
import styles from "./RadioGroup.module.css";

type Props<Value extends string> = {
  // The accessible name of the group.
  label: string;
  // hint: muted text at the end, e.g. how many rows the choice matches; muted grays a choice that would match nothing.
  items: { value: Value; label: string; hint?: string; muted?: boolean }[];
  value: Value;
  onChange: (value: Value) => void;
};

// One choice of a few, one under the other; a choice that means "any" belongs in the items, as a picked one cannot be
// unpicked. Laid out like the checkboxes, so both read as one list.
export function RadioGroup<Value extends string>({ label, items, value, onChange }: Props<Value>) {
  return (
    <BaseRadioGroup
      className={styles.group}
      aria-label={label}
      value={value}
      onValueChange={(next) => onChange(next as Value)}
    >
      {items.map((item) => (
        <label
          key={item.value}
          className={item.muted ? `${styles.label} ${styles.muted}` : styles.label}
        >
          <Radio.Root className={styles.radio} value={item.value}>
            <Radio.Indicator className={styles.indicator} />
          </Radio.Root>
          <span>{item.label}</span>
          {item.hint && (
            <span className={styles.hint} data-hint>
              {item.hint}
            </span>
          )}
        </label>
      ))}
    </BaseRadioGroup>
  );
}
