import styles from "./Spinner.module.css";

// A turning ring with a short text, e.g. "counting offers…", while something loads.
export function Spinner({ label }: { label: string }) {
  return (
    <span className={styles.spinner} role="status">
      <span className={styles.ring} aria-hidden="true" />
      <span className={styles.label}>{label}</span>
    </span>
  );
}
