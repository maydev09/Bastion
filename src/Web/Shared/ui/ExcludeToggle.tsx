import { Toggle } from "@base-ui/react/toggle";
import styles from "./ExcludeToggle.module.css";
import { Icon } from "./Icon";

type Props = {
  // The accessible name, also shown on hover, e.g. "The page does not mention: lift".
  label: string;
  pressed: boolean;
  onChange: (pressed: boolean) => void;
};

// A small button beside a choice that turns it into its opposite, like the "-" next to a value in a log viewer:
// the box asks for rows with the value, this button for rows without it.
export function ExcludeToggle({ label, pressed, onChange }: Props) {
  return (
    <Toggle
      className={styles.toggle}
      aria-label={label}
      title={label}
      pressed={pressed}
      onPressedChange={onChange}
    >
      <Icon name="exclude" size={16} />
    </Toggle>
  );
}
