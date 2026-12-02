import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@shared/ui/Button";
import { Checkbox } from "@shared/ui/Checkbox";
import { Icon } from "@shared/ui/Icon";
import { RadioGroup } from "@shared/ui/RadioGroup";
import { ToggleGroup } from "@shared/ui/ToggleGroup";
import { ToggleRow } from "@shared/ui/ToggleRow";
import styles from "./OfferFilters.module.css";
import type { Choice, FilterGroup, FilterSection } from "./filterSections";
import { Range } from "./RangeFilter";
import { useFormat } from "./useFormat";

// A long list shows this many boxes (and every ticked one) until "show all" (Baymard: up to about 10 read well).
const longList = 10;
const shortList = 8;

// The groups of one "more filters" section, in the dialog or pinned to the panel.
export function FilterSectionBody({ section }: { section: FilterSection }) {
  return (
    <div className={styles.fields}>
      {section.groups.map((group, index) => (
        <Group key={`${group.kind}-${group.title ?? index}`} group={group} />
      ))}
    </div>
  );
}

function Group({ group }: { group: FilterGroup }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const [showAll, setShowAll] = useState(false);

  switch (group.kind) {
    case "scale":
      return (
        <div className={styles.group}>
          <span className={styles.groupTitle}>{group.title}</span>
          <ToggleGroup
            label={group.title}
            items={group.choices.map((choice) => ({
              value: choice.key,
              label: choice.label,
              hint: choice.count == null ? "" : format.number(choice.count),
            }))}
            pressed={group.choices.filter((c) => c.checked).map((c) => c.key)}
            onToggle={(key) => {
              const choice = group.choices.find((c) => c.key === key);
              choice?.onChange(!choice.checked);
            }}
          />
        </div>
      );
    case "radio":
      return (
        <div className={styles.group}>
          <span className={styles.groupTitle}>{group.title}</span>
          <RadioGroup
            label={group.title}
            value={group.value}
            onChange={group.onChange}
            items={group.options.map((option) => ({
              value: option.value,
              label: option.label,
              hint: option.count == null ? undefined : format.number(option.count),
              muted: option.count === 0 && option.value !== group.value,
            }))}
          />
        </div>
      );
    case "range":
      return (
        <div className={styles.group}>
          <span className={styles.groupTitle}>{group.title}</span>
          <Range
            title={group.title}
            unit=""
            min={group.min}
            max={group.max}
            onChange={group.onChange}
            histogram={null}
            show={String}
            lowest={group.lowest}
            step={1}
            year={group.year}
          />
          {group.choices.map((choice) => (
            <ChoiceRow key={choice.key} choice={choice} />
          ))}
        </div>
      );
    case "match":
      return (
        <div className={styles.match}>
          <span>{group.title}</span>
          <ToggleGroup
            label={group.title}
            items={[
              { value: "All", label: t("filters.matchAll") },
              { value: "Any", label: t("filters.matchAny") },
            ]}
            pressed={[group.value]}
            onToggle={group.onChange}
          />
        </div>
      );
    case "amenities":
      return (
        <div className={styles.group} role="group" aria-label={group.title}>
          <div className={styles.groupHeader}>
            <span className={styles.groupTitle}>{group.title}</span>
            <Button
              variant="ghost"
              size="sm"
              aria-label={t(group.pickAll.allPicked ? "filters.pickNoneIn" : "filters.pickAllIn", {
                category: group.title,
              })}
              onClick={group.pickAll.onChange}
            >
              {!group.pickAll.allPicked && <Icon name="check" size={14} />}
              {t(group.pickAll.allPicked ? "filters.pickNone" : "filters.pickAll")}
            </Button>
          </div>
          {group.rows.map((row) => {
            const shown = (count: number | undefined) =>
              count == null ? undefined : format.number(count);
            return (
              <ToggleRow
                key={row.key}
                label={row.label}
                toggles={[
                  {
                    icon: "check",
                    label: t("filters.featureHas", { name: row.label }),
                    hint: shown(row.has.count),
                    pressed: row.has.picked,
                    onChange: row.has.onChange,
                    tone: "accent",
                    muted: row.has.count === 0,
                  },
                  {
                    icon: "question",
                    label: t("filters.excludeFeature", { name: row.label }),
                    hint: shown(row.notStated.count),
                    pressed: row.notStated.picked,
                    onChange: row.notStated.onChange,
                    tone: "warning",
                    muted: row.notStated.count === 0,
                  },
                ]}
              />
            );
          })}
        </div>
      );
    case "choices": {
      const long = group.choices.length > longList;
      const shown =
        long && !showAll
          ? group.choices.filter((choice, index) => index < shortList || choice.checked)
          : group.choices;
      return (
        <div className={styles.group} role="group" aria-label={group.title}>
          {group.title && <span className={styles.groupTitle}>{group.title}</span>}
          {shown.map((choice) => (
            <ChoiceRow key={choice.key} choice={choice} />
          ))}
          {long && (
            <Button
              variant="ghost"
              size="sm"
              className={styles.showAll}
              onClick={() => setShowAll(!showAll)}
            >
              {showAll
                ? t("filters.showFewer")
                : t("filters.showAll", { count: group.choices.length })}
            </Button>
          )}
        </div>
      );
    }
  }
}

function ChoiceRow({ choice }: { choice: Choice }) {
  const format = useFormat();
  return (
    <Checkbox
      checked={choice.checked}
      onChange={choice.onChange}
      hint={choice.count == null ? undefined : format.number(choice.count)}
      muted={choice.count === 0 && !choice.checked}
    >
      <span className={choice.notStated ? styles.notStated : undefined}>{choice.label}</span>
      {choice.detail && (
        <>
          {" "}
          <span className={styles.population}>{choice.detail}</span>
        </>
      )}
    </Checkbox>
  );
}
