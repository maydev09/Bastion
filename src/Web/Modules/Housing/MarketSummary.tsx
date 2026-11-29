import { useState } from "react";
import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import { IconButton } from "@shared/ui/IconButton";
import styles from "./MarketSummary.module.css";
import { type OfferFilter } from "./offerView";
import { readSummaryDetails, rememberSummaryDetails } from "./summaryDetails";
import { useSummary } from "./useSummary";
import { useFormat } from "./useFormat";

type Spread = components["schemas"]["Spread"];

// Fewer offers than this make a typical value a guess, so it is shown as uncertain.
export const smallSample = 10;

// How many offers a value comes from is said only when more than a tenth of the offers lack it (e.g. the rent).
const mostOffers = 0.9;

// What the offers of the current filters typically cost and offer: the median, and the range
// of the middle half of them. Changing a filter shows at once how the market moves.
// Folded, it is one line of medians that leaves the room to the list, each with its ranges and notes on hover;
// unfolded, each value is a tile with them written out.
export function MarketSummary({ filter }: { filter: OfferFilter }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const summary = useSummary(filter);
  const [details, setDetails] = useState(readSummaryDetails);
  if (!summary.data || summary.data.count === 0) {
    return null;
  }

  const { count } = summary.data;
  const excluded = Object.values(summary.data.excluded).reduce((sum, n) => sum + (n ?? 0), 0);
  const { duplicates } = summary.data;
  // E.g. only the offers left out are shown: the statistics count none of them.
  if (excluded === count) {
    return <p className={styles.allExcluded}>{t("summary.allExcluded")}</p>;
  }
  const money = (value: number) => format.wholeMoney(value, "PLN");
  const whole = (value: number) => format.number(Math.round(value));
  // The low end of a range is a bare number and the high end carries the unit: "2 300–3 000 zł".
  const tiles = [
    {
      title: t("summary.price"),
      short: t("summary.short.price"),
      spread: summary.data.price,
      show: money,
      low: whole,
      // Every value leaves out the offers that are no flat for a monthly rent or have wrong numbers; the older listings
      // of a flat listed more than once are said on hover, so the note keeps to one short line.
      note:
        excluded > 0
          ? t("summary.excluded", { count: excluded })
          : duplicates > 0
            ? t("summary.duplicates", { count: duplicates })
            : undefined,
      noteHint: duplicates > 0 ? t("summary.duplicatesHint", { count: duplicates }) : undefined,
    },
    {
      title: t("summary.rent"),
      short: t("summary.short.rent"),
      spread: summary.data.rent,
      show: money,
      low: whole,
    },
    {
      title: t("summary.totalCost"),
      short: t("summary.short.totalCost"),
      spread: summary.data.totalCost,
      show: money,
      low: whole,
      // How many totals add a rent that is not the stated one.
      note: t("summary.rentSources", {
        estimated: summary.data.rentSources.Estimated ?? 0,
        description: summary.data.rentSources.Description ?? 0,
      }),
    },
    {
      title: t("summary.pricePerM2"),
      short: t("summary.short.pricePerM2"),
      spread: summary.data.pricePerM2,
      show: money,
      low: whole,
    },
    {
      title: t("summary.totalCostPerM2"),
      short: t("summary.short.totalCostPerM2"),
      spread: summary.data.totalCostPerM2,
      show: money,
      low: whole,
    },
    {
      title: t("summary.area"),
      short: t("summary.short.area"),
      spread: summary.data.areaM2,
      show: format.area,
      low: format.number,
    },
  ];

  // The lines under a value: how its offers spread, and what it leaves out.
  const describe = ({ spread, show, low, note, noteHint }: (typeof tiles)[number]) =>
    spread
      ? [
          spread.count < smallSample
            ? t("summary.few", { count: spread.count })
            : t("summary.middle", { low: low(spread.low), high: show(spread.high) }) +
              (spread.count < count * mostOffers
                ? ` · ${t("summary.from", { count: spread.count })}`
                : ""),
          spread.count >= smallSample &&
            t("summary.middle80", { low: low(spread.p10), high: show(spread.p90) }),
          note,
          noteHint,
        ].filter((line): line is string => Boolean(line))
      : [];

  const toggle = (
    <IconButton
      icon="chevronDown"
      label={details ? t("summary.hideDetails") : t("summary.showDetails")}
      aria-expanded={details}
      className={styles.toggle}
      onClick={() => {
        setDetails(!details);
        rememberSummaryDetails(!details);
      }}
    />
  );

  if (!details) {
    return (
      <div className={styles.line} data-busy={summary.isPlaceholderData}>
        <span className={styles.lead}>{t("summary.typical")}</span>
        <dl className={styles.values}>
          {tiles.map((tile) => (
            <div
              key={tile.title}
              className={styles.item}
              title={[tile.title, ...describe(tile)].join("\n")}
              data-uncertain={isUncertain(tile.spread) || undefined}
            >
              <dt>{tile.short}</dt>
              <dd>{tile.spread ? tile.show(tile.spread.median) : "—"}</dd>
            </div>
          ))}
        </dl>
        {toggle}
      </div>
    );
  }

  return (
    <div className={styles.line} data-busy={summary.isPlaceholderData}>
      <dl className={styles.summary}>
        {tiles.map((tile) => (
          <div
            key={tile.title}
            className={styles.tile}
            data-uncertain={isUncertain(tile.spread) || undefined}
          >
            <dt>{tile.title}</dt>
            <dd className={styles.value}>{tile.spread ? tile.show(tile.spread.median) : "—"}</dd>
            {describe(tile)
              .filter((line) => line !== tile.noteHint)
              .map((line) => (
                <dd
                  key={line}
                  className={styles.detail}
                  title={line === tile.note ? tile.noteHint : undefined}
                >
                  {line}
                </dd>
              ))}
          </div>
        ))}
      </dl>
      {toggle}
    </div>
  );
}

function isUncertain(spread: Spread | null | undefined) {
  return spread != null && spread.count < smallSample;
}
