import { useTranslation } from "react-i18next";
import { Link, useLocation } from "react-router";
import type { components } from "@shared/api/schema";
import { Collapsible } from "@shared/ui/Collapsible";
import styles from "./OfferDetail.module.css";
import { useFormat } from "./useFormat";

type Offer = components["schemas"]["OfferListItem"];

// Every listing of the offer's flat by its seller, the first one first: posted twice, or listed again after it was taken
// off. Shown only when the flat has more than this one; the statistics count it once.
export function FlatListings({ offer }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const location = useLocation();
  const listings = offer.listings ?? [];
  if (listings.length === 0) {
    return null;
  }

  const first = listings[0];
  return (
    <Collapsible
      title={t("listings.title")}
      hint={t("listings.since", { date: format.date(first.externalCreatedAt ?? first.createdAt) })}
      defaultOpen
      flush
    >
      <p className={styles.notice}>{t("listings.note")}</p>
      <div className={styles.changesScroll}>
        <table className={styles.changes}>
          <thead>
            <tr>
              <th>{t("listings.column.listing")}</th>
              <th>{t("listings.column.addedOnPortal")}</th>
              <th>{t("listings.column.removed")}</th>
              <th className={styles.number}>{t("listings.column.price")}</th>
              <th>{t("listings.column.reason")}</th>
            </tr>
          </thead>
          <tbody>
            {listings.map((listing) => (
              <tr key={listing.id}>
                <td>
                  {listing.id === offer.id ? (
                    t("listings.current")
                  ) : (
                    // The other listing's card goes back to the same list view as this one.
                    <Link to={`../${listing.id}`} relative="path" state={location.state as unknown}>
                      {t("listings.open", { date: format.shortDate(listing.createdAt) })}
                    </Link>
                  )}
                </td>
                <td>
                  {listing.externalCreatedAt ? format.shortDate(listing.externalCreatedAt) : "—"}
                </td>
                <td className={listing.removedAt ? styles.muted : undefined}>
                  {listing.removedAt ? format.shortDate(listing.removedAt) : t("listings.listed")}
                </td>
                <td className={styles.number}>
                  {listing.price != null && listing.priceCurrency
                    ? format.money(listing.price, listing.priceCurrency)
                    : "—"}
                </td>
                <td className={styles.muted}>
                  {listing.reason ? t(`listings.reason.${listing.reason}`) : t("listings.first")}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Collapsible>
  );
}
