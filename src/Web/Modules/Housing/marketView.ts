import type { components } from "@shared/api/schema";
import { pageSizes, readFilter, toFilterQuery, writeFilter, type OfferFilter } from "./offerView";

type MarketGroupBy = components["schemas"]["MarketGroupBy"];
type MarketSort = components["schemas"]["MarketSort"];

// Where the offers are, and what the flats are like; the market page shows the two sets apart.
export const placeGroupBys: MarketGroupBy[] = ["Place", "District", "PlaceSize", "Voivodeship"];
export const flatGroupBys: MarketGroupBy[] = [
  "Rooms",
  "BuildingType",
  "BuildYear",
  "Floor",
  "Furnished",
];
const groupBys = [...placeGroupBys, ...flatGroupBys];
export const marketSorts: MarketSort[] = [
  "Offers",
  "Name",
  "Price",
  "PricePerM2",
  "Rent",
  "TotalCost",
  "AreaM2",
];
const defaultPageSize = 50;

// The market view shares the filter keys with the offer list, so switching between them keeps the filter.
// The other keys are the API's query parameters of GET /api/housing/market/groups.
export type MarketView = {
  groupBy: MarketGroupBy;
  page: number;
  pageSize: number;
  sort: MarketSort;
  direction: "Ascending" | "Descending";
  filter: OfferFilter;
};

export function readMarketView(params: URLSearchParams): MarketView {
  const page = Number.parseInt(params.get("page") ?? "", 10);
  const pageSize = Number.parseInt(params.get("pageSize") ?? "", 10);
  return {
    groupBy: groupBys.find((g) => g === params.get("groupBy")) ?? "Place",
    page: page >= 1 ? page : 1,
    pageSize: pageSizes.includes(pageSize) ? pageSize : defaultPageSize,
    sort: marketSorts.find((s) => s === params.get("sort")) ?? "Offers",
    direction: params.get("direction") === "Ascending" ? "Ascending" : "Descending",
    filter: readFilter(params),
  };
}

// Default values stay out of the URL.
export function writeMarketView(view: MarketView): URLSearchParams {
  const params = writeFilter(view.filter);
  if (view.groupBy !== "Place") {
    params.set("groupBy", view.groupBy);
  }
  if (view.page > 1) {
    params.set("page", String(view.page));
  }
  if (view.pageSize !== defaultPageSize) {
    params.set("pageSize", String(view.pageSize));
  }
  if (view.sort !== "Offers") {
    params.set("sort", view.sort);
  }
  if (view.direction !== "Descending") {
    params.set("direction", view.direction);
  }
  return params;
}

// The query of GET /api/housing/market/groups.
export function toMarketQuery(view: MarketView) {
  return {
    groupBy: view.groupBy,
    page: view.page,
    pageSize: view.pageSize,
    sort: view.sort,
    direction: view.direction,
    ...toFilterQuery(view.filter),
  };
}
