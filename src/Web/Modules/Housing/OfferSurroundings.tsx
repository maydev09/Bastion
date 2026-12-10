import { useMemo } from "react";
import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import { Collapsible } from "@shared/ui/Collapsible";
import type { IconName } from "@shared/ui/Icon";
import { MapView, type MapMarker } from "@shared/ui/MapView";
import { Panel } from "@shared/ui/Panel";
import { PropertyList } from "@shared/ui/PropertyList";
import styles from "./OfferDetail.module.css";
import { useFormat } from "./useFormat";

type Offer = components["schemas"]["OfferListItem"];
type Category = components["schemas"]["PointOfInterestCategory"];

// The categories in the order the panel shows them, in the groups the maintainer chose them by.
const groups: { name: "everyday" | "leisure" | "health" | "nuisance"; categories: Category[] }[] = [
  {
    name: "everyday",
    categories: [
      "Supermarket",
      "ParcelLocker",
      "TransitStop",
      "RailStation",
      "Pharmacy",
      "Parking",
    ],
  },
  {
    name: "leisure",
    categories: ["Park", "Forest", "Gym", "SwimmingPool", "Cinema", "Bar", "Restaurant"],
  },
  { name: "health", categories: ["Clinic", "Hospital"] },
  { name: "nuisance", categories: ["IndustrialWorks"] },
];

// The same icon stands in the list and on the map.
const icons: Record<Category, IconName> = {
  Supermarket: "cart",
  ParcelLocker: "parcel",
  TransitStop: "bus",
  RailStation: "train",
  Pharmacy: "pill",
  Parking: "parking",
  Park: "tree",
  Forest: "trees",
  Gym: "dumbbell",
  SwimmingPool: "pool",
  Cinema: "cinema",
  Bar: "beer",
  Restaurant: "utensils",
  Clinic: "stethoscope",
  Hospital: "hospital",
  IndustrialWorks: "factory",
};

// Industrial works this near are marked.
const nuisanceNearM = 1000;

function isNuisance(place: { category: Category; distanceM: number }) {
  return place.category === "IndustrialWorks" && place.distanceM <= nuisanceNearM;
}

// The color of a place's marker on the map.
function findTone(place: { category: Category; distanceM: number }): MapMarker["tone"] {
  switch (place.category) {
    case "TransitStop":
    case "RailStation":
    case "Parking":
      return "sign";
    case "Park":
    case "Forest":
      return "nature";
    case "Pharmacy":
    case "Clinic":
    case "Hospital":
      return "health";
    case "IndustrialWorks":
      return isNuisance(place) ? "warning" : undefined;
    default:
      return undefined;
  }
}

// What is around the offer: the nearest shop, stop, park... of each category, from OpenStreetMap.
export function OfferSurroundings({ offer: o }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const surroundings = o.surroundings;
  const latitude = o.latitude;
  const longitude = o.longitude;
  const center = useMemo(
    () => (latitude != null && longitude != null ? { latitude, longitude } : null),
    [latitude, longitude],
  );
  const markers = useMemo<MapMarker[]>(
    () =>
      (surroundings?.nearest ?? []).map((place) => ({
        key: place.category,
        icon: icons[place.category],
        label: [
          t(`detail.surroundings.category.${place.category}`),
          place.name ?? t("detail.surroundings.unnamed"),
          format.distance(place.distanceM),
        ].join(" · "),
        href: `https://www.openstreetmap.org/${place.osmElement}`,
        latitude: place.latitude,
        longitude: place.longitude,
        tone: findTone(place),
      })),
    [surroundings, t, format],
  );
  if (center == null) {
    return null;
  }

  if (!surroundings) {
    return (
      <Panel title={t("detail.surroundings.title")} flush>
        <p className={styles.notice}>{t("detail.surroundings.notImported")}</p>
      </Panel>
    );
  }

  if (!surroundings.isMeasured) {
    return (
      <Panel title={t("detail.surroundings.title")} flush>
        <p className={styles.notice}>{t("detail.surroundings.notMeasured")}</p>
      </Panel>
    );
  }

  const nearest = new Map(surroundings.nearest.map((n) => [n.category, n]));
  return (
    <Panel title={t("detail.surroundings.title")} flush>
      <MapView
        center={center}
        centerLabel={t("detail.surroundings.offerOnMap")}
        radiusM={o.locationRadiusM}
        markers={markers}
      />
      {groups.map((group) => (
        <Collapsible
          key={group.name}
          title={t(`detail.surroundings.group.${group.name}`)}
          defaultOpen
          plain
          flush
        >
          <PropertyList
            items={group.categories.map((category) => {
              const place = nearest.get(category);
              const isNear = place != null && isNuisance(place);
              return {
                label: t(`detail.surroundings.category.${category}`),
                icon: icons[category],
                value: place ? (
                  <span className={isNear ? styles.surroundingsWarning : undefined}>
                    <span className={styles.km}>{format.distance(place.distanceM)}</span>
                    {isNear && ` · ${t("detail.surroundings.near")}`}
                    {" · "}
                    <a
                      href={`https://www.openstreetmap.org/${place.osmElement}`}
                      target="_blank"
                      rel="noreferrer"
                    >
                      {place.name ?? t("detail.surroundings.unnamed")} ↗
                    </a>
                  </span>
                ) : (
                  <span className={styles.muted}>{t("detail.surroundings.none")}</span>
                ),
              };
            })}
          />
        </Collapsible>
      ))}
      <p className={styles.hint}>
        {t("detail.surroundings.hint")}{" "}
        {o.locationRadiusM
          ? t("detail.surroundings.approximate", {
              km: format.number(Math.max(o.locationRadiusM / 1000, 0.1)),
            })
          : null}{" "}
        {surroundings.importedAt
          ? t("detail.surroundings.source", {
              date: format.shortDay(surroundings.importedAt),
            })
          : t("detail.surroundings.sourceUndated")}
      </p>
    </Panel>
  );
}
