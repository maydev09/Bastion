import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import i18n from "i18next";
import { Route, Routes } from "react-router";
import { describe, expect, it } from "vitest";
import { renderWithProviders, stubApi } from "@shared/test/render";
import { OfferList } from "./OfferList";

// Inside its route, as in the app: links to an offer are relative to the list. The card is a stand-in.
const renderList = (path: string) =>
  renderWithProviders(
    <Routes>
      <Route path="/housing/offers" element={<OfferList />} />
      <Route path="/housing/offers/:id" element={<p>offer card</p>} />
    </Routes>,
    path,
  );

const t = i18n.getFixedT("pl", "housing");
const common = i18n.getFixedT("pl", "common");

const emptyList = { status: 200, body: { items: [], page: 1, pageSize: 50, totalCount: 0 } };

// One offer on the page of a list with 260 offers: six pages of 50.
const longList = {
  status: 200,
  body: {
    items: [
      {
        id: 7,
        source: "OtoDom",
        title: "Apartment",
        url: "https://www.otodom.pl/pl/oferta/apartment-ID7",
        createdAt: "2026-11-16T10:00:00+00:00",
        updatedAt: "2026-11-16T10:00:00+00:00",
      },
    ],
    page: 1,
    pageSize: 50,
    totalCount: 260,
  },
};

const lastQuery = (requests: URL[]) =>
  Object.fromEntries(
    requests.filter((r) => r.pathname === "/api/housing/offers").at(-1)!.searchParams,
  );

