import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import {
  answers,
  buildingMaterials,
  buildingTypes,
  conditions,
  energyCertificates,
  exclusionReasons,
  placeRoles,
  rentSources,
  sellerTypes,
  townSizes,
  villageSizes,
  windowFrames,
  type DetailField,
  type OfferFilter,
} from "./offerView";
import { useFeatureGroups } from "./useFeatures";
import { useFormat } from "./useFormat";
import { usePlaceSizes } from "./usePlaceSizes";

type Facets = components["schemas"]["OfferFacets"];
type Feature = components["schemas"]["Feature"];
type PlaceSize = NonNullable<components["schemas"]["PlaceSize"]>;

// The sections of "more filters", in the order of the dialog's columns: rarely used filters, each section pinnable
// to the panel.
export const moreSectionIds = [
  "place",
  "flat",
  "building",
  "features",
  "history",
  "seller",
  "data",
] as const;

export type MoreSectionId = (typeof moreSectionIds)[number];

// One box. count is undefined until the counts load; a box whose count is 0 shows grayed.
export type Choice = {
  key: string;
  label: string;
  // A second line under the label, e.g. the populations of a place size.
  detail?: string;
  // The "not stated" box of an attribute, set apart from its values.
  notStated?: boolean;
  checked: boolean;
  onChange: (checked: boolean) => void;
  count?: number;
};

// An amenity: offers that have it, or offers whose page does not state it (a page lists only what a flat has). At most
// one of the two is picked; each carries its count.
export type AmenityRow = {
  key: string;
  label: string;
  has: { picked: boolean; onChange: (picked: boolean) => void; count?: number };
  notStated: { picked: boolean; onChange: (picked: boolean) => void; count?: number };
};

export type FilterGroup =
  | {
      kind: "choices";
      title?: string;
      choices: Choice[];
    }
  // An amenity category; pickAll asks for every amenity of it, or takes them all back.
  | {
      kind: "amenities";
      title: string;
      rows: AmenityRow[];
      pickAll: { allPicked: boolean; onChange: () => void };
    }
  // One choice of a few, "any" included, e.g. an exact or an approximate pin.
  | {
      kind: "radio";
      title: string;
      options: { value: string; label: string; count?: number }[];
      value: string;
      onChange: (value: string) => void;
    }
  // An ordered scale shown whole as joined buttons, e.g. energy classes from A+ to G.
  | { kind: "scale"; title: string; choices: Choice[] }
  | {
      kind: "range";
      title: string;
      min: number | null;
      max: number | null;
      onChange: (min: number | null, max: number | null) => void;
      lowest?: number;
      year?: boolean;
      // Boxes under the fields, e.g. the attic under the floor.
      choices: Choice[];
    }
  // Whether the picked amenities must all be there or any of them.
  | {
      kind: "match";
      title: string;
      value: "All" | "Any";
      onChange: (value: "All" | "Any") => void;
    };

export type FilterSection = {
  id: MoreSectionId;
  title: string;
  // What the section filters and how, behind its (i).
  info: string;
  // How many of its filters are set.
  count: number;
  groups: FilterGroup[];
  // The given filter without this section's choices; several sections clear one after another.
  clear: (filter: OfferFilter) => OfferFilter;
};

