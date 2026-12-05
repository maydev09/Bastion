import { useState, type ReactNode, type RefObject } from "react";
import { useTranslation } from "react-i18next";
import { Button } from "@shared/ui/Button";
import { Checkbox } from "@shared/ui/Checkbox";
import { Collapsible } from "@shared/ui/Collapsible";
import { Icon } from "@shared/ui/Icon";
import { IconButton } from "@shared/ui/IconButton";
import { InfoTip } from "@shared/ui/InfoTip";
import { MultiSelect } from "@shared/ui/MultiSelect";
import { Spinner } from "@shared/ui/Spinner";
import { ToggleGroup } from "@shared/ui/ToggleGroup";
import { useShortcuts } from "@shared/useShortcuts";
import styles from "./OfferFilters.module.css";
import {
  answers,
  countFilters,
  noFilter,
  roomCounts,
  roomsOrMore,
  voivodeships,
  type OfferFilter,
} from "./offerView";
import { FilterSectionBody } from "./FilterSectionBody";
import { useMoreSections, type MoreSectionId } from "./filterSections";
import { FiltersHelp } from "./FiltersHelp";
import { MoreFilters } from "./MoreFilters";
import { NewOffers } from "./NewOffers";
import { DistrictFilter } from "./DistrictFilter";
import { PlaceFilter } from "./PlaceFilter";
import { usePinnedSections } from "./pinnedSections";
import { Range } from "./RangeFilter";
import { useDayAgo } from "./useDayAgo";
import { useDistricts } from "./useDistricts";
import { useFacets } from "./useFacets";
import { useFormat } from "./useFormat";
import { usePlaces } from "./usePlaces";

type Props = {
  filter: OfferFilter;
  onChange: (filter: OfferFilter) => void;
  onHide: () => void;
  // When the user last looked at the offers; null on the first visit in this browser.
  previousVisit: string | null;
  // Holds the place search, so a shortcut can put the cursor in it.
  searchRef: RefObject<HTMLDivElement | null>;
};

// The everyday sections; the others sit in "more filters" unless pinned here.
type EverydayId =
  | "new"
  | "location"
  | "price"
  | "totalCost"
  | "costDifference"
  | "pricePerM2"
  | "area"
  | "rooms"
  | "furnished";

// The quick picks of the cost against similar offers: at least this many percent cheaper.
const cheaperBy = [10, 20, 30];

type SectionId = EverydayId | MoreSectionId;

// Open until the user closes them; the other sections open while they hold a filter.
const openAtFirst: SectionId[] = ["new", "location", "price"];

