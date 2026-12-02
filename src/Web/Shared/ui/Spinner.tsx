import styles from "./Spinner.module.css";
import { VisuallyHidden } from "./VisuallyHidden";

type Props = {
  // What loads, e.g. "counting offers…".
  label: string;
  // Only the ring, for a tight row such as a panel header: the text is for screen readers and shown on hover,
  // so the row never grows while something loads.
  compact?: boolean;
};

// A turning ring with a short text while something loads.
export function Spinner({ label, compact = false }: Props) {
  return (
    <span className={styles.spinner} role="status" title={compact ? label : undefined}>
      <span className={styles.ring} aria-hidden="true" />
      {compact ? (
        <VisuallyHidden>{label}</VisuallyHidden>
      ) : (
        <span className={styles.label}>{label}</span>
      )}
    </span>
  );
}
