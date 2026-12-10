import {
  FullscreenControl,
  Map as MapLibre,
  Marker,
  NavigationControl,
  setWorkerUrl,
  type GeoJSONSourceSpecification,
  type StyleSpecification,
} from "maplibre-gl";
import "maplibre-gl/dist/maplibre-gl.css";
import workerUrl from "maplibre-gl/dist/maplibre-gl-worker.mjs?url";
import { useEffect, useMemo, useRef } from "react";
import { createPortal } from "react-dom";
import { useTranslation } from "react-i18next";
import { readColorScheme, useColorScheme, type ColorScheme } from "../useColorScheme";
import { Icon } from "./Icon";
import type { MapPoint, MapViewProps } from "./MapView";
import styles from "./MapView.module.css";

// Vector tiles from OpenFreeMap: free, no key. The browser fetches them itself, so OpenFreeMap sees which
// areas are viewed; a PMTiles file on our server is the way out if that ever matters.
// Liberty shows the map's own shops, stops and the like. OpenFreeMap's dark styles have none, so the dark map is
// Fiord (navy, like the app) with Liberty's places added: all their styles share the same tiles and icons.
const styleUrls = {
  light: "https://tiles.openfreemap.org/styles/liberty",
  dark: "https://tiles.openfreemap.org/styles/fiord",
};

const metersPerDegree = 111_320;

// The view opens on the neighborhood: at least this far around the center, and the markers within neighborhoodM.
// Farther markers are on the map too, seen when zooming out; fitting them all would pile the near ones up.
const minViewM = 500;
const neighborhoodM = 1500;

// The map reads tiles in a worker; by default it looks for the worker next to its own file, which the bundle renames.
setWorkerUrl(workerUrl);

export default function MapCanvas({ center, centerLabel, radiusM, markers }: MapViewProps) {
  const { t } = useTranslation();
  const scheme = useColorScheme();
  const containerRef = useRef<HTMLDivElement>(null);
  // React draws each marker into its own element; the map places the element and moves it with the view.
  const centerElement = useMemo(() => {
    const element = document.createElement("div");
    // Above the markers, which may stand on the same spot.
    element.className = styles.top;
    return element;
  }, []);
  const markerElements = useMemo(() => markers.map(() => document.createElement("div")), [markers]);
  const mapRef = useRef<MapLibre | null>(null);
  // The theme the map's style is drawn for. A theme change swaps only the style, so the view and fullscreen stay.
  const shownSchemeRef = useRef<ColorScheme>("light");

  useEffect(() => {
    const container = containerRef.current!;
    const radius = radiusM ?? 0;
    const scheme = readColorScheme();
    shownSchemeRef.current = scheme;
    // Throws when the browser cannot draw the map (no WebGL 2); MapView then says so.
    const map = new MapLibre({
      container,
      style: styleUrls[scheme],
      bounds: findBounds(center, radius, markers),
      fitBoundsOptions: { padding: 48, maxZoom: 16 },
      // A wheel over the map scrolls the page; Ctrl + wheel zooms the map.
      cooperativeGestures: true,
      attributionControl: { compact: false },
      locale: {
        "Map.Title": t("map.title"),
        "NavigationControl.ZoomIn": t("map.zoomIn"),
        "NavigationControl.ZoomOut": t("map.zoomOut"),
        "AttributionControl.ToggleAttribution": t("map.attribution"),
        "FullscreenControl.Enter": t("map.fullscreenEnter"),
        "FullscreenControl.Exit": t("map.fullscreenExit"),
        "CooperativeGesturesHandler.WindowsHelpText": t("map.zoomHelp"),
        "CooperativeGesturesHandler.MacHelpText": t("map.zoomHelpMac"),
        "CooperativeGesturesHandler.MobileHelpText": t("map.moveHelpTouch"),
      },
    });
    mapRef.current = map;
    const abort = new AbortController();
    // Every style, the first one and each after a theme change, starts without our layers.
    map.on("style.load", () => {
      if (radius > 0) {
        // Map layers take no CSS variables; the container's text color is the accent, resolved for the theme.
        drawRadius(map, center, radius, getComputedStyle(container).color);
      }
      if (shownSchemeRef.current === "dark") {
        void addPlaces(map, abort.signal, () => shownSchemeRef.current === "dark");
      }
    });
    const fullscreen = new FullscreenControl();
    // In fullscreen there is no page to scroll, so the wheel zooms the map.
    fullscreen.on("fullscreenstart", () => map.cooperativeGestures.disable());
    fullscreen.on("fullscreenend", () => map.cooperativeGestures.enable());
    map.addControl(new NavigationControl({ showCompass: false }));
    map.addControl(fullscreen);
    new Marker({ element: centerElement }).setLngLat(toLngLat(center)).addTo(map);
    markers.forEach((marker, i) => {
      new Marker({ element: markerElements[i] }).setLngLat(toLngLat(marker)).addTo(map);
    });
    return () => {
      abort.abort();
      map.remove();
      mapRef.current = null;
    };
  }, [center, radiusM, markers, centerElement, markerElements, t]);

  useEffect(() => {
    const map = mapRef.current;
    if (map && shownSchemeRef.current !== scheme) {
      shownSchemeRef.current = scheme;
      // Not a diff: a whole new style fires style.load, which adds our layers again.
      map.setStyle(styleUrls[scheme], { diff: false });
    }
  }, [scheme]);

  return (
    <>
      <div ref={containerRef} className={styles.canvas} />
      {createPortal(
        <span className={styles.center} role="img" aria-label={centerLabel} title={centerLabel}>
          <Icon name="home" size={20} bold />
        </span>,
        centerElement,
      )}
      {markers.map((marker, i) =>
        createPortal(
          <a
            className={marker.tone ? `${styles.marker} ${styles[marker.tone]}` : styles.marker}
            href={marker.href}
            target="_blank"
            rel="noreferrer"
            aria-label={marker.label}
            title={marker.label}
          >
            <Icon name={marker.icon} size={18} bold />
          </a>,
          markerElements[i],
          marker.key,
        ),
      )}
    </>
  );
}

