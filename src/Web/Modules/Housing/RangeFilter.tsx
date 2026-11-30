import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import { Histogram as HistogramChart } from "@shared/ui/Histogram";
import { NumberInput } from "@shared/ui/NumberInput";
import styles from "./OfferFilters.module.css";

type Histogram = components["schemas"]["Histogram"];

// A year without a thousands separator: 1990, not 1,990.
const yearFormat: Intl.NumberFormatOptions = { useGrouping: false };

// A from–to filter, with the spread of the value above it when there is one.
type RangeProps = {
  title: string;
  unit: string;
  min: number | null;
  max: number | null;
  onChange: (min: number | null, max: number | null) => void;
  // The spread of the value under the other filters; the chosen range is marked on it.
  histogram: Histogram | null | undefined;
  show: (value: number) => string;
  // For whole numbers (build year, floor): the lowest value the fields take and step 1.
  lowest?: number;
  step?: number;
  // A year: shown without a thousands separator.
  year?: boolean;
};

export function Range({
  title,
  unit,
  min,
  max,
  onChange,
  histogram,
  show,
  lowest,
  step,
  year = false,
}: RangeProps) {
  const { t } = useTranslation("housing");
  const edge = (index: number) => histogram!.from + index * histogram!.width;
  // A click picks the bar's range. With one bar picked, a click on another bar stretches the range
  // to it, and a click on the same bar clears the range.
  const pickBar = (index: number) => {
    const picked = histogram!.counts.findIndex((_, i) => min === edge(i) && max === edge(i + 1));
    if (picked === index) {
      onChange(null, null);
    } else if (picked >= 0) {
      onChange(edge(Math.min(picked, index)), edge(Math.max(picked, index) + 1));
    } else {
      onChange(edge(index), edge(index + 1));
    }
  };
  return (
    <>
      {histogram && (
        <HistogramChart
          label={t("filters.histogram", {
            what: title,
            from: show(edge(0)),
            to: show(edge(histogram.counts.length)),
          })}
          counts={histogram.counts}
          // A bar is picked when its range overlaps the chosen one.
          isPicked={(index) =>
            (max == null || edge(index) < max) && (min == null || edge(index + 1) > min)
          }
          // The last bar also holds the unusually high offers.
          barLabel={(index) =>
            index === histogram.counts.length - 1
              ? t("filters.barFrom", { from: show(edge(index)), count: histogram.counts[index] })
              : t("filters.bar", {
                  from: show(edge(index)),
                  to: show(edge(index + 1)),
                  count: histogram.counts[index],
                })
          }
          onPick={pickBar}
          start={show(edge(0))}
          end={show(edge(histogram.counts.length))}
        />
      )}
      <div className={styles.range}>
        <NumberInput
          label={t("filters.from", { what: title })}
          placeholder={t("filters.min")}
          unit={unit}
          value={min}
          min={lowest}
          step={step}
          format={year ? yearFormat : undefined}
          onChange={(next) => onChange(next, max)}
        />
        <span aria-hidden="true">–</span>
        <NumberInput
          label={t("filters.to", { what: title })}
          placeholder={t("filters.max")}
          unit={unit}
          value={max}
          min={lowest}
          step={step}
          format={year ? yearFormat : undefined}
          onChange={(next) => onChange(min, next)}
        />
      </div>
    </>
  );
}