describe("OfferList", () => {
  it("lists stored offers with a link to their details", async () => {
    stubApi({
      "/api/housing/offers": {
        status: 200,
        body: {
          items: [
            {
              id: 1,
              source: "OtoDom",
              title: "Small apartment",
              url: "https://www.otodom.pl/pl/oferta/small-ID1",
              price: 2200,
              priceCurrency: "PLN",
              areaM2: 30,
              rooms: 1,
              createdAt: "2026-11-16T10:00:00+00:00",
              updatedAt: "2026-11-16T10:00:00+00:00",
              externalCreatedAt: "2026-11-16T09:00:00+00:00",
            },
          ],
          page: 1,
          pageSize: 50,
          totalCount: 1,
        },
      },
    });

    renderList("/housing/offers");

    expect(await screen.findByRole("link", { name: "Small apartment" })).toHaveAttribute(
      "href",
      "/housing/offers/1",
    );
    expect(screen.getByRole("button", { name: common("table.next") })).toBeDisabled();
  });

  it("marks estimated fees in the fees column, but not a plain 0", async () => {
    const offer = (id: number, title: string, extra: object) => ({
      id,
      source: "OtoDom",
      title,
      url: `https://www.otodom.pl/pl/oferta/offer-ID${id}`,
      price: 3000,
      priceCurrency: "PLN",
      createdAt: "2026-11-16T10:00:00+00:00",
      updatedAt: "2026-11-16T10:00:00+00:00",
      ...extra,
    });
    const cost = (rent: number, rentSource: string) => ({
      monthlyCost: {
        total: 3000 + rent,
        currency: "PLN",
        rent,
        rentSource,
        calculatedAt: "2026-11-26T02:00:00+00:00",
      },
    });
    stubApi({
      "/api/housing/offers": {
        status: 200,
        body: {
          items: [
            offer(1, "Stated", { rent: 700, rentCurrency: "PLN", ...cost(700, "Stated") }),
            offer(2, "Estimated", cost(663, "Estimated")),
            offer(3, "Zero", { rent: 0, rentCurrency: "PLN", ...cost(0, "Nominal") }),
          ],
          page: 1,
          pageSize: 50,
          totalCount: 3,
        },
      },
    });

    renderList("/housing/offers");

    const row = async (title: string) =>
      within((await screen.findByRole("link", { name: title })).closest("tr")!);
    expect((await row("Stated")).queryByText(t("cost.estimatedShort"))).toBeNull();
    expect((await row("Estimated")).getByText(t("cost.estimatedShort"))).toBeVisible();
    expect((await row("Estimated")).getByText(/^≈\s663\s/)).toBeVisible();
    expect((await row("Zero")).queryByText(t("cost.estimatedShort"))).toBeNull();
  });

  it("sorts by a column header: cheapest first, then dearest", async () => {
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers");

    await userEvent.click(await screen.findByRole("button", { name: t("list.price") }));
    expect(lastQuery(requests)).toMatchObject({ sort: "Price", direction: "Ascending", page: "1" });

    await userEvent.click(screen.getByRole("button", { name: t("list.price") }));
    expect(lastQuery(requests)).toMatchObject({ sort: "Price", direction: "Descending" });
    expect(screen.getByRole("columnheader", { name: t("list.price") })).toHaveAttribute(
      "aria-sort",
      "descending",
    );
  });

  it("jumps to a typed page and to the last page", async () => {
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers");

    const pageNumber = await screen.findByRole("textbox", { name: common("table.page") });
    await userEvent.clear(pageNumber);
    await userEvent.type(pageNumber, "4{Enter}");
    expect(lastQuery(requests)).toMatchObject({ page: "4" });

    await userEvent.click(screen.getByRole("button", { name: common("table.last") }));
    expect(lastQuery(requests)).toMatchObject({ page: "6" });
    expect(screen.getByRole("button", { name: common("table.first") })).toBeEnabled();
  });

  it("opens the view a copied link describes", async () => {
    const requests = stubApi({
      "/api/housing/offers": longList,
      "/api/housing/features": { status: 200, body: [{ feature: "Lift", category: "Building" }] },
    });

    renderList(
      "/housing/offers?page=3&pageSize=25&sort=AreaM2&direction=Ascending&size=SmallTown&role=MunicipalitySeat&priceMax=3000&pricePerM2Max=55.5&feature=Balcony&withoutFeature=Lift&notStated=Condition&priceCut=true&countedInStatistics=true",
    );

    await screen.findByRole("link", { name: "Apartment" });
    expect(lastQuery(requests)).toEqual({
      page: "3",
      pageSize: "25",
      sort: "AreaM2",
      direction: "Ascending",
      size: "SmallTown",
      role: "MunicipalitySeat",
      priceMax: "3000",
      pricePerM2Max: "55.5",
      feature: "Balcony",
      withoutFeature: "Lift",
      notStated: "Condition",
      priceCut: "true",
      countedInStatistics: "true",
    });
    expect(
      screen.getByRole("textbox", { name: t("filters.to", { what: t("filters.pricePerM2") }) }),
    ).toHaveValue("55,5");
    // An amenity the page must not mention reads apart from one the offer has.
    expect(
      screen.getByText(t("filters.chipWithout", { name: t("detail.feature.Lift") })),
    ).toBeInTheDocument();

    // The filters of "more filters" open as the link set them.
    await userEvent.click(screen.getByRole("button", { name: new RegExp(t("filters.more")) }));
    const more = within(await screen.findByRole("dialog"));
    expect(
      more.getByRole("checkbox", { name: new RegExp(`^${t("place.size.SmallTown")}`) }),
    ).toBeChecked();
    expect(more.getByRole("checkbox", { name: t("place.role.MunicipalitySeat") })).toBeChecked();
    expect(
      more.getByRole("button", {
        name: t("filters.excludeFeature", { name: t("detail.feature.Lift") }),
      }),
    ).toHaveAttribute("aria-pressed", "true");
  });

  it("shows the populations of each place size under the configured thresholds", async () => {
    stubApi({
      "/api/housing/offers": longList,
      "/api/housing/place-sizes": {
        status: 200,
        body: [
          { size: "SmallVillage", kind: "Village", minPopulation: 0, maxPopulation: 300 },
          { size: "SmallTown", kind: "Town", minPopulation: 5000, maxPopulation: 20000 },
          { size: "Metropolis", kind: "Town", minPopulation: 250000, maxPopulation: null },
        ],
      },
    });
    const number = new Intl.NumberFormat("pl").format;
    renderList("/housing/offers");

    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.more")) }),
    );

    const size = (name: string, population: string) => `${name} ${population}`;
    expect(
      await screen.findByRole("checkbox", {
        name: size(t("place.size.SmallVillage"), t("filters.populationBelow", { to: number(300) })),
      }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("checkbox", {
        name: size(
          t("place.size.SmallTown"),
          t("filters.populationRange", { from: number(5000), to: number(20000) }),
        ),
      }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("checkbox", {
        name: size(
          t("place.size.Metropolis"),
          t("filters.populationFrom", { from: number(250000) }),
        ),
      }),
    ).toBeInTheDocument();
  });

  it("narrows the list by more filters only once asked to show the offers, from the first page", async () => {
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers?page=3");

    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.more")) }),
    );
    const more = within(await screen.findByRole("dialog"));
    await userEvent.click(more.getByRole("checkbox", { name: t("detail.condition.ReadyToUse") }));
    expect(lastQuery(requests)).not.toHaveProperty("condition");

    await userEvent.click(more.getByRole("button", { name: t("filters.showOffersAny") }));
    expect(lastQuery(requests)).toMatchObject({ condition: "ReadyToUse", page: "1" });

    await userEvent.click(screen.getByRole("button", { name: t("filters.clear") }));
    expect(lastQuery(requests)).not.toHaveProperty("condition");
  });

  it("clears every filter of the more filters window, not stated ones too", async () => {
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList(
      "/housing/offers?notStated=Condition&notStated=BuildingType&buildingType=Block&priceMax=3000",
    );

    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.more")) }),
    );
    const more = within(await screen.findByRole("dialog"));
    await userEvent.click(more.getByRole("button", { name: t("filters.clearMore") }));
    await userEvent.click(more.getByRole("button", { name: t("filters.showOffersAny") }));

    const query = requests.filter((r) => r.pathname === "/api/housing/offers").at(-1)!.searchParams;
    expect(query.getAll("notStated")).toEqual([]);
    expect(query.getAll("buildingType")).toEqual([]);
    // The panel's own filters stay.
    expect(query.get("priceMax")).toBe("3000");
  });

  it("keeps one answer per amenity and per single-choice filter", async () => {
    const requests = stubApi({
      "/api/housing/offers": longList,
      "/api/housing/features": { status: 200, body: [{ feature: "Lift", category: "Building" }] },
    });
    renderList("/housing/offers");
    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.more")) }),
    );
    const more = within(await screen.findByRole("dialog"));
    const lift = t("detail.feature.Lift");

    // "Not stated" first, then "has": only "has" stays.
    await userEvent.click(
      await more.findByRole("button", { name: t("filters.excludeFeature", { name: lift }) }),
    );
    await userEvent.click(
      more.getByRole("button", { name: t("filters.featureHas", { name: lift }) }),
    );
    // An exact pin, then an approximate one: the second replaces the first.
    await userEvent.click(more.getByRole("radio", { name: t("filters.locationExact") }));
    await userEvent.click(more.getByRole("radio", { name: t("filters.locationApproximate") }));
    await userEvent.click(more.getByRole("button", { name: t("filters.showOffersAny") }));

    const query = requests.filter((r) => r.pathname === "/api/housing/offers").at(-1)!.searchParams;
    expect(query.getAll("feature")).toEqual(["Lift"]);
    expect(query.getAll("withoutFeature")).toEqual([]);
    expect(query.getAll("exactLocation")).toEqual(["false"]);
  });

  it("picks any of the room counts, the last one with more", async () => {
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers");
    // The table has a "Pokoje" header too, so the section is looked up in the filter panel.
    const filters = within(await screen.findByRole("complementary", { name: t("filters.title") }));
    await userEvent.click(filters.getByRole("button", { name: t("filters.rooms") }));
    const rooms = within(screen.getByRole("group", { name: t("filters.rooms") }));

    await userEvent.click(rooms.getByRole("button", { name: "1" }));
    await userEvent.click(rooms.getByRole("button", { name: t("filters.orMore", { count: 4 }) }));
    const offers = requests.filter((r) => r.pathname === "/api/housing/offers");
    expect(offers.at(-1)!.searchParams.getAll("rooms")).toEqual(["1"]);
    expect(lastQuery(requests)).toMatchObject({ roomsMin: "4" });
    expect(rooms.getByRole("button", { name: "2" })).toHaveAttribute("aria-pressed", "false");
  });

  it("shows the offers found since the last visit", async () => {
    localStorage.setItem("housing.lastVisit", "2026-11-22T06:00:00.000Z");
    const requests = stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers");

    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.sinceVisit")) }),
    );
    expect(lastQuery(requests)).toMatchObject({ addedSince: "2026-11-22T06:00:00.000Z" });
  });

  it("opens the offer marked with the arrow keys on Enter", async () => {
    stubApi({ "/api/housing/offers": longList });
    renderList("/housing/offers");
    await screen.findByRole("link", { name: "Apartment" });

    await userEvent.keyboard("{ArrowDown}{Enter}");

    expect(await screen.findByText("offer card")).toBeInTheDocument();
  });

  it("picks a whole category of amenities with one click", async () => {
    const requests = stubApi({
      "/api/housing/offers": longList,
      "/api/housing/features": {
        status: 200,
        body: [
          { feature: "Balcony", category: "Outdoor" },
          { feature: "Stove", category: "Appliances" },
          { feature: "Fridge", category: "Appliances" },
        ],
      },
    });
    renderList("/housing/offers");
    await userEvent.click(
      await screen.findByRole("button", { name: new RegExp(t("filters.more")) }),
    );
    const more = within(await screen.findByRole("dialog"));
    const category = await more.findByRole("button", {
      name: t("filters.pickAllIn", { category: t("featureCategory.Appliances") }),
    });

    await userEvent.click(category);
    await userEvent.click(more.getByRole("button", { name: t("filters.showOffersAny") }));
    const picked = requests
      .filter((r) => r.pathname === "/api/housing/offers")
      .at(-1)!
      .searchParams.getAll("feature");
    expect(picked).toEqual(["Stove", "Fridge"]);
  });

  it("shows the place of an offer, how big it is and its role", async () => {
    stubApi({
      "/api/housing/offers": {
        status: 200,
        body: {
          items: [
            {
              id: 1,
              source: "OtoDom",
              title: "Apartment in Pruszków",
              url: "https://www.otodom.pl/pl/oferta/apartment-ID1",
              createdAt: "2026-11-16T10:00:00+00:00",
              updatedAt: "2026-11-16T10:00:00+00:00",
              placeName: "Pruszków",
              placeKind: "Town",
              placeSize: "LargerTown",
              placeRole: "CountySeat",
              nearby: [
                { tier: "Metropolis", name: "Poznań", km: 82.4 },
                { tier: "BigCity", name: "Bydgoszcz", km: 89.1 },
              ],
              voivodeship: "Mazowieckie",
              population: 65283,
              populationYear: 2021,
              populationSource: "Wikidata",
            },
          ],
          page: 1,
          pageSize: 50,
          totalCount: 1,
        },
      },
    });

    renderList("/housing/offers");

    // Population and the cities around are on the offer card.
    const row = (await screen.findByRole("link", { name: "Apartment in Pruszków" })).closest("tr")!;
    expect(row).toHaveTextContent("Pruszków");
    expect(row).toHaveTextContent(t("place.size.LargerTown"));
    expect(row).toHaveTextContent(t("place.roleShort.CountySeat"));
  });

  it("tells the user when nothing is stored yet", async () => {
    stubApi({ "/api/housing/offers": emptyList });

    renderList("/housing/offers");

    expect(await screen.findByText(t("list.empty"))).toBeInTheDocument();
  });
});
