import "@testing-library/jest-dom/vitest";
import { cleanup } from "@testing-library/react";
import { afterEach, vi } from "vitest";
import i18n from "../i18n";

await i18n.changeLanguage("pl");

// jsdom has no WebGL, so a map cannot draw. This stand-in only puts the markers into the map's element, where a
// test finds them as a user would.
vi.mock("maplibre-gl", () => ({
  Map: class {
    container: HTMLElement;
    constructor(options: { container: HTMLElement }) {
      this.container = options.container;
    }
    addControl() {}
    on() {}
    once() {}
    remove() {}
  },
  Marker: class {
    element: HTMLElement;
    constructor(options: { element: HTMLElement }) {
      this.element = options.element;
    }
    setLngLat() {
      return this;
    }
    addTo(map: { container: HTMLElement }) {
      map.container.appendChild(this.element);
      return this;
    }
  },
  NavigationControl: class {},
  FullscreenControl: class {
    on() {}
  },
  setWorkerUrl() {},
}));

// jsdom lays nothing out, so it has no scrolling into view; the browser has.
Element.prototype.scrollIntoView = () => {};

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  // Remembered state (open panels, the menu) must not leak from one test into the next.
  localStorage.clear();
  sessionStorage.clear();
});
