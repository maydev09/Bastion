using System.ComponentModel;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.ListPlaces;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Platform.Abstractions;
using ModelContextProtocol.Server;

namespace Bastion.Modules.Housing.Api;

// The read-only MCP tools of the housing module: thin callers of the same handlers as the HTTP endpoints, so an LLM gets
// the numbers the UI shows. Every tool says what it returns; the filter is the one of the offer list (OfferFilterQuery).
[McpServerToolType]
public sealed class HousingTools(MarketStatisticsHandler market, ListOffersHandler offers, ListPlacesHandler places)
{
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
        + "monthly cost (price plus admin rent, with where the rent comes from and its certainty: Incomplete when the rent is 0 or "
        + "below 7 zł/m², so bills or the rent come on top and the offer gets no score), why the statistics leave an offer out "
        + "(statisticsExclusion), the value for money (costComparison: expectedTotal the expected monthly cost, differencePercent "
        + "against it, -10 is 10% cheaper, score 0 to 100 with 50 typical and more better value; scoreMin=81 keeps the best fifth; "
        + "the filter comparableTo=<offer id> lists the offers an offer is compared with) "
        + "and the link to the offer on its portal (url). A flat one seller listed more than once is one "
        + "offer, its newest listing, with otherListingCount and flatListedSince (on the market since). By default newest first; at most 20 per page.")]
    public Task<PagedResult<OfferListItem>> ListOffers(
        [Description(FilterDescription)] OfferFilterQuery? filter = null,
        [Description("FirstSeen, Price, PricePerM2, AreaM2, Rooms, Rent, TotalCost or Score (value for money, Descending: the best first); offers without the value come last.")] OfferSort sort = OfferSort.FirstSeen,
        SortDirection direction = SortDirection.Descending,
        int page = 1,
        [Description("Offers per page, at most 20.")] int pageSize = 10,
        CancellationToken cancellationToken = default) =>
        offers.Handle(ToFilter(filter), ToPage(page, pageSize, MaxOffers), sort, direction, cancellationToken);

    [McpServerTool(Name = "housing_get_offer", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns one offer by id with everything stored about it: details from its page, description, amenities, "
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
    public Task<OfferListItem?> GetOffer(int id, CancellationToken cancellationToken = default) =>
        offers.Get(id, cancellationToken);

    [McpServerTool(Name = "housing_search_places", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Finds places (cities, towns, villages) whose name or a word of it starts with the search, diacritics "
        + "ignored, most listed offers first. Returns their ids for the place filter, voivodeship, kind, population and "
        + "number of listed offers.")]
    public Task<IReadOnlyList<PlaceListItem>> SearchPlaces(
        [Description("The start of the name, e.g. \"krak\".")] string search, CancellationToken cancellationToken = default) =>
        places.Search(search, cancellationToken);

    [McpServerTool(Name = "housing_list_districts", ReadOnly = true, Idempotent = true, OpenWorld = false, Destructive = false)]
    [Description("Returns the districts of a place and the neighborhoods inside them (parentId is the district), with their "
        + "ids for the district and neighborhood filters and the number of listed offers. Empty for a place without districts.")]
    public Task<IReadOnlyList<DistrictListItem>> ListDistricts(
        [Description("The place id from housing_search_places.")] int placeId, CancellationToken cancellationToken = default) =>
        places.ListDistricts(placeId, cancellationToken);

    private static OfferFilter ToFilter(OfferFilterQuery? filter) => filter?.ToFilter() ?? new OfferFilter();

    private static PageRequest ToPage(int page, int pageSize, int maxPageSize) =>
        new(Math.Max(page, 1), Math.Clamp(pageSize, 1, maxPageSize));
}
