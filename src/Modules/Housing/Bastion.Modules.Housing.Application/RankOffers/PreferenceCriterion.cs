namespace Bastion.Modules.Housing.Application.RankOffers;

// What a preference is about: an amenity, a yes/no attribute, one of a set of values, a range, a distance, or the
// value-for-money score.
public enum PreferenceCriterion
{
    // An amenity the detail page lists (Preference.Feature).
    Feature,
    Furnished,
    RentToStudents,

    // One of the values in the matching list of the preference (BuildingTypes, Conditions, Heatings, SellerTypes).
    BuildingType,
    Condition,
    Heating,
    SellerType,

    // A range (Preference.IdealMin to IdealMax, softened to AcceptableMin and AcceptableMax).
    TotalCostPln,
    PricePln,
    AreaM2,
    Rooms,
    Floor,
    BuildYear,

    // A distance, as a range: in metres to the nearest point of interest of Preference.Category or to the point at
    // Preference.Latitude and Longitude, in kilometres from the offer's place to the nearest place of Preference.Tier.
    NearestDistanceM,
    PointDistanceM,
    CityDistanceKm,

    // The value-for-money score, 0 to 100, as the points themselves.
    Score,
}