// Liberty's layers of places (shops, stops...), with the label colors of Fiord. Without them the map still works.
// The colors are Fiord's own, not our palette: the base map keeps the colors of its style (AGENTS.md).
async function addPlaces(map: MapLibre, signal: AbortSignal, isStillWanted: () => boolean) {
  try {
    const liberty: StyleSpecification = await (await fetch(styleUrls.light, { signal })).json();
    // The theme may have changed back while the request ran.
    if (!isStillWanted()) {
      return;
    }
    for (const layer of liberty.layers) {
      if (layer.type === "symbol" && layer.id.startsWith("poi")) {
        map.addLayer({
          ...layer,
          paint: {
            ...layer.paint,
            "text-color": "hsl(195, 37%, 73%)",
            "text-halo-color": "hsla(228, 60%, 21%, 0.7)",
          },
        });
      }
    }
  } catch {
    // Left without places: the request failed or the map is gone.
  }
}

// A dashed circle where the real place may lie.
function drawRadius(map: MapLibre, center: MapPoint, radiusM: number, color: string) {
  map.addSource("radius", { type: "geojson", data: drawCircle(center, radiusM) });
  map.addLayer({
    id: "radius",
    type: "fill",
    source: "radius",
    paint: { "fill-color": color, "fill-opacity": 0.12 },
  });
  map.addLayer({
    id: "radius-edge",
    type: "line",
    source: "radius",
    paint: { "line-color": color, "line-width": 1.5, "line-dasharray": [2, 2] },
  });
}

function toLngLat(point: MapPoint): [number, number] {
  return [point.longitude, point.latitude];
}

// The smallest box with the center, its circle and the markers of its neighborhood.
function findBounds(
  center: MapPoint,
  radiusM: number,
  markers: MapPoint[],
): [[number, number], [number, number]] {
  const lngScale = Math.cos((center.latitude * Math.PI) / 180);
  // Straight-line distance; at a few kilometres the earth is flat enough.
  const measure = (point: MapPoint) =>
    Math.hypot(point.latitude - center.latitude, (point.longitude - center.longitude) * lngScale) *
    metersPerDegree;
  const near = markers.filter((m) => measure(m) <= neighborhoodM);
  const latitudes = near.map((m) => m.latitude);
  const longitudes = near.map((m) => m.longitude);
  const viewM = Math.max(radiusM, minViewM);
  const radiusLat = viewM / metersPerDegree;
  const radiusLng = viewM / (metersPerDegree * lngScale);
  latitudes.push(center.latitude - radiusLat, center.latitude + radiusLat);
  longitudes.push(center.longitude - radiusLng, center.longitude + radiusLng);
  return [
    [Math.min(...longitudes), Math.min(...latitudes)],
    [Math.max(...longitudes), Math.max(...latitudes)],
  ];
}

// A circle on the ground as a polygon of 64 corners; at these sizes the earth is flat enough.
function drawCircle(center: MapPoint, radiusM: number): GeoJSONSourceSpecification["data"] {
  const radiusLat = radiusM / metersPerDegree;
  const radiusLng = radiusM / (metersPerDegree * Math.cos((center.latitude * Math.PI) / 180));
  const ring: [number, number][] = [];
  for (let i = 0; i <= 64; i++) {
    const angle = (i / 64) * 2 * Math.PI;
    ring.push([
      center.longitude + radiusLng * Math.sin(angle),
      center.latitude + radiusLat * Math.cos(angle),
    ]);
  }
  return { type: "Feature", properties: {}, geometry: { type: "Polygon", coordinates: [ring] } };
}
