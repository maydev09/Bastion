import { useTranslation } from "react-i18next";
import { useNavigate } from "react-router";
import { ToggleGroup } from "@shared/ui/ToggleGroup";
import { writeFilter, type OfferFilter } from "./offerView";

type View = "offers" | "market";

// The offers and the market are two views of the same filter: switching keeps the filter and drops the rest
// (sort order, page), which means something else in the other view.
export function ViewSwitch({ current, filter }: { current: View; filter: OfferFilter }) {
  const { t } = useTranslation("housing");
  const navigate = useNavigate();
  const query = writeFilter(filter).toString();
  return (
    <ToggleGroup<View>
      label={t("viewSwitch.label")}
      items={[
        { value: "offers", label: t("viewSwitch.offers") },
        { value: "market", label: t("viewSwitch.market") },
      ]}
      pressed={[current]}
      onToggle={(view) => {
        if (view !== current) {
          void navigate({ pathname: `../${view}`, search: query }, { relative: "path" });
        }
      }}
    />
  );
}
