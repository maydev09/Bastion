import { Navigate } from "react-router";
import { defineModule } from "@shared/moduleDefinition";
import { CollectionPage } from "./CollectionPage";
import { MarketPage } from "./MarketPage";
import { OfferDetail } from "./OfferDetail";
import { OfferList } from "./OfferList";
import en from "./locales/en.json";
import pl from "./locales/pl.json";

export const housingModule = defineModule({
  name: "Housing",
  routePrefix: "housing",
  icon: "house",
  namespace: "housing",
  locales: { pl, en },
  routes: [
    { path: "", element: <Navigate to="offers" replace /> },
    { path: "offers", element: <OfferList /> },
    { path: "offers/:id", element: <OfferDetail /> },
    { path: "market", element: <MarketPage /> },
    { path: "collection", element: <CollectionPage /> },
  ],
  pages: [
    { path: "offers", title: "nav.offers", icon: "list" },
    { path: "market", title: "nav.market", icon: "chart" },
    { path: "collection", title: "nav.collection", icon: "download" },
  ],
});
