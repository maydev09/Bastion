import { useState } from "react";
import { moreSectionIds, type MoreSectionId } from "./filterSections";

// The sections of "more filters" the user pinned to the filter panel, kept for the browser like the open sections.
const pinnedKey = "housing.pinnedFilterSections";

export function usePinnedSections() {
  const [pinned, setPinned] = useState(readPinned);
  const togglePinned = (id: MoreSectionId) => {
    const next = pinned.includes(id) ? pinned.filter((p) => p !== id) : [...pinned, id];
    setPinned(next);
    try {
      localStorage.setItem(pinnedKey, JSON.stringify(next));
    } catch {
      // Without storage the pin lasts until the page is left.
    }
  };
  return { pinned, togglePinned };
}

function readPinned(): MoreSectionId[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(pinnedKey) ?? "[]");
    // A section that no longer exists is dropped.
    return Array.isArray(stored) ? moreSectionIds.filter((id) => stored.includes(id)) : [];
  } catch {
    return [];
  }
}
