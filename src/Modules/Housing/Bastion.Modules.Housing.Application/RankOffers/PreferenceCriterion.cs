namespace Bastion.Modules.Housing.Application.RankOffers;

// What a preference is about: an amenity, a yes/no attribute, one of a set of values, a range, or the value-for-money score.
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

    // The value-for-money score, 0 to 100, as the points themselves.
    Score,
}
