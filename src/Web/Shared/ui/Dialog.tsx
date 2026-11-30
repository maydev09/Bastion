import { Dialog as BaseDialog } from "@base-ui/react/dialog";
import type { ReactNode, RefObject } from "react";
import { useTranslation } from "react-i18next";
import styles from "./Dialog.module.css";
import { IconButton } from "./IconButton";

type Props = {
  title: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  children: ReactNode;
  // Wide enough for columns of content, e.g. a set of filters.
  wide?: boolean;
  // What gets the keyboard when the window opens; the first control without it.
  initialFocus?: RefObject<HTMLElement | null>;
};

// A window over the page, closed with its button, Esc or a click beside it.
export function Dialog({ title, open, onOpenChange, children, wide, initialFocus }: Props) {
  const { t } = useTranslation();
  return (
    <BaseDialog.Root open={open} onOpenChange={onOpenChange}>
      <BaseDialog.Portal>
        <BaseDialog.Backdrop className={styles.backdrop} />
        <BaseDialog.Popup
          className={wide ? `${styles.popup} ${styles.wide}` : styles.popup}
          initialFocus={initialFocus}
        >
          <div className={styles.header}>
            <BaseDialog.Title className={styles.title}>{title}</BaseDialog.Title>
            <BaseDialog.Close render={<IconButton icon="close" label={t("dialog.close")} />} />
          </div>
          <div className={styles.body}>{children}</div>
        </BaseDialog.Popup>
      </BaseDialog.Portal>
    </BaseDialog.Root>
  );
}
