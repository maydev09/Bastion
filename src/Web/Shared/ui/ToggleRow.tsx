import { Toggle } from "@base-ui/react/toggle";
import { useId, type ReactNode } from "react";
import styles from "./ToggleRow.module.css";
import { Icon, type IconName } from "./Icon";

export type RowToggle = {
  icon: IconName;
  // The accessible name, also shown on hover, e.g. "Not stated: lift".
  label: string;
  // Small text beside the icon, e.g. how many rows the choice matches; read out after the name.
  hint?: string;
  pressed: boolean;
  onChange: (pressed: boolean) => void;
  // The color of the pressed button: accent for "has", warning for "not known".
  tone: "accent" | "warning";
  // Grayed, e.g. a choice that would match nothing; it still works.
  muted?: boolean;
};

// A name with a few joined choices beside it, each a small button with an icon and its count, like the + and - next to a
// value in a log viewer. At most one is pressed; the caller decides what a click does.
export function ToggleRow({ label, toggles }: { label: ReactNode; toggles: RowToggle[] }) {
  const id = useId();
  return (
    <div className={styles.row}>
      <span className={styles.label}>{label}</span>
      {toggles.map((toggle, index) => (
        <Toggle
          key={toggle.icon}
          className={[styles.toggle, styles[toggle.tone], toggle.muted ? styles.muted : ""].join(
            " ",
          )}
          aria-label={toggle.label}
          // The name replaces the button's text for a screen reader, so the count is linked as its description.
          aria-describedby={toggle.hint ? `${id}-${index}` : undefined}
          title={toggle.label}
          pressed={toggle.pressed}
          onPressedChange={toggle.onChange}
        >
          <Icon name={toggle.icon} size={14} />
          {toggle.hint && (
            <span id={`${id}-${index}`} className={styles.hint} data-hint>
              {toggle.hint}
            </span>
          )}
        </Toggle>
      ))}
    </div>
  );
}
