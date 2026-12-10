import { useSyncExternalStore } from "react";

const darkQuery = "(prefers-color-scheme: dark)";

export type ColorScheme = "light" | "dark";

// The theme on screen: the one picked in the top bar (data-theme on <html>), else the system's.
// For what CSS cannot color itself, such as a map's style.
export function useColorScheme(): ColorScheme {
  return useSyncExternalStore(subscribe, readColorScheme);
}

// The same, read once, for code outside rendering.
export function readColorScheme(): ColorScheme {
  const picked = document.documentElement.dataset.theme;
  if (picked === "light" || picked === "dark") {
    return picked;
  }
  return window.matchMedia?.(darkQuery).matches ? "dark" : "light";
}

function subscribe(onChange: () => void) {
  const media = window.matchMedia?.(darkQuery);
  media?.addEventListener("change", onChange);
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
  return () => {
    media?.removeEventListener("change", onChange);
    observer.disconnect();
  };
}