// The sections of "more filters" for this filter; set changes it (the dialog's draft, or the list itself for a pinned
// section). The choices inside a group join with OR, the groups and sections with AND.
export function useMoreSections(
  filter: OfferFilter,
  set: (changes: Partial<OfferFilter>) => void,
  facets: Facets | undefined,
): FilterSection[] {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const featureGroups = useFeatureGroups();
  const placeSizes = usePlaceSizes();

  const toggle = <T>(values: T[], value: T, on: boolean) =>
    on ? [...values, value] : values.filter((v) => v !== value);
  const countOf = (counts: Record<string, number> | undefined, key: string) =>
    facets ? (counts?.[key] ?? 0) : undefined;

  // The values of a list filter, with "not stated" last when the attribute has it.
  const listChoices = <T extends string>(
    values: readonly T[],
    picked: T[],
    pick: (picked: T[]) => void,
    label: (value: T) => string,
    counts: Record<string, number> | undefined,
  ): Choice[] =>
    values.map((value) => ({
      key: value,
      label: label(value),
      checked: picked.includes(value),
      onChange: (on) => pick(toggle(picked, value, on)),
      count: countOf(counts, value),
    }));
  const notStatedChoice = (field: DetailField): Choice => ({
    key: `notStated-${field}`,
    label: t("filters.notStated"),
    notStated: true,
    checked: filter.notStated.includes(field),
    onChange: (on) => set({ notStated: toggle(filter.notStated, field, on) }),
    count: countOf(facets?.notStated, field),
  });
  // A yes/no filter as one choice of three: any (no filter), yes or no. "Any" counts both and the offers that are
  // neither (e.g. a pin whose radius is not known yet), as it lists them too.
  const yesNoRadio = (
    title: string,
    value: boolean | null,
    pick: (value: boolean | null) => void,
    labels: [string, string],
    counts: [number | undefined, number | undefined],
    neither: number | undefined = 0,
  ): FilterGroup => ({
    kind: "radio",
    title,
    value: value == null ? "any" : String(value),
    onChange: (picked) => pick(picked === "any" ? null : picked === "true"),
    options: [
      {
        value: "any",
        label: t("filters.any"),
        count: facets ? (counts[0] ?? 0) + (counts[1] ?? 0) + (neither ?? 0) : undefined,
      },
      { value: "true", label: labels[0], count: facets ? (counts[0] ?? 0) : undefined },
      { value: "false", label: labels[1], count: facets ? (counts[1] ?? 0) : undefined },
    ],
  });

  // "5 000–20 000": from the lower threshold up to, but not including, the upper one, as on the histograms.
  const populationOf = (size: PlaceSize) => {
    const range = placeSizes[size];
    if (!range) {
      return undefined;
    }
    const from = format.number(range.minPopulation);
    if (range.maxPopulation == null) {
      return t("filters.populationFrom", { from });
    }
    const to = format.number(range.maxPopulation);
    return range.minPopulation === 0
      ? t("filters.populationBelow", { to })
      : t("filters.populationRange", { from, to });
  };
  const sizeChoices = (sizes: PlaceSize[]) =>
    listChoices(
      sizes,
      filter.size,
      (size) => set({ size }),
      (s) => t(`place.size.${s}`),
      facets?.placeSizes,
    ).map((choice, index) => ({ ...choice, detail: populationOf(sizes[index]) }));

  const flatFields: DetailField[] = ["Condition", "WindowFrame", "EnergyCertificate"];
  const amenityRow = (feature: Feature): AmenityRow => ({
    key: feature,
    label: t(`detail.feature.${feature}`),
    // Asking for "has" takes back "not stated", and the other way round.
    has: {
      picked: filter.feature.includes(feature),
      onChange: (on) =>
        set({
          feature: toggle(filter.feature, feature, on),
          withoutFeature: filter.withoutFeature.filter((f) => f !== feature),
        }),
      count: countOf(facets?.features, feature),
    },
    notStated: {
      picked: filter.withoutFeature.includes(feature),
      onChange: (on) =>
        set({
          withoutFeature: toggle(filter.withoutFeature, feature, on),
          feature: filter.feature.filter((f) => f !== feature),
        }),
      count: countOf(facets?.withoutFeatures, feature),
    },
  });

  return [
    {
      id: "place",
      title: t("filters.placeSection"),
      info: t("filters.placeInfo"),
      count: filter.size.length + filter.role.length,
      clear: (f) => ({ ...f, size: [], role: [] }),
      groups: [
        { kind: "choices", title: t("filters.towns"), choices: sizeChoices(townSizes) },
        { kind: "choices", title: t("filters.villages"), choices: sizeChoices(villageSizes) },
        {
          kind: "choices",
          title: t("filters.role"),
          choices: listChoices(
            placeRoles,
            filter.role,
            (role) => set({ role }),
            (r) => t(`place.role.${r}`),
            facets?.placeRoles,
          ),
        },
      ],
    },
    {
      id: "flat",
      title: t("filters.flat"),
      info: t("filters.notStatedHint"),
      count:
        filter.condition.length +
        filter.windowFrame.length +
        filter.energyCertificate.length +
        filter.notStated.filter((f) => flatFields.includes(f)).length,
      clear: (f) => ({
        ...f,
        condition: [],
        windowFrame: [],
        energyCertificate: [],
        notStated: f.notStated.filter((field) => !flatFields.includes(field)),
      }),
      groups: [
        {
          kind: "choices",
          title: t("field.condition"),
          choices: [
            ...listChoices(
              conditions,
              filter.condition,
              (condition) => set({ condition }),
              (c) => t(`detail.condition.${c}`),
              facets?.conditions,
            ),
            notStatedChoice("Condition"),
          ],
        },
        {
          kind: "choices",
          title: t("field.windowFrame"),
          choices: [
            ...listChoices(
              windowFrames,
              filter.windowFrame,
              (windowFrame) => set({ windowFrame }),
              (w) => t(`detail.windowFrame.${w}`),
              facets?.windowFrames,
            ),
            notStatedChoice("WindowFrame"),
          ],
        },
        {
          kind: "scale",
          title: t("field.energyCertificate"),
          choices: listChoices(
            energyCertificates.filter((e) => e !== "Exempt"),
            filter.energyCertificate,
            (energyCertificate) => set({ energyCertificate }),
            (e) => t(`detail.energyCertificate.${e}`),
            facets?.energyCertificates,
          ),
        },
        {
          kind: "choices",
          choices: [
            ...listChoices(
              ["Exempt"] as const,
              filter.energyCertificate,
              (energyCertificate) => set({ energyCertificate }),
              (e) => t(`detail.energyCertificate.${e}`),
              facets?.energyCertificates,
            ),
            notStatedChoice("EnergyCertificate"),
          ],
        },
      ],
    },
    {
      id: "building",
      title: t("filters.building"),
      info: `${t("filters.floorHint")} ${t("filters.notStatedHint")}`,
      count:
        filter.buildingType.length +
        filter.buildingMaterial.length +
        filter.notStated.filter((f) => !flatFields.includes(f)).length +
        [filter.buildYearMin, filter.buildYearMax, filter.floorMin, filter.floorMax].filter(
          (v) => v != null,
        ).length +
        (filter.attic ? 1 : 0),
      clear: (f) => ({
        ...f,
        buildingType: [],
        buildingMaterial: [],
        notStated: f.notStated.filter((field) => flatFields.includes(field)),
        buildYearMin: null,
        buildYearMax: null,
        floorMin: null,
        floorMax: null,
        attic: false,
      }),
      groups: [
        {
          kind: "choices",
          title: t("field.buildingType"),
          choices: [
            ...listChoices(
              buildingTypes,
              filter.buildingType,
              (buildingType) => set({ buildingType }),
              (b) => t(`detail.buildingType.${b}`),
              facets?.buildingTypes,
            ),
            notStatedChoice("BuildingType"),
          ],
        },
        {
          kind: "choices",
          title: t("field.buildingMaterial"),
          choices: [
            ...listChoices(
              buildingMaterials,
              filter.buildingMaterial,
              (buildingMaterial) => set({ buildingMaterial }),
              (m) => t(`detail.buildingMaterial.${m}`),
              facets?.buildingMaterials,
            ),
            notStatedChoice("BuildingMaterial"),
          ],
        },
        {
          kind: "range",
          title: t("field.buildYear"),
          min: filter.buildYearMin,
          max: filter.buildYearMax,
          onChange: (buildYearMin, buildYearMax) => set({ buildYearMin, buildYearMax }),
          year: true,
          choices: [],
        },
        {
          kind: "range",
          title: t("field.floor"),
          min: filter.floorMin,
          max: filter.floorMax,
          onChange: (floorMin, floorMax) => set({ floorMin, floorMax }),
          lowest: -1,
          choices: [
            {
              key: "attic",
              label: t("filters.attic"),
              checked: filter.attic,
              onChange: (attic) => set({ attic }),
              count: facets?.attic,
            },
          ],
        },
      ],
    },
    {
      id: "features",
      title: t("filters.features"),
      info: t("filters.featuresInfo"),
      count: filter.feature.length + filter.withoutFeature.length,
      clear: (f) => ({ ...f, feature: [], withoutFeature: [], featureMatch: "All" }),
      groups: [
        ...featureGroups.map((group): FilterGroup => {
          const allPicked = group.features.every((f) => filter.feature.includes(f));
          return {
            kind: "amenities",
            title: t(`featureCategory.${group.category}`),
            rows: group.features.map(amenityRow),
            pickAll: {
              allPicked,
              onChange: () =>
                set({
                  feature: allPicked
                    ? filter.feature.filter((f) => !group.features.includes(f))
                    : [
                        ...filter.feature,
                        ...group.features.filter((f) => !filter.feature.includes(f)),
                      ],
                  withoutFeature: filter.withoutFeature.filter((f) => !group.features.includes(f)),
                }),
            },
          };
        }),
        // Only once two or more amenities could be joined either way.
        ...(filter.feature.length >= 2
          ? [
              {
                kind: "match",
                title: t("filters.match"),
                value: filter.featureMatch,
                onChange: (featureMatch) => set({ featureMatch }),
              } satisfies FilterGroup,
            ]
          : []),
      ],
    },
    {
      id: "history",
      title: t("filters.history"),
      info: t("filters.priceCutHint"),
      count:
        (filter.changed != null ? 1 : 0) + (filter.priceCut ? 1 : 0) + (filter.priceRaised ? 1 : 0),
      clear: (f) => ({ ...f, changed: null, priceCut: false, priceRaised: false }),
      groups: [
        yesNoRadio(
          t("filters.changed"),
          filter.changed,
          (changed) => set({ changed }),
          [t("filters.changedYes"), t("filters.changedNo")],
          [facets?.changed, facets?.unchanged],
        ),
        {
          kind: "choices",
          title: t("filters.priceChange"),
          choices: [
            {
              key: "priceCut",
              label: t("filters.priceCut"),
              checked: filter.priceCut,
              onChange: (priceCut) => set({ priceCut }),
              count: facets?.priceCut,
            },
            {
              key: "priceRaised",
              label: t("filters.priceRaised"),
              checked: filter.priceRaised,
              onChange: (priceRaised) => set({ priceRaised }),
              count: facets?.priceRaised,
            },
          ],
        },
      ],
    },
    {
      id: "seller",
      title: t("filters.seller"),
      info: t("filters.sellerInfo"),
      count: filter.sellerType.length + filter.rentToStudents.length,
      clear: (f) => ({ ...f, sellerType: [], rentToStudents: [] }),
      groups: [
        {
          kind: "choices",
          title: t("filters.sellerType"),
          choices: listChoices(
            sellerTypes,
            filter.sellerType,
            (sellerType) => set({ sellerType }),
            (s) => t(`detail.sellerType.${s}`),
            facets?.sellerTypes,
          ),
        },
        {
          kind: "choices",
          title: t("field.rentToStudents"),
          choices: listChoices(
            answers,
            filter.rentToStudents,
            (rentToStudents) => set({ rentToStudents }),
            (a) => t(`answer.${a}`),
            facets?.rentToStudents,
          ).map((choice) => ({ ...choice, notStated: choice.key === "NotStated" })),
        },
      ],
    },
    {
      id: "data",
      title: t("filters.data"),
      info: `${t("filters.detailsHint")} ${t("filters.excludedHint")}`,
      count:
        (filter.detailsFetched != null ? 1 : 0) +
        (filter.exactLocation != null ? 1 : 0) +
        filter.rentSource.length +
        (filter.countedInStatistics ? 1 : 0) +
        filter.exclusionReason.length,
      clear: (f) => ({
        ...f,
        detailsFetched: null,
        exactLocation: null,
        rentSource: [],
        countedInStatistics: false,
        exclusionReason: [],
      }),
      groups: [
        yesNoRadio(
          t("filters.detailsFetched"),
          filter.detailsFetched,
          (detailsFetched) => set({ detailsFetched }),
          [t("filters.detailsYes"), t("filters.detailsNo")],
          [facets?.detailsFetched, facets?.withoutDetails],
        ),
        yesNoRadio(
          t("detail.point"),
          filter.exactLocation,
          (exactLocation) => set({ exactLocation }),
          [t("filters.locationExact"), t("filters.locationApproximate")],
          [facets?.exactLocation, facets?.approximateLocation],
          facets?.unknownLocation,
        ),
        {
          kind: "choices",
          title: t("filters.rentSourceTitle"),
          choices: listChoices(
            rentSources,
            filter.rentSource,
            (rentSource) => set({ rentSource }),
            (r) => t(`filters.rentSource.${r}`),
            facets?.rentSources,
          ),
        },
        {
          kind: "choices",
          title: t("filters.statistics"),
          choices: [
            {
              key: "counted",
              label: t("filters.counted"),
              checked: filter.countedInStatistics,
              onChange: (countedInStatistics) => set({ countedInStatistics }),
              count: facets?.countedInStatistics,
            },
            ...listChoices(
              exclusionReasons,
              filter.exclusionReason,
              (exclusionReason) => set({ exclusionReason }),
              (r) => t("filters.excludedFor", { reason: t(`exclusion.reason.${r}`) }),
              facets?.exclusionReasons,
            ),
          ],
        },
      ],
    },
  ];
}

