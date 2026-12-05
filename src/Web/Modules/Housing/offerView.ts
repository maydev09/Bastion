import type { components } from "@shared/api/schema";

type Voivodeship = NonNullable<components["schemas"]["Voivodeship"]>;
type PlaceSize = NonNullable<components["schemas"]["PlaceSize"]>;
type PlaceRole = NonNullable<components["schemas"]["PlaceRole"]>;
type Feature = components["schemas"]["Feature"];
type OfferSort = components["schemas"]["OfferSort"];
type Answer = NonNullable<components["schemas"]["Answer"]>;
type FeatureMatch = NonNullable<components["schemas"]["FeatureMatch"]>;
type BuildingType = NonNullable<components["schemas"]["BuildingType"]>;
type Condition = NonNullable<components["schemas"]["Condition"]>;
type WindowFrame = NonNullable<components["schemas"]["OfferWindowFrame"]>;
type BuildingMaterial = NonNullable<components["schemas"]["OfferBuildingMaterial"]>;
type EnergyCertificate = NonNullable<components["schemas"]["OfferEnergyCertificate"]>;
type SellerType = NonNullable<components["schemas"]["OfferSellerType"]>;
type RentSource = NonNullable<components["schemas"]["RentSource"]>;
type ExclusionReason = NonNullable<components["schemas"]["StatisticsExclusionReason"]>;
export type DetailField = NonNullable<components["schemas"]["DetailField"]>;

export const voivodeships: Voivodeship[] = [
  "Dolnoslaskie",
  "KujawskoPomorskie",
  "Lubelskie",
  "Lubuskie",
  "Lodzkie",
  "Malopolskie",
  "Mazowieckie",
  "Opolskie",
  "Podkarpackie",
  "Podlaskie",
  "Pomorskie",
  "Slaskie",
  "Swietokrzyskie",
  "WarminskoMazurskie",
  "Wielkopolskie",
  "Zachodniopomorskie",
];
export const townSizes: PlaceSize[] = [
  "Metropolis",
  "VeryLargeCity",
  "LargeCity",
  "LargerTown",
  "MediumTown",
  "SmallTown",
  "VerySmallTown",
];
export const villageSizes: PlaceSize[] = [
  "VeryLargeVillage",
  "LargeVillage",
  "MediumVillage",
  "SmallVillage",
];
// The highest seat first, as on the offer card.
export const placeRoles: PlaceRole[] = ["VoivodeshipCapital", "CountySeat", "MunicipalitySeat"];
export const answers: Answer[] = ["Yes", "No", "NotStated"];
// The most common first, as offers have them.
export const buildingTypes: BuildingType[] = [
  "Block",
  "Apartment",
  "Tenement",
  "House",
  "Terraced",
  "Infill",
  "Loft",
  "Other",
];
export const conditions: Condition[] = ["ReadyToUse", "ToRenovate", "ToFinish"];
export const windowFrames: WindowFrame[] = ["Plastic", "Wooden", "Aluminum"];
// The most common first; "other" last.
export const buildingMaterials: BuildingMaterial[] = [
  "Brick",
  "HollowBlock",
  "LargePanel",
  "Concrete",
  "SandLimeBrick",
  "ReinforcedConcrete",
  "AeratedConcrete",
  "ExpandedClay",
  "Wood",
  "Other",
];
// From the best class to the worst, then the flats that need no certificate.
export const energyCertificates: EnergyCertificate[] = [
  "APlus",
  "A",
  "B",
  "BMinus",
  "C",
  "D",
  "E",
  "F",
  "G",
  "Exempt",
];
export const detailFields: DetailField[] = [
  "BuildingType",
  "Condition",
  "WindowFrame",
  "BuildingMaterial",
  "EnergyCertificate",
];
export const sellerTypes: SellerType[] = ["Agency", "Private", "Developer"];
// From the most exact rent to the estimated one.
export const rentSources: RentSource[] = [
  "Stated",
  "Description",
  "Included",
  "Nominal",
  "Estimated",
];
export const exclusionReasons: ExclusionReason[] = [
  "Room",
  "Parking",
  "ImplausibleArea",
  "ImplausiblePrice",
  "Auction",
  "PerPerson",
  "RentForRenovation",
  "UnusualPrice",
];
export const sorts: OfferSort[] = [
  "FirstSeen",
  "Price",
  "Rent",
  "TotalCost",
  "CostDifference",
  "PricePerM2",
  "AreaM2",
  "Rooms",
];
// The room counts picked one by one; from this one on the pick means "or more" (roomsMin).
export const roomCounts = [1, 2, 3];
export const roomsOrMore = 4;
export const pageSizes = [25, 50, 100];
const defaultPageSize = 50;

