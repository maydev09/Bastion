import { Popover } from "@base-ui/react/popover";
import type { ReactNode } from "react";
import styles from "./InfoTip.module.css";
import { Icon } from "./Icon";

type Props = {
  // The accessible name of the button, e.g. "About: Building".
  label: string;
  children: ReactNode;
};

// An (i) button that opens a short explanation beside it, so the explanation takes no room until asked for.
export function InfoTip({ label, children }: Props) {
  return (
    <Popover.Root>
      <Popover.Trigger className={styles.trigger} aria-label={label} title={label}>
        <Icon name="info" size={16} />
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Positioner className={styles.positioner} sideOffset={6}>
          <Popover.Popup className={styles.popup}>{children}</Popover.Popup>
        </Popover.Positioner>
      </Popover.Portal>
    </Popover.Root>
  );
}