// The sections and boxes whose name holds the searched text, ignoring case and Polish letters ("winda", "cegla");
// a section or group whose own title matches keeps all its boxes.
export function searchSections(sections: FilterSection[], query: string): FilterSection[] {
  const wanted = simplify(query.trim());
  if (!wanted) {
    return sections;
  }
  const matches = (text: string | undefined) => text != null && simplify(text).includes(wanted);
  return sections
    .map((section) => {
      if (matches(section.title)) {
        return section;
      }
      const groups = section.groups
        .map((group): FilterGroup | null => {
          if (matches(group.title)) {
            return group;
          }
          if (group.kind === "match") {
            return null;
          }
          // A radio group stays whole: its "any" choice is what takes a pick back.
          if (group.kind === "radio") {
            return group.options.some((o) => matches(o.label)) ? group : null;
          }
          if (group.kind === "amenities") {
            const rows = group.rows.filter((row) => matches(row.label));
            return rows.length > 0 ? { ...group, rows } : null;
          }
          const choices = group.choices.filter((c) => matches(c.label) || matches(c.detail));
          return choices.length > 0 ? { ...group, choices } : null;
        })
        .filter((group) => group !== null);
      return groups.length > 0 ? { ...section, groups } : null;
    })
    .filter((section) => section !== null);
}

function simplify(text: string) {
  // "ł" has no decomposed form, so it is mapped by hand.
  return text
    .toLowerCase()
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .replaceAll("ł", "l");
}
