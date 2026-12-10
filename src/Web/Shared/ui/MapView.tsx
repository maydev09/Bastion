import { lazy, Suspense } from "react";
import { useTranslation } from "react-i18next";
import { ErrorBoundary } from "./ErrorBoundary";
import type { IconName } from "./Icon";
import styles from "./MapView.module.css";
import { Spinner } from "./Spinner";

export type MapPoint = { latitude: number; longitude: number };

export type MapMarker = MapPoint & {
  key: string;
  icon: IconName;
  // Shown on hover and read by screen readers, e.g. "Gym · Calypso · 450 m".
  label: string;
  // Opens in a new tab when the marker is clicked.
  href?: string;
  // The marker's color, like a road sign: "sign" for transport and parking, "warning" for a nuisance close by.
  tone?: "sign" | "nature" | "health" | "warning";
};

export type MapViewProps = {
  center: MapPoint;
  centerLabel: string;
  // How far the real place may lie from the center; drawn as a circle when above 0.
  radiusM?: number | null;
  // The view fits all of them. Memoize center and markers: new ones draw the map again.
  markers: MapMarker[];
};

// The map library is large, so it loads only when a map is shown.
const MapCanvas = lazy(() => import("./MapCanvas"));

// A map of a place and the points around it, each with its icon.
export function MapView(props: MapViewProps) {
  const { t } = useTranslation();
  return (
    <div className={styles.map}>
      {/* A new place tries again, e.g. after the map's file failed to load once. */}
      <ErrorBoundary
        key={`${props.center.latitude},${props.center.longitude}`}
        fallback={<p className={styles.unavailable}>{t("map.unavailable")}</p>}
      >
        <Suspense fallback={<Spinner label={t("map.loading")} />}>
          <MapCanvas {...props} />
        </Suspense>
      </ErrorBoundary>
    </div>
  );
}
