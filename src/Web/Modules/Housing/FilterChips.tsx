import { useTranslation } from "react-i18next";
import { Button } from "@shared/ui/Button";
import { Tag } from "@shared/ui/Tag";
import styles from "./Housing.module.css";
import { noFilter, type DetailField, type OfferFilter } from "./offerView";
import { useDistricts } from "./useDistricts";
import { usePlaces } from "./usePlaces";
import { useFormat } from "./useFormat";

type Props = {
  filter: OfferFilter;
  onChange: (filter: OfferFilter) => void;
};

type Chip = { key: string; label: string; remove: Partial<OfferFilter> };

// The filters in use above the list, each removable on its own, so they stay in view with the panel hidden.
export function FilterChips({ filter, onChange }: Props) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const places = usePlaces(filter.place);
  const districts = useDistricts(filter.place);
  const districtOf = (id: number) => districts.find((d) => d.id === id);

  const range = (
    what: string,
    min: number | null,
    max: number | null,
    show: (n: number) => string,
  ) =>
    min != null && max != null
      ? t("filters.chipRange", { what, from: show(min), to: show(max) })
      : min != null
        ? t("filters.chipFrom", { what, value: show(min) })
        : t("filters.chipTo", { what, value: show(max ?? 0) });
  // The price bounds of the filter are in PLN.
  const money = (value: number) => format.wholeMoney(value, "PLN");

  const chips: Chip[] = [
    ...filter.place.map((id, index) => ({
      key: `place-${id}`,
      // A place still loading shows as an ellipsis.
      label: places[index]?.name ?? "…",
      // A place takes its districts and neighborhoods with it.
      remove: {
        place: filter.place.filter((p) => p !== id),
        district: filter.district.filter((d) => districtOf(d)?.placeId !== id),
        neighborhood: filter.neighborhood.filter((e) => districtOf(e)?.placeId !== id),
      },
    })),
    ...filter.district.map((id) => ({
      key: `district-${id}`,
      label: districtOf(id)?.name ?? "…",
      // A district takes its neighborhoods with it.
      remove: {
        district: filter.district.filter((d) => d !== id),
        neighborhood: filter.neighborhood.filter((e) => districtOf(e)?.parentId !== id),
      },
    })),
    ...filter.neighborhood.map((id) => ({
      key: `neighborhood-${id}`,
      label: districtOf(id)?.name ?? "…",
      remove: { neighborhood: filter.neighborhood.filter((e) => e !== id) },
    })),
    ...(filter.withoutPlace
      ? [{ key: "withoutPlace", label: t("filters.withoutPlace"), remove: { withoutPlace: false } }]
      : []),
    ...filter.voivodeship.map((v) => ({
      key: `voivodeship-${v}`,
      label: t(`voivodeship.${v}`),
      remove: { voivodeship: filter.voivodeship.filter((x) => x !== v) },
    })),
    ...filter.size.map((size) => ({
      key: `size-${size}`,
      label: t(`place.size.${size}`),
      remove: { size: filter.size.filter((s) => s !== size) },
    })),
    ...filter.role.map((role) => ({
      key: `role-${role}`,
      label: t(`place.role.${role}`),
      remove: { role: filter.role.filter((r) => r !== role) },
    })),
  ];
  if (filter.priceMin != null || filter.priceMax != null) {
    chips.push({
      key: "price",
      label: range(t("filters.price"), filter.priceMin, filter.priceMax, money),
      remove: { priceMin: null, priceMax: null },
    });
  }
  if (filter.totalCostMin != null || filter.totalCostMax != null) {
    chips.push({
      key: "totalCost",
      label: range(t("filters.totalCost"), filter.totalCostMin, filter.totalCostMax, money),
      remove: { totalCostMin: null, totalCostMax: null },
    });
  }
  if (filter.costDifferencePercentMin != null || filter.costDifferencePercentMax != null) {
    chips.push({
      key: "costDifference",
      label: range(
        t("filters.costDifference"),
        filter.costDifferencePercentMin,
        filter.costDifferencePercentMax,
        format.signedPercent,
      ),
      remove: { costDifferencePercentMin: null, costDifferencePercentMax: null },
    });
  }
  if (filter.comparableTo != null) {
    chips.push({
      key: "comparableTo",
      label: t("filters.comparableTo", { id: filter.comparableTo }),
      remove: { comparableTo: null },
    });
  }
  if (filter.pricePerM2Min != null || filter.pricePerM2Max != null) {
    chips.push({
      key: "pricePerM2",
      label: range(t("filters.pricePerM2"), filter.pricePerM2Min, filter.pricePerM2Max, (value) =>
        format.perM2(value, "PLN"),
      ),
      remove: { pricePerM2Min: null, pricePerM2Max: null },
    });
  }
  if (filter.areaMin != null || filter.areaMax != null) {
    chips.push({
      key: "area",
      label: range(t("filters.area"), filter.areaMin, filter.areaMax, format.area),
      remove: { areaMin: null, areaMax: null },
    });
  }
  if (filter.rooms.length > 0 || filter.roomsMin != null) {
    const picked = [...filter.rooms].sort((a, b) => a - b).map(String);
    if (filter.roomsMin != null) {
      picked.push(t("filters.orMore", { count: filter.roomsMin }));
    }
    chips.push({
      key: "rooms",
      label: t("filters.chipValue", { what: t("filters.rooms"), value: picked.join(", ") }),
      remove: { rooms: [], roomsMin: null },
    });
  }
  // "Stan: do remontu"; the attribute's name tells the values of different lists apart.
  const value = (what: string, shown: string) => t("filters.chipValue", { what, value: shown });
  chips.push(
    ...filter.buildingType.map((type) => ({
      key: `buildingType-${type}`,
      label: value(t("field.buildingType"), t(`detail.buildingType.${type}`)),
      remove: { buildingType: filter.buildingType.filter((b) => b !== type) },
    })),
    ...filter.buildingMaterial.map((material) => ({
      key: `buildingMaterial-${material}`,
      label: value(t("field.buildingMaterial"), t(`detail.buildingMaterial.${material}`)),
      remove: { buildingMaterial: filter.buildingMaterial.filter((m) => m !== material) },
    })),
    ...filter.condition.map((condition) => ({
      key: `condition-${condition}`,
      label: value(t("field.condition"), t(`detail.condition.${condition}`)),
      remove: { condition: filter.condition.filter((c) => c !== condition) },
    })),
    ...filter.windowFrame.map((frame) => ({
      key: `windowFrame-${frame}`,
      label: value(t("field.windowFrame"), t(`detail.windowFrame.${frame}`)),
      remove: { windowFrame: filter.windowFrame.filter((w) => w !== frame) },
    })),
    ...filter.energyCertificate.map((certificate) => ({
      key: `energyCertificate-${certificate}`,
      label: value(t("field.energyCertificate"), t(`detail.energyCertificate.${certificate}`)),
      remove: { energyCertificate: filter.energyCertificate.filter((e) => e !== certificate) },
    })),
    ...filter.notStated.map((field) => ({
      key: `notStated-${field}`,
      label: value(t(fieldNames[field]), t("filters.notStated")),
      remove: { notStated: filter.notStated.filter((f) => f !== field) },
    })),
    ...filter.sellerType.map((seller) => ({
      key: `sellerType-${seller}`,
      label: t(`detail.sellerType.${seller}`),
      remove: { sellerType: filter.sellerType.filter((s) => s !== seller) },
    })),
  );
  chips.push(
    ...filter.furnished.map((answer) => ({
      key: `furnished-${answer}`,
      label: value(t("field.furnished"), t(`answer.${answer}`)),
      remove: { furnished: filter.furnished.filter((a) => a !== answer) },
    })),
    ...filter.rentToStudents.map((answer) => ({
      key: `rentToStudents-${answer}`,
      label: value(t("field.rentToStudents"), t(`answer.${answer}`)),
      remove: { rentToStudents: filter.rentToStudents.filter((a) => a !== answer) },
    })),
  );
  if (filter.buildYearMin != null || filter.buildYearMax != null) {
    chips.push({
      key: "buildYear",
      label: range(t("field.buildYear"), filter.buildYearMin, filter.buildYearMax, String),
      remove: { buildYearMin: null, buildYearMax: null },
    });
  }
  if (filter.floorMin != null || filter.floorMax != null) {
    chips.push({
      key: "floor",
      label: range(t("field.floor"), filter.floorMin, filter.floorMax, String),
      remove: { floorMin: null, floorMax: null },
    });
  }
  if (filter.attic) {
    chips.push({ key: "attic", label: t("filters.attic"), remove: { attic: false } });
  }
  chips.push(
    ...filter.feature.map((feature) => ({
      key: `feature-${feature}`,
      label: t(`detail.feature.${feature}`),
      remove: { feature: filter.feature.filter((f) => f !== feature) },
    })),
    ...filter.withoutFeature.map((feature) => ({
      key: `withoutFeature-${feature}`,
      label: t("filters.chipWithout", { name: t(`detail.feature.${feature}`) }),
      remove: { withoutFeature: filter.withoutFeature.filter((f) => f !== feature) },
    })),
  );
  if (filter.addedSince) {
    chips.push({
      key: "addedSince",
      label: t("filters.chipValue", {
        what: t("filters.addedSince"),
        value: format.date(filter.addedSince),
      }),
      remove: { addedSince: null },
    });
  }
  if (filter.changed != null) {
    chips.push({
      key: "changed",
      label: t(filter.changed ? "filters.changedYes" : "filters.changedNo"),
      remove: { changed: null },
    });
  }
  if (filter.priceCut) {
    chips.push({ key: "priceCut", label: t("filters.priceCut"), remove: { priceCut: false } });
  }
  if (filter.priceRaised) {
    chips.push({
      key: "priceRaised",
      label: t("filters.priceRaised"),
      remove: { priceRaised: false },
    });
  }
  if (filter.detailsFetched != null) {
    chips.push({
      key: "detailsFetched",
      label: t(filter.detailsFetched ? "filters.detailsYes" : "filters.detailsNo"),
      remove: { detailsFetched: null },
    });
  }
  if (filter.exactLocation != null) {
    chips.push({
      key: "exactLocation",
      label: t(filter.exactLocation ? "filters.locationExact" : "filters.locationApproximate"),
      remove: { exactLocation: null },
    });
  }
  chips.push(
    ...filter.rentSource.map((source) => ({
      key: `rentSource-${source}`,
      label: value(t("filters.rentSourceTitle"), t(`filters.rentSource.${source}`)),
      remove: { rentSource: filter.rentSource.filter((r) => r !== source) },
    })),
  );
  if (filter.countedInStatistics) {
    chips.push({
      key: "countedInStatistics",
      label: t("filters.counted"),
      remove: { countedInStatistics: false },
    });
  }
  chips.push(
    ...filter.exclusionReason.map((reason) => ({
      key: `exclusionReason-${reason}`,
      label: t("filters.excludedFor", { reason: t(`exclusion.reason.${reason}`) }),
      remove: { exclusionReason: filter.exclusionReason.filter((r) => r !== reason) },
    })),
  );

  if (chips.length === 0) {
    return null;
  }
  return (
    <div className={styles.chips} role="group" aria-label={t("filters.inUseList")}>
      {chips.map((chip) => (
        <Tag
          key={chip.key}
          onRemove={() => onChange({ ...filter, ...chip.remove })}
          removeLabel={t("filters.remove", { name: chip.label })}
        >
          {chip.label}
        </Tag>
      ))}
      {chips.length >= 2 && (
        <Button variant="ghost" size="sm" onClick={() => onChange(noFilter)}>
          {t("filters.clear")}
        </Button>
      )}
    </div>
  );
}

// The name of each attribute a list filter can also match as "not stated".
const fieldNames = {
  BuildingType: "field.buildingType",
  Condition: "field.condition",
  WindowFrame: "field.windowFrame",
  BuildingMaterial: "field.buildingMaterial",
  EnergyCertificate: "field.energyCertificate",
} as const satisfies Record<DetailField, string>;
