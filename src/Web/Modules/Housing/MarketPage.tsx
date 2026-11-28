import { useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useLocation, useNavigate, useSearchParams } from "react-router";
import type { components } from "@shared/api/schema";
import { Button } from "@shared/ui/Button";
import { DataTable, type DataTableColumn, type DataTableSort } from "@shared/ui/DataTable";
import { IconButton } from "@shared/ui/IconButton";
import { PageTitle } from "@shared/ui/PageTitle";
import { Pagination } from "@shared/ui/Pagination";
import { ToggleGroup } from "@shared/ui/ToggleGroup";
import { useErrorMessage } from "@shared/useErrorMessage";
import { FilterChips } from "./FilterChips";
import styles from "./Housing.module.css";
import {
  flatGroupBys,
  marketSorts,
  placeGroupBys,
  readMarketView,
  writeMarketView,
  type MarketView,
} from "./marketView";
import marketStyles from "./MarketPage.module.css";
import { MarketSummary } from "./MarketSummary";
import { OfferFilters } from "./OfferFilters";
import { countFilters, noFilter, pageSizes } from "./offerView";
import { readPreviousVisit } from "./previousVisit";
import { readShowFilters, rememberShowFilters } from "./showFilters";
import { useFormat } from "./useFormat";
import { useMarket } from "./useMarket";
import { ViewSwitch } from "./ViewSwitch";

type Group = components["schemas"]["MarketGroup"];
type Spread = components["schemas"]["Spread"];

const noGroups: Group[] = [];

