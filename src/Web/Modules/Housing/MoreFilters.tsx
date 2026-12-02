import { useRef, useState, type RefObject } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@shared/ui/Button";
import { Dialog } from "@shared/ui/Dialog";
import { IconButton } from "@shared/ui/IconButton";
import { InfoTip } from "@shared/ui/InfoTip";
import { SearchInput } from "@shared/ui/SearchInput";
import { Spinner } from "@shared/ui/Spinner";
import styles from "./OfferFilters.module.css";
import { FilterSectionBody } from "./FilterSectionBody";
import { searchSections, useMoreSections, type MoreSectionId } from "./filterSections";
import type { OfferFilter } from "./offerView";
import { useFacets } from "./useFacets";

type Props = {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  filter: OfferFilter;
  // Called with the whole filter once the user asks to show the offers.
  onApply: (filter: OfferFilter) => void;
  // The panel's own count moments: asked for the same, the window opens with the panel's counts instead of counting
  // everything again.
  countAddedSince: string[];
  pinned: MoreSectionId[];
  onTogglePinned: (id: MoreSectionId) => void;
};

// The rarely used filters in columns. Changes wait for "Show N offers" (their counts take a few seconds, NN/g: batch
// filtering when results come slower than a second); closing the window drops them.
export function MoreFilters(props: Props) {
  const { t } = useTranslation("housing");
  // The search gets the keyboard when the window opens, so typing a filter's name finds it at once.
  const searchRef = useRef<HTMLInputElement>(null);
  return (
    <Dialog
      wide
      title={t("filters.moreTitle")}
      open={props.open}
      onOpenChange={props.onOpenChange}
      initialFocus={searchRef}
    >
      {/* Mounted only while open, so each opening starts from the filter of the list. */}
      {props.open && <MoreFiltersBody {...props} searchRef={searchRef} />}
    </Dialog>
  );
}

function MoreFiltersBody({
  onOpenChange,
  filter,
  onApply,
  countAddedSince,
  pinned,
  onTogglePinned,
  searchRef,
}: Props & { searchRef: RefObject<HTMLInputElement | null> }) {
  const { t } = useTranslation("housing");
  const [draft, setDraft] = useState(filter);
  const [query, setQuery] = useState("");
  const { facets, loading } = useFacets(draft, countAddedSince);
  const sections = useMoreSections(draft, (changes) => setDraft({ ...draft, ...changes }), facets);
  const shown = searchSections(sections, query);
  const clearAll = () => setDraft(sections.reduce((next, section) => section.clear(next), draft));

  return (
    <div className={styles.more} data-loading={loading}>
      <div className={styles.moreTop}>
        <SearchInput
          label={t("filters.search")}
          placeholder={t("filters.searchPlaceholder")}
          value={query}
          onChange={setQuery}
          inputRef={searchRef}
        />
        <span className={styles.hint}>{t("filters.pinHint")}</span>
      </div>
      {shown.length === 0 ? (
        <p className={styles.hint}>{t("filters.searchNone", { query })}</p>
      ) : (
        <div className={styles.moreColumns}>
          {shown.map((section) => {
            const isPinned = pinned.includes(section.id);
            return (
              <section key={section.id} className={styles.moreSection} aria-label={section.title}>
                <div className={styles.moreHeader}>
                  <h3 className={styles.moreTitle}>{section.title}</h3>
                  {section.count > 0 && <span className={styles.badge}>{section.count}</span>}
                  <span className={styles.moreActions}>
                    <InfoTip label={t("filters.about", { section: section.title })}>
                      {section.info}
                    </InfoTip>
                    <IconButton
                      icon="pushPin"
                      label={t(isPinned ? "filters.unpin" : "filters.pin", {
                        section: section.title,
                      })}
                      aria-pressed={isPinned}
                      onClick={() => onTogglePinned(section.id)}
                    />
                  </span>
                </div>
                <FilterSectionBody section={section} />
              </section>
            );
          })}
        </div>
      )}
      <div className={styles.moreFooter}>
        <Button variant="ghost" onClick={clearAll}>
          {t("filters.clearMore")}
        </Button>
        {loading && <Spinner label={t("filters.counting")} />}
        <span className={styles.moreButtons}>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            {t("filters.cancel")}
          </Button>
          <Button
            variant="primary"
            onClick={() => {
              onApply(draft);
              onOpenChange(false);
            }}
          >
            {/* While new counts load, the old total would promise the wrong number. */}
            {facets && !loading
              ? t("filters.showOffers", { count: facets.total })
              : t("filters.showOffersAny")}
          </Button>
        </span>
      </div>
    </div>
  );
}
