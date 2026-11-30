using System.ComponentModel;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace Bastion.Modules.Housing.Api;

// The filter query of the offer list and its counts.
// Repeated filters are repeated keys: ?voivodeship=Slaskie&voivodeship=Opolskie.
public sealed record OfferFilterQuery(
    [property: Description("Voivodeships by name, e.g. Mazowieckie. Places, districts and voivodeships together match offers in any of them.")] [FromQuery] Voivodeship[]? voivodeship,
    [property: Description("Place ids (find them by name with the place search).")] [FromQuery] int[]? place,
    [property: Description("District ids of a place (from the place's districts); a picked district narrows its place to the picked districts.")] [FromQuery] int[]? district,
    [property: Description("Neighborhood ids (districts with a parentId); a picked neighborhood narrows its district.")] [FromQuery] int[]? neighborhood,
    [property: Description("true: also offers whose location matched no place.")] bool? withoutPlace,
    [property: Description("Sizes of place by population, e.g. Metropolis, MediumTown, LargeVillage.")] [FromQuery] PlaceSize[]? size,
    [property: Description("Places whose highest seat is any of these: VoivodeshipCapital, CountySeat, MunicipalitySeat.")] [FromQuery] PlaceRole[]? role,
    [property: Description("Amenities, e.g. Balcony, Lift; all of them unless featureMatch is Any.")] [FromQuery] Feature[]? feature,
    [property: Description("All (default) or Any of the amenities.")] FeatureMatch? featureMatch,
    [property: Description("Lowest monthly asking price in PLN, inclusive.")] decimal? priceMin,
    [property: Description("Highest monthly asking price in PLN, inclusive.")] decimal? priceMax,
    [property: Description("Lowest price per m² in PLN, inclusive.")] decimal? pricePerM2Min,
    [property: Description("Highest price per m² in PLN, inclusive.")] decimal? pricePerM2Max,
    [property: Description("Lowest total monthly cost (price plus admin rent, stated or estimated) in PLN, inclusive.")] decimal? totalCostMin,
    [property: Description("Highest total monthly cost in PLN, inclusive.")] decimal? totalCostMax,
    [property: Description("Smallest area in m², inclusive.")] decimal? areaMin,
    [property: Description("Largest area in m², inclusive.")] decimal? areaMax,
    [property: Description("Room counts; with roomsMin, offers with any of them or at least roomsMin.")] [FromQuery] int[]? rooms,
    [property: Description("At least this many rooms.")] int? roomsMin,
    [property: Description("Yes, No or NotStated, as the offer page says.")] Answer? furnished,
    [property: Description("Building types, e.g. Block, Tenement, Apartment.")] [FromQuery] BuildingType[]? buildingType,
    [property: Description("Earliest build year, inclusive.")] int? buildYearMin,
    [property: Description("Latest build year, inclusive.")] int? buildYearMax,
    [property: Description("Lowest floor, inclusive; -1 is the cellar, 0 the ground floor.")] int? floorMin,
    [property: Description("Highest floor, inclusive; the portal gives no exact floor above 10, so such a flat counts as floor 11.")] int? floorMax,
    [property: Description("Offers Bastion first saw at or after this moment (ISO 8601).")] DateTimeOffset? addedSince,
    [property: Description("true: offers with a recorded change (price, description, ...); false: without one.")] bool? changed,
    [property: Description("true: offers whose recorded history has a price cut.")] bool? priceCut,
    [property: Description("true: offers whose detail page was fetched; false: not yet.")] bool? detailsFetched,
    [property: Description("true: only offers the statistics leave out; false: only those they count.")] bool? excludedFromStatistics,
    [property: Description("Leaves this offer id out, e.g. to compare an offer with the others.")] int? excludeOffer)
{
    public OfferFilter ToFilter() => new()
    {
        Voivodeships = voivodeship ?? [],
        PlaceIds = place ?? [],
        DistrictIds = district ?? [],
        NeighborhoodIds = neighborhood ?? [],
        WithoutPlace = withoutPlace ?? false,
        PlaceSizes = size ?? [],
        PlaceRoles = role ?? [],
        Features = feature ?? [],
        FeatureMatch = featureMatch ?? FeatureMatch.All,
        PriceMin = priceMin,
        PriceMax = priceMax,
        PricePerM2Min = pricePerM2Min,
        PricePerM2Max = pricePerM2Max,
        TotalCostMin = totalCostMin,
        TotalCostMax = totalCostMax,
        AreaMin = areaMin,
        AreaMax = areaMax,
        Rooms = rooms ?? [],
        RoomsMin = roomsMin,
        Furnished = furnished,
        BuildingTypes = buildingType ?? [],
        BuildYearMin = buildYearMin,
        BuildYearMax = buildYearMax,
        FloorMin = floorMin,
        FloorMax = floorMax,
        AddedSince = addedSince,
        Changed = changed,
        PriceCut = priceCut ?? false,
        DetailsFetched = detailsFetched,
        ExcludedFromStatistics = excludedFromStatistics,
        ExcludeOffer = excludeOffer,
    };
}
