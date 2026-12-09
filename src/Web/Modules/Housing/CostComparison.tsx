import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import styles from "./Housing.module.css";
import { findScoreBand } from "./scoreBand";
import { useFormat } from "./useFormat";

type Offer = components["schemas"]["OfferListItem"];

// The score as a number in its band's color; an approximate one (few similar offers) with "≈".
export function ScoreBadge({
  score,
  approximate,
  hint,
}: {
  score: number;
  approximate?: boolean;
  hint?: string;
}) {
  return (
    <span className={styles.score} data-band={findScoreBand(score)} title={hint}>
      {approximate && "≈ "}
      {score}
    </span>
  );
}

// The value for money in the list; the hint names the band and the expected and own monthly cost.
export function ScoreCell({ offer: o }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const comparison = o.costComparison;
  if (o.monthlyCost?.certainty === "Incomplete") {
    return <span title={t("comparison.incompleteHint")}>—</span>;
  }
  if (!comparison || o.monthlyCost == null) {
    return "—";
  }
  const currency = comparison.currency ?? "PLN";
  return (
    <ScoreBadge
      score={comparison.score}
      approximate={comparison.isApproximate}
      hint={[
        t("comparison.cellHint", {
          band: t(`comparison.band.${findScoreBand(comparison.score)}`),
          typical: format.wholeMoney(comparison.expectedTotal, currency),
          own: format.wholeMoney(o.monthlyCost.total, currency),
        }),
        comparison.isApproximate
          ? t("comparison.approximateHint", { count: comparison.comparableCount })
          : "",
      ]
        .filter(Boolean)
        .join(" ")}
    />
  );
}
