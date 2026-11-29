import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import { Icon } from "@shared/ui/Icon";
import styles from "./Housing.module.css";
import { useFormat } from "./useFormat";

type Offer = components["schemas"]["OfferListItem"];

// Under the title in the list: the flat has other listings by the same seller (the list shows only its newest one), and
// since when it has been on the market. The listings themselves are on the offer card.
export function ListingsMark({ offer }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  if (offer.otherListingCount === 0) {
    return null;
  }
  return (
    <small className={styles.listings} title={t("listings.markHint")}>
      <Icon name="refresh" size={14} />
      {offer.flatListedSince
        ? t("listings.markSince", {
            count: offer.otherListingCount,
            date: format.shortDay(offer.flatListedSince),
          })
        : t("listings.mark", { count: offer.otherListingCount })}
    </small>
  );
}