// The market: the offers of the filter compared across where they are (place, district, size of place, voivodeship) or what
// the flats are like (rooms, building, build year, floor, furnished).
// The same filter as the offer list (the same URL keys); a row opens the offers of its group.
export function MarketPage() {
  const { t } = useTranslation("housing");
  const errorMessage = useErrorMessage();
  const format = useFormat();
  const navigate = useNavigate();
  const location = useLocation();
  const [params, setParams] = useSearchParams();
  const [showFilters, setShowFilters] = useState(readShowFilters);
  const [previousVisit] = useState(readPreviousVisit);
  const searchRef = useRef<HTMLDivElement>(null);
  const view = readMarketView(params);
  const filterCount = countFilters(view.filter);
  const market = useMarket(view);
  const groups = market.data?.groups.items ?? noGroups;

  const changeView = (changes: Partial<MarketView>) =>
    setParams(writeMarketView({ ...view, ...changes }));
  const showOrHideFilters = (show: boolean) => {
    setShowFilters(show);
    rememberShowFilters(show);
  };
  const openGroup = (group: Group) => {
    if (group.offersQuery != null) {
      void navigate({ pathname: "../offers", search: group.offersQuery }, { relative: "path" });
    }
  };

  const groupBy = view.groupBy;
  const columns = useMemo((): DataTableColumn<Group>[] => {
    const money = (value: number) => format.wholeMoney(value, "PLN");
    const spread = (
      id: string,
      header: string,
      value: (g: Group) => Spread | null | undefined,
      show: (n: number) => string,
    ) => ({
      id,
      header,
      align: "end" as const,
      sortable: true,
      descendingFirst: true,
      cell: (group: Group) => (
        <SpreadCell spread={value(group)} show={show} uncertain={group.uncertain} />
      ),
    });
    return [
      {
        id: "Name",
        header: t(`marketPage.groupBy.${groupBy}`),
        minWidth: 200,
        sortable: true,
        cell: (group) => <GroupName group={group} groupBy={groupBy} />,
      },
      {
        id: "Offers",
        header: t("marketPage.offers"),
        align: "end",
        sortable: true,
        descendingFirst: true,
        cell: (group) => <OffersCell group={group} />,
      },
      spread("PricePerM2", t("list.pricePerM2"), (g) => g.statistics.pricePerM2, money),
      spread("Price", t("list.price"), (g) => g.statistics.price, money),
      spread("Rent", t("list.rent"), (g) => g.statistics.rent, money),
      spread("TotalCost", t("list.totalCost"), (g) => g.statistics.totalCost, money),
      spread("AreaM2", t("list.area"), (g) => g.statistics.areaM2, format.area),
    ];
  }, [t, format, groupBy]);

  const sort: DataTableSort = { column: view.sort, descending: view.direction === "Descending" };
  const changeSort = (next: DataTableSort) =>
    changeView({
      page: 1,
      sort: marketSorts.find((s) => s === next.column) ?? "Offers",
      direction: next.descending ? "Descending" : "Ascending",
    });

  const renderGroups = () => {
    if (market.isError) {
      return (
        <p className={styles.error} role="alert">
          {errorMessage(market.error.message)}
        </p>
      );
    }

    if (market.data?.groups.totalCount === 0) {
      return (
        <div className={styles.empty}>
          <p>{t(filterCount > 0 ? "filters.noMatch" : "list.empty")}</p>
          {filterCount > 0 && (
            <Button onClick={() => changeView({ page: 1, filter: noFilter })}>
              {t("filters.clear")}
            </Button>
          )}
        </div>
      );
    }

    return (
      <>
        <DataTable
          columns={columns}
          rows={groups}
          getRowId={(group) => `${group.placeId}-${group.districtId}-${group.name}`}
          sort={sort}
          onSortChange={changeSort}
          onRowClick={openGroup}
          busy={market.isPlaceholderData}
          loading={market.isPending ? t("marketPage.loading") : undefined}
          fill
          scrollKey={location.key}
        />
        {market.data && (
          <Pagination
            page={view.page}
            pageSize={view.pageSize}
            totalCount={market.data.groups.totalCount}
            pageSizes={pageSizes}
            onPageChange={(page) => changeView({ page })}
            onPageSizeChange={(pageSize) =>
              changeView({
                pageSize,
                page: Math.floor(((view.page - 1) * view.pageSize) / pageSize) + 1,
              })
            }
          />
        )}
      </>
    );
  };

  return (
    <section className={styles.list}>
      <PageTitle
        aside={market.data && t("marketPage.groups", { count: market.data.groups.totalCount })}
        actions={<ViewSwitch current="market" filter={view.filter} />}
      >
        {t("marketPage.title")}
      </PageTitle>
      <div className={styles.body} data-filters={showFilters ? "open" : "closed"}>
        {showFilters ? (
          <div className={styles.filters}>
            <OfferFilters
              filter={view.filter}
              onChange={(filter) => changeView({ page: 1, filter })}
              previousVisit={previousVisit}
              searchRef={searchRef}
              onHide={() => showOrHideFilters(false)}
            />
          </div>
        ) : (
          <div className={styles.filtersStrip}>
            <IconButton
              icon="filter"
              label={t("filters.show")}
              aria-expanded={false}
              onClick={() => showOrHideFilters(true)}
            />
            {filterCount > 0 && (
              <span className={styles.badge} title={t("filters.inUse", { count: filterCount })}>
                {filterCount}
              </span>
            )}
          </div>
        )}
        <div className={styles.offers}>
          <MarketSummary filter={view.filter} />
          <FilterChips
            filter={view.filter}
            onChange={(filter) => changeView({ page: 1, filter })}
          />
          <div className={marketStyles.toolbar}>
            {/* One choice in two sets: only the set that holds it shows it pressed. */}
            <div className={marketStyles.choices}>
              {[
                {
                  title: t("marketPage.placeGroups"),
                  groupBys: placeGroupBys,
                  className: marketStyles.choice,
                },
                {
                  title: t("marketPage.flatGroups"),
                  groupBys: flatGroupBys,
                  className: `${marketStyles.choice} ${marketStyles.flatChoice}`,
                },
              ].map((set) => (
                <div key={set.title} className={set.className}>
                  <span className={marketStyles.choiceTitle}>{set.title}</span>
                  <ToggleGroup
                    label={`${t("marketPage.groupByLabel")}: ${set.title}`}
                    items={set.groupBys.map((groupBy) => ({
                      value: groupBy,
                      label: t(`marketPage.groupByOption.${groupBy}`),
                    }))}
                    pressed={[view.groupBy]}
                    onToggle={(groupBy) => changeView({ groupBy, page: 1 })}
                  />
                </div>
              ))}
            </div>
            {market.data && (
              <p className={marketStyles.hint}>
                {t("marketPage.hint", { min: market.data.minGroupSize })}
              </p>
            )}
          </div>
          {renderGroups()}
        </div>
      </div>
    </section>
  );
}

