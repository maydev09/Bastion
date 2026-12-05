import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import styles from "./Housing.module.css";
import { useFormat } from "./useFormat";

type Offer = components["schemas"]["OfferListItem"];

// Within this many percent of the typical cost an offer counts as typical, so noise does not show as a difference.
export const typicalBandPercent = 5;

// The monthly cost against similar offers nearby in the list: "−14%" in green when cheaper, red when dearer.
export function CostDifferenceCell({ offer: o }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const comparison = o.costComparison;
  if (!comparison) {
    return "—";
  }
  const difference = comparison.differencePercent;
  const className =
    Math.abs(difference) <= typicalBandPercent
      ? undefined
      : difference < 0
        ? styles.down
        : styles.up;
  return (
    <span
      className={className}
      title={t("comparison.cellHint", {
        typical: format.wholeMoney(comparison.typicalTotal, comparison.currency ?? "PLN"),
        count: comparison.comparableCount,
      })}
    >
      {format.signedPercent(difference)}
    </span>
  );
}