// The URL keys are the API's query parameters, so a list link reads like the request behind it.
export type OfferFilter = {
  voivodeship: Voivodeship[];
  place: number[];
  // A picked district or neighborhood narrows its place to the picked ones; a picked neighborhood narrows its district.
  district: number[];
  neighborhood: number[];
  // Offers whose location matched no place; joined with OR with the places and voivodeships.
  withoutPlace: boolean;
  size: PlaceSize[];
  // Places whose highest seat is any of them.
  role: PlaceRole[];
  feature: Feature[];
  // Offers with all the picked amenities, or with any of them.
  featureMatch: FeatureMatch;
  // Offers whose fetched detail page mentions none of these amenities.
  withoutFeature: Feature[];
  priceMin: number | null;
  priceMax: number | null;
  pricePerM2Min: number | null;
  pricePerM2Max: number | null;
  // The price plus the admin rent a month, stated or estimated.
  totalCostMin: number | null;
  totalCostMax: number | null;
  // The monthly cost against the typical one of similar offers nearby, in percent (−10: 10% cheaper).
  costDifferencePercentMin: number | null;
  costDifferencePercentMax: number | null;
  // The similar offers nearby an offer is compared with (its id).
  comparableTo: number | null;
  areaMin: number | null;
  areaMax: number | null;
  // Offers with any of the room counts, or with at least roomsMin.
  rooms: number[];
  roomsMin: number | null;
  // Any of the answers the page gives (NotStated: it says nothing).
  furnished: Answer[];
  // A detail-page attribute in notStated also matches the fetched pages that do not state it.
  buildingType: BuildingType[];
  condition: Condition[];
  windowFrame: WindowFrame[];
  buildingMaterial: BuildingMaterial[];
  energyCertificate: EnergyCertificate[];
  notStated: DetailField[];
  // Yes or No as the page says, NotStated: a fetched page that does not say; any of them.
  rentToStudents: Answer[];
  sellerType: SellerType[];
  // Bounds are inclusive; -1 is the cellar, 0 the ground floor.
  buildYearMin: number | null;
  buildYearMax: number | null;
  floorMin: number | null;
  floorMax: number | null;
  // Flats under the roof, which have no floor number.
  attic: boolean;
  // Offers Bastion first saw at or after this moment (ISO), e.g. since the last visit.
  addedSince: string | null;
  // With (true) or without (false) a recorded change.
  changed: boolean | null;
  priceCut: boolean;
  priceRaised: boolean;
  // Only the offers whose detail page was fetched (true), or only those still without it (false).
  detailsFetched: boolean | null;
  // Where the rent in the monthly cost comes from.
  rentSource: RentSource[];
  // Pinned at the flat's exact point (true) or within a radius (false).
  exactLocation: boolean | null;
  // The offers the statistics count, and those they leave out for the picked reasons, joined with OR.
  countedInStatistics: boolean;
  exclusionReason: ExclusionReason[];
  // Leaves one offer out, e.g. the offer compared with the others; never part of a list link.
  excludeOffer: number | null;
};

export type OfferView = {
  page: number;
  pageSize: number;
  sort: OfferSort;
  direction: "Ascending" | "Descending";
  filter: OfferFilter;
};

