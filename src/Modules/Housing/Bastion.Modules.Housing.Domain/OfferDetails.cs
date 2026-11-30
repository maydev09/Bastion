namespace Bastion.Modules.Housing.Domain;

// The columns of housing.offer (and its housing.offer_feature rows) that a detail page fills.
// A separate record, because Offer holds the listing fields and its ListingHash covers only them.
// Null means unknown and never clears a stored value. Features (the amenities) and ListingFeatures (what the listing
// itself offers, FeatureCategory.Listing) each replace their part of the stored set.
// RejectedValues: implausible or unknown portal values by column name (build_year -> "195014", heating -> "coal"); they replace the stored ones, null means none.
// SellerId: the seller's account on the portal; SellerReference: the seller's own number of the offer.
// FloorPosition: where the flat lies when the page gives no floor number; a page gives one of Floor and FloorPosition.
public sealed record OfferDetails(
    Money? Rent = null,
    Money? Deposit = null,
    DateOnly? AvailableFrom = null,
    int? Floor = null,
    int? BuildingFloors = null,
    int? BuildYear = null,
    BuildingType? BuildingType = null,
    Heating? Heating = null,
    Condition? Condition = null,
    decimal? Latitude = null,
    decimal? Longitude = null,
    int? LocationRadiusM = null,
    string? Description = null,
    IReadOnlyList<Feature>? Features = null,
    Answer? Furnished = null,
    IReadOnlyDictionary<string, string>? RejectedValues = null,
    string? SellerId = null,
    OfferSellerType? SellerType = null,
    string? SellerReference = null,
    OfferFloorPosition? FloorPosition = null,
    OfferWindowFrame? WindowFrame = null,
    OfferBuildingMaterial? BuildingMaterial = null,
    OfferEnergyCertificate? EnergyCertificate = null,
    Answer? RentToStudents = null,
    IReadOnlyList<Feature>? ListingFeatures = null);
