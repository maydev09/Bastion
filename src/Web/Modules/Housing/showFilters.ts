// Whether the filter panel is shown stays for the browser; the offer list and the market view share it.
const showFiltersKey = "housing.showFilters";

export function readShowFilters(): boolean {
  try {
    return localStorage.getItem(showFiltersKey) !== "false";
  } catch {
    return true;
  }
}

export function rememberShowFilters(show: boolean) {
  try {
    localStorage.setItem(showFiltersKey, String(show));
  } catch {
    // Without storage the panel is shown again next time.
  }
}