export const noFilter: OfferFilter = {
  voivodeship: [],
  place: [],
  district: [],
  neighborhood: [],
  withoutPlace: false,
  size: [],
  role: [],
  feature: [],
  featureMatch: "All",
  withoutFeature: [],
  priceMin: null,
  priceMax: null,
  pricePerM2Min: null,
  pricePerM2Max: null,
  totalCostMin: null,
  totalCostMax: null,
  costDifferencePercentMin: null,
  costDifferencePercentMax: null,
  comparableTo: null,
  areaMin: null,
  areaMax: null,
  rooms: [],
  roomsMin: null,
  furnished: [],
  buildingType: [],
  condition: [],
  windowFrame: [],
  buildingMaterial: [],
  energyCertificate: [],
  notStated: [],
  rentToStudents: [],
  sellerType: [],
  buildYearMin: null,
  buildYearMax: null,
  floorMin: null,
  floorMax: null,
  attic: false,
  addedSince: null,
  changed: null,
  priceCut: false,
  priceRaised: false,
  detailsFetched: null,
  rentSource: [],
  exactLocation: null,
  countedInStatistics: false,
  exclusionReason: [],
  excludeOffer: null,
};

const numberKeys = [
  "priceMin",
  "priceMax",
  "pricePerM2Min",
  "pricePerM2Max",
  "totalCostMin",
  "totalCostMax",
  "costDifferencePercentMin",
  "costDifferencePercentMax",
  "comparableTo",
  "areaMin",
  "areaMax",
  "roomsMin",
  "buildYearMin",
  "buildYearMax",
  "floorMin",
  "floorMax",
] as const;
// The API takes these only as whole numbers.
const wholeNumberKeys: readonly (typeof numberKeys)[number][] = [
  "comparableTo",
  "roomsMin",
  "buildYearMin",
  "buildYearMax",
  "floorMin",
  "floorMax",
];

// Unknown or broken values in a link are ignored, so an old link still opens a list.
export function readView(params: URLSearchParams): OfferView {
  const page = Number.parseInt(params.get("page") ?? "", 10);
  const pageSize = Number.parseInt(params.get("pageSize") ?? "", 10);
  return {
    page: page >= 1 ? page : 1,
    pageSize: pageSizes.includes(pageSize) ? pageSize : defaultPageSize,
    sort: sorts.find((s) => s === params.get("sort")) ?? "FirstSeen",
    direction: params.get("direction") === "Ascending" ? "Ascending" : "Descending",
    filter: readFilter(params),
  };
}

// The known values of a list key, in the display order.
function readList<T extends string>(params: URLSearchParams, key: string, known: T[]): T[] {
  const picked = params.getAll(key);
  return known.filter((value) => picked.includes(value));
}

function readBoolean(params: URLSearchParams, key: string): boolean | null {
  const value = params.get(key);
  return value === "true" ? true : value === "false" ? false : null;
}

// The amenities come from the API; one it does not know makes the list fail, so only names pass here.
function readFeatures(params: URLSearchParams, key: string): Feature[] {
  return params.getAll(key).filter((f): f is Feature => /^[A-Za-z]+$/.test(f));
}

// The filter keys of a link; the offer list and the market view share them.
export function readFilter(params: URLSearchParams): OfferFilter {
  const filter: OfferFilter = {
    ...noFilter,
    voivodeship: voivodeships.filter((v) => params.getAll("voivodeship").includes(v)),
    place: params
      .getAll("place")
      .map(Number)
      .filter((id) => Number.isInteger(id) && id > 0),
    district: params
      .getAll("district")
      .map(Number)
      .filter((id) => Number.isInteger(id) && id > 0),
    neighborhood: params
      .getAll("neighborhood")
      .map(Number)
      .filter((id) => Number.isInteger(id) && id > 0),
    withoutPlace: params.get("withoutPlace") === "true",
    size: [...townSizes, ...villageSizes].filter((s) => params.getAll("size").includes(s)),
    role: placeRoles.filter((r) => params.getAll("role").includes(r)),
    rooms: roomCounts.filter((r) => params.getAll("rooms").includes(String(r))),
    feature: readFeatures(params, "feature"),
    featureMatch: params.get("featureMatch") === "Any" ? "Any" : "All",
    withoutFeature: readFeatures(params, "withoutFeature"),
    furnished: readList(params, "furnished", answers),
    buildingType: readList(params, "buildingType", buildingTypes),
    condition: readList(params, "condition", conditions),
    windowFrame: readList(params, "windowFrame", windowFrames),
    buildingMaterial: readList(params, "buildingMaterial", buildingMaterials),
    energyCertificate: readList(params, "energyCertificate", energyCertificates),
    notStated: readList(params, "notStated", detailFields),
    rentToStudents: readList(params, "rentToStudents", answers),
    sellerType: readList(params, "sellerType", sellerTypes),
    attic: params.get("attic") === "true",
    addedSince: readMoment(params.get("addedSince")),
    changed: readBoolean(params, "changed"),
    priceCut: params.get("priceCut") === "true",
    priceRaised: params.get("priceRaised") === "true",
    detailsFetched: readBoolean(params, "detailsFetched"),
    rentSource: readList(params, "rentSource", rentSources),
    exactLocation: readBoolean(params, "exactLocation"),
    countedInStatistics: params.get("countedInStatistics") === "true",
    exclusionReason: readList(params, "exclusionReason", exclusionReasons),
  };
  for (const key of numberKeys) {
    const value = Number(params.get(key) || Number.NaN);
    const valid = wholeNumberKeys.includes(key) ? Number.isInteger(value) : Number.isFinite(value);
    filter[key] = valid ? value : null;
  }
  return filter;
}