// The group's name in the user's language; a group of offers without the value says what they lack.
function GroupName({ group, groupBy }: { group: Group; groupBy: MarketView["groupBy"] }) {
  const { t } = useTranslation("housing");
  const unknown = <span className={styles.muted}>{t(`marketPage.unknown.${groupBy}`)}</span>;
  const secondary = (text: string) => (
    <>
      <br />
      <small className={styles.muted}>{text}</small>
    </>
  );
  switch (groupBy) {
    case "Place":
      return group.placeName ? (
        <>
          {group.placeName}
          {group.voivodeship && secondary(t(`voivodeship.${group.voivodeship}`))}
        </>
      ) : (
        unknown
      );
    case "District":
      return (
        <>
          {group.name ?? unknown}
          {group.placeName && secondary(group.placeName)}
        </>
      );
    case "PlaceSize":
      return group.placeSize ? t(`place.size.${group.placeSize}`) : unknown;
    case "Rooms":
      return group.rooms == null
        ? unknown
        : group.moreRooms
          ? t("market.roomsOrMore", { count: group.rooms })
          : t("market.rooms", { count: group.rooms });
    case "Voivodeship":
      return group.voivodeship ? t(`voivodeship.${group.voivodeship}`) : unknown;
    case "BuildingType":
      return group.buildingType ? t(`buildingTypeName.${group.buildingType}`) : unknown;
    case "BuildYear":
      return group.name == null
        ? unknown
        : group.buildYearMin == null
          ? t("marketPage.buildYear.upTo", { max: group.buildYearMax })
          : group.buildYearMax == null
            ? t("marketPage.buildYear.from", { min: group.buildYearMin })
            : t("marketPage.buildYear.range", { min: group.buildYearMin, max: group.buildYearMax });
    case "Floor":
      return group.name == null
        ? unknown
        : group.floorMax === -1
          ? t("marketPage.floor.cellar")
          : group.floorMax === 0
            ? t("marketPage.floor.ground")
            : group.floorMax == null
              ? t("marketPage.floor.from", { min: group.floorMin })
              : t("marketPage.floor.range", { min: group.floorMin, max: group.floorMax });
    case "Furnished":
      return group.furnished ? t(`marketPage.furnished.${group.furnished}`) : unknown;
  }
}

// All the offers of the group, as its list shows them; the values leave out the excluded ones (said on hover).
function OffersCell({ group }: { group: Group }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const { count, counted } = group.statistics;
  return (
    <span
      className={group.uncertain ? marketStyles.uncertain : undefined}
      title={counted < count ? t("summary.excluded", { count: count - counted }) : undefined}
    >
      {format.number(count)}
      {group.uncertain && (
        <>
          <br />
          <small>{t("marketPage.uncertain")}</small>
        </>
      )}
    </span>
  );
}

// The median with how far it can be trusted (±) and, under it, the middle half of the offers; the middle 80% and the
// median's interval on hover. Grayed out when the group is too small to trust.
function SpreadCell({
  spread,
  show,
  uncertain,
}: {
  spread: Spread | null | undefined;
  show: (value: number) => string;
  uncertain: boolean;
}) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  if (!spread) {
    return "—";
  }
  const p10 = format.number(Math.round(spread.p10));
  const p90 = show(spread.p90);
  return (
    <span
      className={uncertain ? marketStyles.uncertain : undefined}
      title={
        spread.medianLow != null && spread.medianHigh != null
          ? t("marketPage.spreadWithMedian", {
              p10,
              p90,
              low: format.number(Math.round(spread.medianLow)),
              high: show(spread.medianHigh),
            })
          : t("marketPage.spread", { p10, p90 })
      }
    >
      {show(spread.median)}
      {spread.medianMarginPercent != null && (
        <small className={styles.muted}>
          {" "}
          {t("marketPage.margin", {
            percent: format.number(Math.round(spread.medianMarginPercent)),
          })}
        </small>
      )}
      <br />
      <small className={styles.muted}>
        {format.number(Math.round(spread.low))}–{show(spread.high)}
      </small>
    </span>
  );
}
