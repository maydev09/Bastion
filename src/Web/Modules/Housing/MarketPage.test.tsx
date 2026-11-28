import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Route, Routes, useLocation } from "react-router";
import { describe, expect, it } from "vitest";
import { renderWithProviders, stubApi } from "@shared/test/render";
import { MarketPage } from "./MarketPage";

const spread = (median: number) => ({ low: median - 10, median, high: median + 10, count: 40 });
const statistics = {
  count: 40,
  counted: 40,
  excluded: {},
  rentSources: {},
  price: spread(3000),
  pricePerM2: spread(70),
};

// The offer list is a stand-in that shows the query it was opened with.
function OffersQuery() {
  return <p>offers {useLocation().search}</p>;
}

describe("MarketPage", () => {
  it("compares the groups of the linked filter and a row opens the offers of its group", async () => {
    const requests = stubApi({
      "/api/housing/market/groups": {
        status: 200,
        body: {
          groupBy: "Place",
          minGroupSize: 30,
          method: "",
          overall: statistics,
          groups: {
            items: [
              {
                name: "Warszawa",
                placeId: 12,
                placeName: "Warszawa",
                voivodeship: "Mazowieckie",
                uncertain: false,
                statistics,
                offersQuery: "place=12&rooms=2",
              },
            ],
            page: 1,
            pageSize: 50,
            totalCount: 1,
          },
        },
      },
    });
    renderWithProviders(
      <Routes>
        <Route path="/housing/market" element={<MarketPage />} />
        <Route path="/housing/offers" element={<OffersQuery />} />
      </Routes>,
      "/housing/market?voivodeship=Mazowieckie&rooms=2&groupBy=Place",
    );

    await userEvent.click(await screen.findByRole("cell", { name: /Warszawa/ }));

    const market = requests.find((r) => r.pathname === "/api/housing/market/groups")!;
    expect(Object.fromEntries(market.searchParams)).toMatchObject({
      voivodeship: "Mazowieckie",
      rooms: "2",
      groupBy: "Place",
    });
    expect(await screen.findByText("offers ?place=12&rooms=2")).toBeInTheDocument();
  });
});