// Default values stay out of the URL, so the plain list has a plain link.
export function writeView(view: OfferView): URLSearchParams {
  const params = writeFilter(view.filter);
  if (view.page > 1) {
    params.set("page", String(view.page));
  }
  if (view.pageSize !== defaultPageSize) {
    params.set("pageSize", String(view.pageSize));
  }
  if (view.sort !== "FirstSeen") {
    params.set("sort", view.sort);
  }
  if (view.direction !== "Descending") {
    params.set("direction", view.direction);
  }
  return params;
}

// The filter keys of a link, without the filters not in use.
export function writeFilter(filter: OfferFilter): URLSearchParams {
  const params = new URLSearchParams();
  filter.voivodeship.forEach((v) => params.append("voivodeship", v));
  filter.place.forEach((id) => params.append("place", String(id)));
  filter.district.forEach((id) => params.append("district", String(id)));
  filter.neighborhood.forEach((id) => params.append("neighborhood", String(id)));
  if (filter.withoutPlace) {
    params.set("withoutPlace", "true");
  }
  filter.size.forEach((s) => params.append("size", s));
  filter.role.forEach((r) => params.append("role", r));
  filter.rooms.forEach((r) => params.append("rooms", String(r)));
  filter.feature.forEach((f) => params.append("feature", f));
  if (filter.featureMatch !== "All") {
    params.set("featureMatch", filter.featureMatch);
  }
  filter.withoutFeature.forEach((f) => params.append("withoutFeature", f));
  filter.buildingType.forEach((b) => params.append("buildingType", b));
  filter.condition.forEach((c) => params.append("condition", c));
  filter.windowFrame.forEach((w) => params.append("windowFrame", w));
  filter.buildingMaterial.forEach((m) => params.append("buildingMaterial", m));
  filter.energyCertificate.forEach((e) => params.append("energyCertificate", e));
  filter.notStated.forEach((f) => params.append("notStated", f));
  filter.rentToStudents.forEach((a) => params.append("rentToStudents", a));
  filter.sellerType.forEach((s) => params.append("sellerType", s));
  if (filter.attic) {
    params.set("attic", "true");
  }
  for (const key of numberKeys) {
    const value = filter[key];
    if (value != null) {
      params.set(key, String(value));
    }
  }
  filter.furnished.forEach((a) => params.append("furnished", a));
  if (filter.addedSince) {
    params.set("addedSince", filter.addedSince);
  }
  if (filter.changed != null) {
    params.set("changed", String(filter.changed));
  }
  if (filter.priceCut) {
    params.set("priceCut", "true");
  }
  if (filter.priceRaised) {
    params.set("priceRaised", "true");
  }
  if (filter.detailsFetched != null) {
    params.set("detailsFetched", String(filter.detailsFetched));
  }
  filter.rentSource.forEach((r) => params.append("rentSource", r));
  if (filter.exactLocation != null) {
    params.set("exactLocation", String(filter.exactLocation));
  }
  if (filter.countedInStatistics) {
    params.set("countedInStatistics", "true");
  }
  filter.exclusionReason.forEach((r) => params.append("exclusionReason", r));
  return params;
}

// The query of GET /api/housing/offers.
export function toQuery(view: OfferView) {
  return {
    page: view.page,
    pageSize: view.pageSize,
    sort: view.sort,
    direction: view.direction,
    ...toFilterQuery(view.filter),
  };
}

