using System.ComponentModel;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.ListPlaces;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Modules.Housing.Application.RankOffers;
using Bastion.Platform.Abstractions;
using Microsoft.AspNetCore.Http;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Bastion.Modules.Housing.Api;

// The read-only MCP tools of the housing module: thin callers of the same handlers as the HTTP endpoints, so an LLM gets
// the numbers the UI shows. Every tool says what it returns; the filter is the one of the offer list (OfferFilterQuery).
[McpServerToolType]
public sealed class HousingTools(
    MarketStatisticsHandler market, ListOffersHandler offers, RankOffersHandler ranking, ListPlacesHandler places, IHttpContextAccessor http)
{
    // How to use the tools together, added to the server's instructions (the test of 2026-12-10: the clients learned it by
    // trial and error, at a cost of many calls).
    public const string Instructions =
        "housing_ tools: rental flats listed on Otodom, all of Poland (new offers every 10 minutes from 6:00 to midnight, "
        + "all offers checked each night); nothing else (no sales, no other portal). Start with the market "
        + "(housing_compare_market, housing_summarize_offers), then list offers (housing_list_offers; filter "
        + "countedInStatistics: true leaves out rooms, parking spaces, auctions, prices per person and implausible prices "
        + "or areas), and call housing_get_offer only for a short list: the list has no amenities, description, history "
        + "or surroundings. When the person says what they want and how much it matters (\"a balcony would be nice\", \"rather "
        + "not the ground floor\"), rank with housing_rank_offers instead of filtering by hand. "
        + "Give the user an offer's cardUrl (its card in Bastion, which links on to the portal); url is the "
        + "offer on the portal. "
        + "The value-for-money score is a hint, not a verdict: before recommending an offer read its description for a "
        + "monthly total, advance payments, a price per person, a promotion, VAT, a reservation or a commission. "
        + "monthlyCost.certainty Complete means only that the admin rent is known; bills by usage are never included. "
        + "heating is what the portal states: with District or BoilerRoom heating is usually in the admin rent, with Gas, Electric "
        + "or TiledStove the tenant usually pays for it on top of the total (a few hundred zł a month in winter); the description "
        + "beats this guess. "
        + "monthlyCost.descriptionTotal is the monthly total the description itself states (descriptionTotalQuote): it often holds "
        + "utilities or a parking space, so compare it with monthlyCost.total and ask what the difference pays for. "
        + "Distances are in a straight line; a surroundings category is an OpenStreetMap tag, not checked (a Gym may be a "
        + "small studio). A key missing from a result is not known (null).";

    // Compact answers: a few example offers, never thousands of rows.
    private const int MaxOffers = 20;

    private const string FilterDescription =
        "Which listed rental offers to look at (all of Poland when empty); the same keys as the offer list in the Bastion UI.";

    [McpServerTool(Name = "housing_compare_market", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description(MarketEndpoints.CompareGroupsSummary)]
    public Task<MarketComparison> CompareMarket(
        [Description("What the offers are grouped by: Place, District, PlaceSize, Rooms, Voivodeship, BuildingType, BuildYear, Floor or Furnished.")] MarketGroupBy groupBy,
        [Description(FilterDescription)] OfferFilterQuery? filter = null,
        [Description("Offers (the number of offers), Name, or a median: Price, PricePerM2, Rent, TotalCost, AreaM2.")] MarketSort sort = MarketSort.Offers,
        SortDirection direction = SortDirection.Descending,
        int page = 1,
        [Description("Groups per page, at most 100.")] int pageSize = PageRequest.DefaultPageSize,
        CancellationToken cancellationToken = default) =>
        market.CompareGroups(ToFilter(filter), groupBy, ToPage(page, pageSize, PageRequest.MaxPageSize), sort, direction, cancellationToken);

    [McpServerTool(Name = "housing_summarize_offers", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns the typical price, price per m², admin rent, total monthly cost (price plus admin rent) and its value per m², area and days "
        + "listed of the listed offers that match the filter: the median, the middle half (quartiles) and how many offers have "
        + "the value, with p10 and p90 and a 95% interval of the median. Money is in PLN. count includes the offers excluded from the statistics, excluded counts them by reason, "
        + "duplicates counts the older listings of flats listed more than once (each flat counts once), counted is what the values are computed from; "
        + "rentSources says how many rents in the total are estimated. "
        + MarketStatisticsHandler.Method)]
    public Task<OfferSummary> SummarizeOffers(
        [Description(FilterDescription)] OfferFilterQuery? filter = null, CancellationToken cancellationToken = default) =>
        market.Summarize(ToFilter(filter), cancellationToken);

    [McpServerTool(Name = "housing_list_offers", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns listed rental offers that match the filter, with their price (PLN), area (m²), rooms, place, "
        + "who lists it (sellerType), floor, deposit, availableFrom, "
        + "monthly cost (price plus admin rent, with where the rent comes from and its certainty: Incomplete when the rent is 0 or "
        + "below 7 zł/m², so bills or the rent come on top and the offer gets no score; descriptionTotal is the total the "
        + "description states, never part of the cost), heating, why the statistics leave an offer out "
        + "(statisticsExclusion), the value for money (costComparison: expectedTotal the expected monthly cost, differencePercent "
        + "against it, -10 is 10% cheaper, score 0 to 100 with 50 typical and more better value; scoreMin=81 keeps the best fifth; "
        + "the filter comparableTo=<offer id> lists the offers an offer is compared with) "
        + "the link to the offer on its portal (url) and to its card in Bastion (cardUrl). A flat one seller listed more than once is one "
        + "offer, its newest listing, with otherListingCount and flatListedSince (on the market since). By default newest first; at most 20 per page.")]
    public async Task<PagedResult<OfferListItem>> ListOffers(
        [Description(FilterDescription)] OfferFilterQuery? filter = null,
        [Description("FirstSeen, Price, PricePerM2, AreaM2, Rooms, Rent, TotalCost or Score (value for money, Descending: the best first); offers without the value come last.")] OfferSort sort = OfferSort.FirstSeen,
        SortDirection direction = SortDirection.Descending,
        int page = 1,
        [Description("Offers per page, at most 20.")] int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        WithCardUrls(await offers.Handle(ToFilter(filter), ToPage(page, pageSize, MaxOffers), sort, direction, cancellationToken));

    [McpServerTool(Name = "housing_rank_offers", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Ranks listed rental offers by how well they fit one person's preferences, best first: each item has "
        + "attractiveness (score 0 to 100, coveragePercent, breakdown: per preference the offer's value, its points and whether "
        + "it is known; an unknown is worth asking the seller about) and the offer as housing_list_offers gives it. Translate "
        + "what the person says into preferences, one per wish, with the importance in their words: \"musi mieć balkon\" = "
        + "{criterion: Feature, feature: Balcony, importance: Must}; \"balkon fajnie, nie musi\" = Feature Balcony Nice; "
        + "\"do 3 000 zł, max 3 300\" = {criterion: TotalCostPln, importance: Important, idealMax: 3000, acceptableMax: 3300}; "
        + "\"raczej nie parter\" = {criterion: Floor, importance: RatherNot, idealMax: 0}; \"tylko od osoby prywatnej\" = "
        + "{criterion: SellerType, importance: Must, sellerTypes: [Private]}; \"liczy się cena\" = Score Important; \"pieszo do "
        + "pociągu, max kwadrans\" = {criterion: NearestDistanceM, category: RailStation, importance: Important, idealMax: 800, "
        + "acceptableMax: 1300}; \"biuro przy rondzie Daszyńskiego\" = {criterion: PointDistanceM, latitude: 52.2302, longitude: "
        + "20.9836, importance: Important, idealMax: 3000, acceptableMax: 10000}; \"w godzinę do dużego miasta\" = {criterion: "
        + "CityDistanceKm, tier: VoivodeshipCapital, importance: Important, idealMax: 40, acceptableMax: 70} (Metropolis only for "
        + "the biggest cities, e.g. not Rzeszów); \"nie przy fabryce\" = "
        + "NearestDistanceM IndustrialWorks MustNot idealMax 500. Put hard limits the person states (place, rooms) in the filter. " + RankOffersHandler.Method)]
    public async Task<OfferRanking> RankOffers(
        [Description("The person's wishes, one per preference.")] IReadOnlyList<Preference> preferences,
        [Description(FilterDescription)] OfferFilterQuery? filter = null,
        int page = 1,
        [Description("Offers per page, at most 20.")] int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (preferences is null)
        {
            throw new McpException("preferences is required: one {criterion, importance, ...} per wish of the person.");
        }

        if (preferences.Select(p => p.FindProblem()).FirstOrDefault(p => p is not null) is { } problem)
        {
            throw new McpException(problem);
        }

        var ranked = await ranking.Handle(ToFilter(filter), preferences, ToPage(page, pageSize, MaxOffers), cancellationToken);
        return ranked with { Items = ranked.Items.Select(r => r with { Offer = WithCardUrl(r.Offer) }).ToList() };
    }

    [McpServerTool(Name = "housing_get_offer", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns one offer by id with everything stored about it (url: on its portal, cardUrl: its card in Bastion): "
        + "details from its page, description, amenities, "
        + "change history, monthly cost, the nearest big cities and the nearest shops, stops, parks and the like; also a removed offer. costComparison is its value for money: "
        + "expectedTotal the expected monthly cost (PLN) from a pricing model of all counted offers (median regression of ln(monthly "
        + "cost) on area, rooms, build year, floor, building type, condition, furnished, seller type, amenities, heating and a "
        + "an incomplete cost, plus location effects), moved by its comparables, the nearest offers the statistics count (at most 20, within farthestKm, up to 25 km) "
        + "with the same rooms (4 and more together) and an area at most 1.25 times larger or smaller, each flat once; "
        + "differencePercent this offer against expectedTotal (-14.2 is 14.2% cheaper); score its place among the compared flats "
        + "by expected / own cost, 0 to 100 (50 typical, more is better value; the model misses by about 9% with 20 comparables "
        + "and up to 19% without any, so the score is pulled toward 50 the fewer comparables it has and isApproximate marks fewer "
        + "than 10; a few points mean nothing); cheaperComparableCount how many comparables cost less per m², estimatedRentCount how many have an estimated "
        + "rent; asking prices, not rents paid; null when the statistics leave the offer out or its cost is incomplete "
        + "(monthlyCost.certainty Incomplete: a rent of 0 or below 7 zł/m², the tenant pays bills or the admin rent on top); "
        + "housing_list_offers with comparableTo=<id> lists the comparables. sellerType says who lists it; listings "
        + "are every listing of the same flat by its seller, the first seen first (reason: SameReference when posted twice under "
        + "the seller's same number, SimilarDescription when listed again after an earlier listing was removed), so the first "
        + "one tells how long the flat has been on the market and the prices show cuts between listings. "
        + OfferEndpoints.SurroundingsDescription + " Null when there is no such offer.")]
    public async Task<OfferListItem?> GetOffer(int id, CancellationToken cancellationToken = default) =>
        await offers.Get(id, cancellationToken) is { } offer
            ? WithCardUrl(offer) with { Description = HtmlText.ConvertToPlainText(offer.Description) }
            : null;

    [McpServerTool(Name = "housing_search_places", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Finds places (cities, towns, villages) whose name or a word of it starts with the search, diacritics "
        + "ignored, most listed offers first. Returns their ids for the place filter, voivodeship, kind (Town: any place "
        + "with town rights, Kraków included; Village: every other), population and number of listed offers.")]
    public Task<IReadOnlyList<PlaceListItem>> SearchPlaces(
        [Description("The start of the name, e.g. \"krak\".")] string search, CancellationToken cancellationToken = default) =>
        places.Search(search, cancellationToken);

    [McpServerTool(Name = "housing_list_districts", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns the districts of a place and the neighborhoods inside them (parentId is the district), with their "
        + "ids for the district and neighborhood filters and the number of listed offers. Empty for a place without districts.")]
    public Task<IReadOnlyList<DistrictListItem>> ListDistricts(
        [Description("The place id from housing_search_places.")] int placeId, CancellationToken cancellationToken = default) =>
        places.ListDistricts(placeId, cancellationToken);

    // Without an HTTP request (another transport) there is no address to link to.
    private OfferListItem WithCardUrl(OfferListItem offer) =>
        http.HttpContext is { } context ? OfferCardLinks.AddCardUrl(offer, context.Request) : offer;

    private PagedResult<OfferListItem> WithCardUrls(PagedResult<OfferListItem> page) =>
        http.HttpContext is { } context ? OfferCardLinks.AddCardUrls(page, context.Request) : page;

    private static OfferFilter ToFilter(OfferFilterQuery? filter) => filter?.ToFilter() ?? new OfferFilter();

    private static PageRequest ToPage(int page, int pageSize, int maxPageSize) =>
        new(Math.Max(page, 1), Math.Clamp(pageSize, 1, maxPageSize));
}
