using System.ComponentModel.DataAnnotations;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.ListPlaces;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Domain;
using Bastion.Platform.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Api;

public static class OfferEndpoints
{
    // Shared with the MCP tool housing_get_offer.
    public const string SurroundingsDescription = "surroundings.nearest is the nearest point of interest of each category (Supermarket, "
        + "ParcelLocker: InPost only, TransitStop: bus or tram, RailStation: train or metro, Pharmacy, Gym, SwimmingPool: open to the "
        + "public, Park, Forest: 10 ha or more, Cinema, Bar, Restaurant, Clinic, Hospital, Parking: public, IndustrialWorks), the "
        + "nearest first; distanceM is in a straight line (not a walking route) from the offer's point to the nearest point of it, "
        + "the edge for an area (its outline simplified to within 10 m); the offer's point may be off by locationRadiusM. A category with none "
        + "within 10 km is missing. Data: © OpenStreetMap contributors as imported at surroundings.importedAt, every 3 months; "
        + "osmElement opens at https://www.openstreetmap.org/{osmElement}. surroundings is null before the first import; "
        + "surroundings.isMeasured is false while the offer has not been measured yet (removed before the first import, or "
        + "during the minutes after an import while all offers are measured again): then nearest is empty and says nothing "
        + "about what is near.";

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/offers", async (
            ListOffersHandler handler,
            HttpRequest request,
            CancellationToken cancellationToken,
            [AsParameters] OfferFilterQuery filter,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, PageRequest.MaxPageSize)] int pageSize = PageRequest.DefaultPageSize,
            OfferSort sort = OfferSort.FirstSeen,
            SortDirection direction = SortDirection.Descending) =>
            TypedResults.Ok(OfferCardLinks.AddCardUrls(
                await handler.Handle(filter.ToFilter(), new PageRequest(page, pageSize), sort, direction, cancellationToken), request)))
        .WithName("ListHousingOffers")
        .WithSummary("Returns stored offers that match all given filters, by default newest first; offers without the sorted value come last. "
            + "url is the offer on its portal, cardUrl its card in the Bastion UI. "
            + "A flat one seller listed more than once is one offer, its newest listing: otherListingCount says how many other "
            + "listings it has (the offer card lists them) and flatListedSince since when the flat has been on the market. "
            + "Prices are in PLN (an offer priced in euro is compared and sorted at a fixed rate set in the configuration; "
            + "it shows its own price and priceCurrency); priceMin/priceMax bound the price, totalCostMin/totalCostMax the monthly cost (price plus admin "
            + "rent, offers without one left out), both in PLN and inclusive. monthlyCost.total is the price plus the admin rent a month (rentSource: Stated in the rent field; Description "
            + "or Included as the description says, with rentQuote; Nominal for a field of 0 or 1 zł with nothing in the description, taken as 0; "
            + "Estimated from the nearest offers of the same building type and the most local group of offers, with both shown); "
            + "monthlyCost.certainty says whether the total is the whole cost: Complete (a stated rent high enough to hold the building's bills), "
            + "Estimated, or Incomplete (a rent of 0 or below 7 zł/m²: the tenant pays heating, water and waste or the admin rent on top, by "
            + "amounts not stated; such an offer gets no costComparison); monthlyCost.descriptionTotal is the one monthly total the "
            + "description states (\"łącznie 2 766 zł\", with descriptionTotalQuote; null when it states none or several), never part of "
            + "total, as it often holds utilities or a parking space; heating is the heating the portal states (with its own Gas, "
            + "Electric or TiledStove heating the tenant usually pays for heating on top of total, with District or BoilerRoom it is "
            + "usually in the admin rent); "
            + "place and voivodeship together match offers in any of them, and so do rooms and roomsMin; "
            + "district and neighborhood take ids from /places/{id}/districts (a neighborhood has a parentId): a picked district "
            + "narrows its place to the picked districts and takes in its neighborhoods, a picked neighborhood narrows its district "
            + "the same way, and other picked places and districts stay whole; "
            + "amenities match all of them unless featureMatch is Any, and withoutFeature takes offers whose fetched page does not mention them; "
            + "a list filter of a detail-page attribute (buildingType, condition, windowFrame, buildingMaterial, energyCertificate) with the attribute "
            + "in notStated also takes offers whose fetched page does not state it; "
            + "statisticsExclusion says why the statistics leave an offer out (reason: Room, Parking, ImplausibleArea, ImplausiblePrice, Auction, "
            + "PerPerson, RentForRenovation, UnusualPrice, Reserved, CommercialUnit, ForCompanies, Promotion) with the usual price per m² of its group (fenceLowPerM2, fenceHighPerM2, "
            + "PLN; basis and sampleSize name the group); countedInStatistics=true lists the offers the statistics count, exclusionReason those left "
            + "out for these reasons, both together joined with OR; "
            + "costComparison is the offer's value for money: expectedTotal is the expected monthly cost (PLN) from a pricing model of all counted offers (median regression of ln(monthly cost) on area, rooms, build year, floor, building type, condition, furnished, seller type, amenities, heating and an incomplete cost, plus voivodeship, place, district and neighborhood effects), moved by how far its comparables lie from their own expected costs; the comparables are the nearest offers the statistics count (at most 20, within farthestKm, up to 25 km) with the same rooms (4 and more together) and an area at most 1.25 times larger or smaller, each flat once; differencePercent is the offer against expectedTotal (-14.2 is 14.2% cheaper); score is its place among the compared flats (each by its newest listing) by expected / own cost, 0 to 100 (50 typical, more is better value; the model misses an offer's cost by about 9% (median) with 20 comparables and up to 19% without any, so the score is pulled toward 50 the fewer comparables it has, and isApproximate marks fewer than 10; a few points mean nothing); cheaperComparableCount how many comparables cost less per m², estimatedRentCount how many have an estimated rent; asking prices, not rents paid; farthestKm is 0 without comparables; null when the statistics leave the offer out or its cost is incomplete (an incomplete cost is no comparable either); scoreMin/scoreMax bound score, sort=Score orders by it, and comparableTo=<offer id> lists an offer's comparables; "
            + "detailsFetchedAt is when the offer's detail page was last fetched (null: not yet), and detailsFetched=true or false lists offers with or without it.");

        app.MapGet("/offers/facets", async (
            ListOffersHandler handler,
            CancellationToken cancellationToken,
            [AsParameters] OfferFilterQuery filter,
            [FromQuery] DateTimeOffset[]? countAddedSince) =>
            TypedResults.Ok(await handler.CountFacets(filter.ToFilter(), countAddedSince ?? [], cancellationToken)))
        .WithName("CountHousingOfferFacets")
        .WithSummary("Returns how many offers match the whole filter (total) and how many each filter choice would show with the other given filters (districts: the districts "
            + "and neighborhoods of the picked places by id, a district with its neighborhoods), "
            + "the spread of prices, areas and total monthly costs (PLN) without their own bounds (priceMin/priceMax, areaMin/areaMax, totalCostMin/totalCostMax), the offers first seen since each countAddedSince, "
            + "how many offers have their detail page (detailsFetched) or not yet (withoutDetails), "
            + "how many fetched pages do not mention each amenity (withoutFeatures) or do not state each attribute (notStated), "
            + "and how many offers the statistics count (countedInStatistics) or leave out for each reason (exclusionReasons).");

        app.MapGet("/offers/summary", async (
            MarketStatisticsHandler handler, CancellationToken cancellationToken, [AsParameters] OfferFilterQuery filter) =>
            TypedResults.Ok(await handler.Summarize(filter.ToFilter(), cancellationToken)))
        .WithName("SummarizeHousingOffers")
        .WithSummary("Returns the typical price, price per m², rent, total monthly cost and area of the offers that match the filters: "
            + "the median, the middle half and how many offers have the value. Money is in PLN. The rent counts only known rents "
            + "(the rent field when plausible, or the amount the description states). The total cost is the price plus "
            + "the admin rent, and totalCostPerM2 that total per m²; rentSources counts its offers by where their rent comes from (Stated, Description, Included, Nominal, Estimated). "
            + "Every value leaves out the excluded offers (rooms, parking spaces, typos, sale or token prices, auctions, workers' quarters, "
            + "prices per m² far outside their group: Tukey's fences, by default 3 × IQR of ln(price per m²), in the offer's group by rooms and place); count includes them, excluded "
            + "counts them by reason; a flat one seller lists more than once counts once, with its newest listing (duplicates "
            + "counts the listings left out); counted is what is left.");

        app.MapGet("/features", () =>
            TypedResults.Ok(FeatureCategories.All.Select(f => new FeatureListItem(f, FeatureCategories.Of(f))).ToList()))
        .WithName("ListHousingFeatures")
        .WithSummary("Returns every amenity with its category, in display order: the same groups for every portal.");

        app.MapGet("/place-sizes", (IOptions<PlaceSizeOptions> sizes) =>
            TypedResults.Ok(Enum.GetValues<PlaceSize>().Select(size =>
            {
                var range = sizes.Value.RangeOf(size);
                return new PlaceSizeListItem(size, range.Kind, range.Min, range.Max);
            }).ToList()))
        .WithName("ListHousingPlaceSizes")
        .WithSummary("Returns every place size with the populations it covers under the configured thresholds.");

        app.MapGet("/places", async (ListPlacesHandler handler, CancellationToken cancellationToken, [Required] string search) =>
            TypedResults.Ok(await handler.Search(search, cancellationToken)))
        .WithName("SearchHousingPlaces")
        .WithSummary($"Returns up to {ListPlacesHandler.MaxResults} places whose name or a word of it starts with the search, most listed offers first, also places without offers.");

        app.MapGet("/places/{id:int}", async Task<Results<Ok<PlaceListItem>, NotFound>> (
            int id, ListPlacesHandler handler, CancellationToken cancellationToken) =>
            await handler.Get(id, cancellationToken) is { } place ? TypedResults.Ok(place) : TypedResults.NotFound())
        .WithName("GetHousingPlace")
        .WithSummary("Returns one place with the number of its listed offers, also a place without offers.");

        app.MapGet("/places/{id:int}/districts", async (int id, ListPlacesHandler handler, CancellationToken cancellationToken) =>
            TypedResults.Ok(await handler.ListDistricts(id, cancellationToken)))
        .WithName("ListHousingDistricts")
        .WithSummary("Returns the districts of a place and the neighborhoods inside them (parentId is the district), most listed offers first; a district counts the offers of its neighborhoods too. Empty for a place without districts.");

        app.MapGet("/offers/{id:int}", async Task<Results<Ok<OfferListItem>, NotFound>> (
            int id, ListOffersHandler handler, HttpRequest request, CancellationToken cancellationToken) =>
            await handler.Get(id, cancellationToken) is { } offer
                ? TypedResults.Ok(OfferCardLinks.AddCardUrl(offer, request))
                : TypedResults.NotFound())
        .WithName("GetHousingOffer")
        .WithSummary("Returns one stored offer with its place and the nearest big cities, also a removed one. sellerType says "
            + "who lists it (Agency, Private, Developer); listings are every listing of the same flat by its seller, the first "
            + "seen first (reason: SameReference when posted twice under the seller's same number, SimilarDescription when listed "
            + "again after an earlier listing was removed), empty when the flat has no other listing. costComparison is the value for "
            + "money: the expected monthly cost, the difference and a score 0 to 100 (see the offer list); /offers?comparableTo={id} lists the comparables. "
            + SurroundingsDescription);
    }
}
