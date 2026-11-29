// Whether the summary above the offers shows its details stays for the browser; the offer list and the market view
// share it. Folded at first: one line of typical values.
const summaryDetailsKey = "housing.summaryDetails";

export function readSummaryDetails(): boolean {
  try {
    return localStorage.getItem(summaryDetailsKey) === "true";
  } catch {
    return false;
  }
}

export function rememberSummaryDetails(show: boolean) {
  try {
    localStorage.setItem(summaryDetailsKey, String(show));
  } catch {
    // Without storage the summary is folded again next time.
  }
}
