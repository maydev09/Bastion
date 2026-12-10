import { useTranslation } from "react-i18next";
import type { components } from "@shared/api/schema";
import { Collapsible } from "@shared/ui/Collapsible";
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

// Industrial works this near are marked.
const nuisanceNearM = 1000;

// What is around the offer: the nearest shop, stop, park... of each category, from OpenStreetMap.
export function OfferSurroundings({ offer: o }: { offer: Offer }) {
  const { t } = useTranslation("housing");
  const format = useFormat();
  const surroundings = o.surroundings;
  if (o.latitude == null || o.longitude == null) {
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
              const isNuisance =
                category === "IndustrialWorks" && place != null && place.distanceM <= nuisanceNearM;
              return {
                label: t(`detail.surroundings.category.${category}`),
                value: place ? (
                  <span className={isNuisance ? styles.surroundingsWarning : undefined}>
                    <span className={styles.km}>{format.distance(place.distanceM)}</span>
                    {isNuisance && ` · ${t("detail.surroundings.near")}`}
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