// The filters of the offer list and of its counts; filters not in use are left out.
export function toFilterQuery(filter: OfferFilter) {
  const list = <T>(values: T[]) => (values.length > 0 ? values : undefined);
  return {
    voivodeship: list(filter.voivodeship),
    place: list(filter.place),
    district: list(filter.district),
    neighborhood: list(filter.neighborhood),
    withoutPlace: filter.withoutPlace || undefined,
    size: list(filter.size),
    role: list(filter.role),
    feature: list(filter.feature),
    featureMatch: filter.featureMatch === "All" ? undefined : filter.featureMatch,
    withoutFeature: list(filter.withoutFeature),
    priceMin: filter.priceMin ?? undefined,
    priceMax: filter.priceMax ?? undefined,
    pricePerM2Min: filter.pricePerM2Min ?? undefined,
    pricePerM2Max: filter.pricePerM2Max ?? undefined,
    totalCostMin: filter.totalCostMin ?? undefined,
    totalCostMax: filter.totalCostMax ?? undefined,
    costDifferencePercentMin: filter.costDifferencePercentMin ?? undefined,
    costDifferencePercentMax: filter.costDifferencePercentMax ?? undefined,
    comparableTo: filter.comparableTo ?? undefined,
    areaMin: filter.areaMin ?? undefined,
    areaMax: filter.areaMax ?? undefined,
    rooms: list(filter.rooms),
    roomsMin: filter.roomsMin ?? undefined,
    furnished: list(filter.furnished),
    buildingType: list(filter.buildingType),
    condition: list(filter.condition),
    windowFrame: list(filter.windowFrame),
    buildingMaterial: list(filter.buildingMaterial),
    energyCertificate: list(filter.energyCertificate),
    notStated: list(filter.notStated),
    rentToStudents: list(filter.rentToStudents),
    sellerType: list(filter.sellerType),
    buildYearMin: filter.buildYearMin ?? undefined,
    buildYearMax: filter.buildYearMax ?? undefined,
    floorMin: filter.floorMin ?? undefined,
    floorMax: filter.floorMax ?? undefined,
    attic: filter.attic || undefined,
    addedSince: filter.addedSince ?? undefined,
    changed: filter.changed ?? undefined,
    priceCut: filter.priceCut || undefined,
    priceRaised: filter.priceRaised || undefined,
    detailsFetched: filter.detailsFetched ?? undefined,
    rentSource: list(filter.rentSource),
    exactLocation: filter.exactLocation ?? undefined,
    countedInStatistics: filter.countedInStatistics || undefined,
    exclusionReason: list(filter.exclusionReason),
    excludeOffer: filter.excludeOffer ?? undefined,
  };
}

// Every picked value counts: two voivodeships and a top price are three filters.
export function countFilters(filter: OfferFilter): number {
  return (
    filter.voivodeship.length +
    filter.place.length +
    filter.district.length +
    filter.neighborhood.length +
    (filter.withoutPlace ? 1 : 0) +
    filter.size.length +
    filter.role.length +
    filter.rooms.length +
    filter.feature.length +
    filter.withoutFeature.length +
    filter.buildingType.length +
    filter.condition.length +
    filter.windowFrame.length +
    filter.buildingMaterial.length +
    filter.energyCertificate.length +
    filter.notStated.length +
    filter.sellerType.length +
    numberKeys.filter((key) => filter[key] != null).length +
    filter.furnished.length +
    filter.rentToStudents.length +
    (filter.attic ? 1 : 0) +
    (filter.addedSince ? 1 : 0) +
    (filter.changed != null ? 1 : 0) +
    (filter.priceCut ? 1 : 0) +
    (filter.priceRaised ? 1 : 0) +
    (filter.detailsFetched != null ? 1 : 0) +
    filter.rentSource.length +
    (filter.exactLocation != null ? 1 : 0) +
    (filter.countedInStatistics ? 1 : 0) +
    filter.exclusionReason.length
  );
}

// A moment from a link, kept as written when it is a valid date.
function readMoment(value: string | null): string | null {
  return value && !Number.isNaN(Date.parse(value)) ? value : null;
}