// The everyday filters, and the "more filters" sections the user pinned here. Every change applies at once; the
// list and the link follow it. Sections join with AND; the choices inside a group with OR, except amenities, which
// match all or any.
export function OfferFilters({ filter, onChange, onHide, previousVisit, searchRef }: Props) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const set = (changes: Partial<OfferFilter>) => onChange({ ...filter, ...changes });
  const toggle = <T,>(values: T[], value: T, on: boolean) =>
    on ? [...values, value] : values.filter((v) => v !== value);
  const dayAgo = useDayAgo();
  const countAddedSince = previousVisit ? [dayAgo, previousVisit] : [dayAgo];
  const { facets, loading } = useFacets(filter, countAddedSince);
  // A count shows once the counts have loaded; a choice missing from them matches no offer.
  const shownCount = (counts: Record<string, number> | undefined, key: string) =>
    facets && format.number(counts?.[key] ?? 0);
  const districts = useDistricts(filter.place);
  const pickedPlaces = usePlaces(filter.place);
  const placeNames = new Map(
    filter.place.map((id, index) => [id, pickedPlaces[index]?.name ?? `#${id}`]),
  );
  // A place taken out of the filter takes its districts and neighborhoods with it.
  const isKept = (id: number, place: number[]) => {
    const district = districts.find((d) => d.id === id);
    return !district || place.includes(district.placeId);
  };
  const setPlaces = (place: number[]) =>
    set({
      place,
      district: filter.district.filter((id) => isKept(id, place)),
      neighborhood: filter.neighborhood.filter((id) => isKept(id, place)),
    });
  const voivodeshipItems = voivodeships.map((v) => ({ value: v, label: t(`voivodeship.${v}`) }));

  const { pinned, togglePinned } = usePinnedSections();
  const moreSections = useMoreSections(filter, set, facets);
  const pinnedSections = moreSections.filter((section) => pinned.includes(section.id));
  // What "more filters" holds beyond the pinned sections, on its button.
  const moreCount = moreSections
    .filter((section) => !pinned.includes(section.id))
    .reduce((sum, section) => sum + section.count, 0);
  const [moreOpen, setMoreOpen] = useState(false);
  useShortcuts({ F: () => setMoreOpen(true) }, !moreOpen);

  const counts: Record<EverydayId, number> = {
    new: filter.addedSince ? 1 : 0,
    location:
      filter.place.length +
      filter.district.length +
      filter.neighborhood.length +
      filter.voivodeship.length +
      (filter.withoutPlace ? 1 : 0),
    price: [filter.priceMin, filter.priceMax].filter((v) => v != null).length,
    totalCost: [filter.totalCostMin, filter.totalCostMax].filter((v) => v != null).length,
    costDifference: [filter.costDifferencePercentMin, filter.costDifferencePercentMax].filter(
      (v) => v != null,
    ).length,
    pricePerM2: [filter.pricePerM2Min, filter.pricePerM2Max].filter((v) => v != null).length,
    area: [filter.areaMin, filter.areaMax].filter((v) => v != null).length,
    rooms: filter.rooms.length + (filter.roomsMin != null ? 1 : 0),
    furnished: filter.furnished.length,
  };
  const [choices, setChoices] = useState(readSectionChoices);
  const [helpOpen, setHelpOpen] = useState(false);
  const section = (
    id: SectionId,
    title: string,
    count: number,
    children: ReactNode,
    options: { hint?: string; actions?: ReactNode } = {},
  ) => (
    <Collapsible
      key={id}
      plain
      title={title}
      count={count}
      countLabel={t("filters.inUse", { count })}
      hint={options.hint}
      actions={options.actions}
      open={choices[id] ?? (openAtFirst.includes(id) || count > 0)}
      onOpenChange={(isOpen) => {
        const next = { ...choices, [id]: isOpen };
        setChoices(next);
        rememberSectionChoices(next);
      }}
    >
      <div className={styles.fields}>{children}</div>
    </Collapsible>
  );
  const info = (title: string, text: string) => (
    <InfoTip label={t("filters.about", { section: title })}>{text}</InfoTip>
  );
  // Said in the header once two or more choices could be joined either way.
  const anyOf = (picked: number) => (picked >= 2 ? t("filters.anyOf") : undefined);

  return (
    <aside className={styles.panel} aria-label={t("filters.title")} data-loading={loading}>
      {/* The header and the way to the other filters stay in view while the panel scrolls. */}
      <div className={styles.top}>
        <div className={styles.header}>
          <IconButton icon="filter" label={t("filters.hide")} aria-expanded onClick={onHide} />
          <h2 className={styles.title}>{t("filters.title")}</h2>
          {loading && <Spinner compact label={t("filters.counting")} />}
          {/* How the filters join is explained on demand, not with words between the fields. */}
          <IconButton icon="info" label={t("filtersHelp.show")} onClick={() => setHelpOpen(true)} />
          <FiltersHelp open={helpOpen} onOpenChange={setHelpOpen} />
          <Button
            variant="ghost"
            size="sm"
            disabled={countFilters(filter) === 0}
            onClick={() => onChange(noFilter)}
          >
            {t("filters.clear")}
          </Button>
        </div>
        <div className={styles.moreBar}>
          <Button className={styles.moreButton} onClick={() => setMoreOpen(true)}>
            <Icon name="sliders" size={16} />
            {t("filters.more")}
            {moreCount > 0 && (
              <span className={styles.badge} title={t("filters.inUse", { count: moreCount })}>
                {moreCount}
              </span>
            )}
          </Button>
        </div>
      </div>
      <MoreFilters
        open={moreOpen}
        onOpenChange={setMoreOpen}
        filter={filter}
        onApply={onChange}
        countAddedSince={countAddedSince}
        pinned={pinned}
        onTogglePinned={togglePinned}
      />

      {/* First: a daily look at the offers starts with what is new. */}
      {section(
        "new",
        t("filters.newOffers"),
        counts.new,
        <NewOffers
          filter={filter}
          onChange={onChange}
          previousVisit={previousVisit}
          dayAgo={dayAgo}
          // Missing from a backend older than the page (e.g. right after an update): no count, no crash.
          lastDay={facets?.addedSince?.[0]}
          sinceVisit={facets?.addedSince?.[1]}
        />,
      )}

      {section(
        "location",
        t("filters.location"),
        counts.location,
        <>
          <div ref={searchRef}>
            <PlaceFilter value={filter.place} onChange={setPlaces} />
          </div>
          <DistrictFilter
            districts={districts}
            placeNames={placeNames}
            district={filter.district}
            neighborhood={filter.neighborhood}
            counts={facets?.districts}
            onChange={set}
          />
          <MultiSelect
            label={t("filters.voivodeship")}
            placeholder={t("filters.voivodeshipPlaceholder")}
            items={voivodeshipItems}
            value={voivodeshipItems.filter((item) => filter.voivodeship.includes(item.value))}
            onChange={(items) => set({ voivodeship: items.map((item) => item.value) })}
            itemToKey={(item) => item.value}
            itemToLabel={(item) => item.label}
            itemToCount={(item) => shownCount(facets?.voivodeships, item.value) ?? ""}
            emptyText={t("filters.voivodeshipNone")}
            removeLabel={(name) => t("filters.remove", { name })}
          />
          <Checkbox
            checked={filter.withoutPlace}
            onChange={(withoutPlace) => set({ withoutPlace })}
            hint={facets && format.number(facets.withoutPlace)}
          >
            {t("filters.withoutPlace")}
          </Checkbox>
        </>,
        { hint: anyOf(counts.location) },
      )}

      {section(
        "price",
        t("filters.price"),
        counts.price,
        <Range
          title={t("filters.price")}
          unit={t("units.pln")}
          min={filter.priceMin}
          max={filter.priceMax}
          onChange={(priceMin, priceMax) => set({ priceMin, priceMax })}
          histogram={facets?.price}
          show={(value) => format.wholeMoney(value, "PLN")}
        />,
      )}

      {section(
        "totalCost",
        t("filters.totalCost"),
        counts.totalCost,
        <Range
          title={t("filters.totalCost")}
          unit={t("units.pln")}
          min={filter.totalCostMin}
          max={filter.totalCostMax}
          onChange={(totalCostMin, totalCostMax) => set({ totalCostMin, totalCostMax })}
          histogram={facets?.totalCost}
          show={(value) => format.wholeMoney(value, "PLN")}
        />,
        { actions: info(t("filters.totalCost"), t("filters.totalCostHint")) },
      )}

      {section(
        "costDifference",
        t("filters.costDifference"),
        counts.costDifference,
        <>
          <ToggleGroup
            label={t("filters.cheaperBy")}
            items={cheaperBy.map((percent) => ({
              value: String(-percent),
              label: format.signedPercent(-percent),
            }))}
            pressed={
              filter.costDifferencePercentMin == null && filter.costDifferencePercentMax != null
                ? [String(filter.costDifferencePercentMax)]
                : []
            }
            onToggle={(value) =>
              set({
                costDifferencePercentMin: null,
                costDifferencePercentMax:
                  filter.costDifferencePercentMin == null &&
                  filter.costDifferencePercentMax === Number(value)
                    ? null
                    : Number(value),
              })
            }
          />
          <Range
            title={t("filters.costDifference")}
            unit="%"
            min={filter.costDifferencePercentMin}
            max={filter.costDifferencePercentMax}
            onChange={(costDifferencePercentMin, costDifferencePercentMax) =>
              set({ costDifferencePercentMin, costDifferencePercentMax })
            }
            histogram={null}
            show={format.signedPercent}
            lowest={-100}
          />
        </>,
        { actions: info(t("filters.costDifference"), t("filters.costDifferenceHint")) },
      )}

      {section(
        "pricePerM2",
        t("filters.pricePerM2"),
        counts.pricePerM2,
        <Range
          title={t("filters.pricePerM2")}
          unit={t("units.plnPerM2")}
          min={filter.pricePerM2Min}
          max={filter.pricePerM2Max}
          onChange={(pricePerM2Min, pricePerM2Max) => set({ pricePerM2Min, pricePerM2Max })}
          histogram={facets?.pricePerM2}
          show={(value) => format.perM2(value, "PLN")}
        />,
      )}

      {section(
        "area",
        t("filters.area"),
        counts.area,
        <Range
          title={t("filters.area")}
          unit={t("units.m2")}
          min={filter.areaMin}
          max={filter.areaMax}
          onChange={(areaMin, areaMax) => set({ areaMin, areaMax })}
          histogram={facets?.areaM2}
          show={format.area}
        />,
      )}

      {section(
        "rooms",
        t("filters.rooms"),
        counts.rooms,
        <ToggleGroup
          label={t("filters.rooms")}
          items={[
            ...roomCounts.map((rooms) => ({ value: String(rooms), label: String(rooms) })),
            { value: "more", label: t("filters.orMore", { count: roomsOrMore }) },
          ]}
          pressed={[
            ...filter.rooms.map(String),
            ...(filter.roomsMin === roomsOrMore ? ["more"] : []),
          ]}
          onToggle={(value) =>
            value === "more"
              ? set({ roomsMin: filter.roomsMin == null ? roomsOrMore : null })
              : set({
                  // Sorted, so the same picks always give the same link.
                  rooms: toggle(
                    filter.rooms,
                    Number(value),
                    !filter.rooms.includes(Number(value)),
                  ).sort((a, b) => a - b),
                })
          }
        />,
        { hint: anyOf(counts.rooms) },
      )}

      {section(
        "furnished",
        t("field.furnished"),
        counts.furnished,
        answers.map((answer) => (
          <Checkbox
            key={answer}
            checked={filter.furnished.includes(answer)}
            onChange={(on) => set({ furnished: toggle(filter.furnished, answer, on) })}
            hint={shownCount(facets?.furnished, answer)}
          >
            <span className={answer === "NotStated" ? styles.notStated : undefined}>
              {t(`answer.${answer}`)}
            </span>
          </Checkbox>
        )),
        { actions: info(t("field.furnished"), t("filters.furnishedHint")) },
      )}

      {/* The pinned "more filters" sections, in the dialog's order; they apply at once like the rest of the panel. */}
      {pinnedSections.map((more) =>
        section(more.id, more.title, more.count, <FilterSectionBody section={more} />, {
          actions: (
            <>
              {info(more.title, more.info)}
              <IconButton
                icon="pushPin"
                label={t("filters.unpin", { section: more.title })}
                aria-pressed
                onClick={() => togglePinned(more.id)}
              />
            </>
          ),
        }),
      )}
    </aside>
  );
}

// The sections the user opened or closed stay so for the browser; the others follow openAtFirst.
const sectionChoicesKey = "housing.filterSectionsOpen";

type SectionChoices = Partial<Record<SectionId, boolean>>;

function readSectionChoices(): SectionChoices {
  try {
    return JSON.parse(localStorage.getItem(sectionChoicesKey) ?? "{}") as SectionChoices;
  } catch {
    // Without storage (or with a broken value) the sections open as at first.
    return {};
  }
}

function rememberSectionChoices(choices: SectionChoices) {
  try {
    localStorage.setItem(sectionChoicesKey, JSON.stringify(choices));
  } catch {
    // Without storage the sections open as at first next time.
  }
}
