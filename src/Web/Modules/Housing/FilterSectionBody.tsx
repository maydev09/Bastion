import { useState } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@shared/ui/Button";
import { Checkbox } from "@shared/ui/Checkbox";
import { ExcludeToggle } from "@shared/ui/ExcludeToggle";
import { ToggleGroup } from "@shared/ui/ToggleGroup";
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
    case "choices": {
      const long = group.choices.length > longList;
      const shown =
        long && !showAll
          ? group.choices.filter((choice, index) => index < shortList || choice.checked)
          : group.choices;
      return (
        <div className={styles.group} role="group" aria-label={group.title}>
          {group.pickAll ? (
            <Checkbox
              checked={group.pickAll.checked}
              indeterminate={group.pickAll.indeterminate}
              onChange={group.pickAll.onChange}
            >
              <span className={styles.groupTitle}>{group.title}</span>
            </Checkbox>
          ) : (
            group.title && <span className={styles.groupTitle}>{group.title}</span>
          )}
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
  const { t } = useTranslation("housing");
  const format = useFormat();
  const excluded = choice.exclude?.pressed ?? false;
  // The count of what the row asks for now: offers without the amenity while it is excluded.
  const count = excluded ? choice.exclude?.count : choice.count;
  const box = (
    <Checkbox
      checked={choice.checked}
      onChange={choice.onChange}
      hint={count == null ? undefined : format.number(count)}
      muted={count === 0 && !choice.checked && !excluded}
    >
      <span className={choice.notStated ? styles.notStated : undefined}>{choice.label}</span>
      {excluded && (
        <>
          {" "}
          <span className={styles.excluded}>{t("filters.featureWithout")}</span>
        </>
      )}
      {choice.detail && (
        <>
          {" "}
          <span className={styles.population}>{choice.detail}</span>
        </>
      )}
    </Checkbox>
  );
  if (!choice.exclude) {
    return box;
  }
  return (
    <div className={styles.excludable}>
      {box}
      <ExcludeToggle
        label={t("filters.excludeFeature", { name: choice.label })}
        pressed={excluded}
        onChange={choice.exclude.onChange}
      />
    </div>
  );
}
