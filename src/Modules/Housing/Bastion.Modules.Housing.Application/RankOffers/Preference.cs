using System.ComponentModel;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.RankOffers;

// One wish of the person the offers are ranked for: what it is about and how much it matters.
public sealed record Preference
{
    [Description("What the preference is about: Feature (an amenity, see feature), Furnished, RentToStudents; BuildingType, "
        + "Condition, Heating, SellerType (one of the values in buildingTypes, conditions, heatings or sellerTypes); "
        + "TotalCostPln (price plus admin rent a month), PricePln, AreaM2, Rooms, Floor (0 the ground floor), BuildYear (a range, "
        + "see idealMin); Score (value for money, 0 to 100).")]
    public required PreferenceCriterion Criterion { get; init; }

    [Description("Must (a known no drops the offer), Important, Nice, RatherNot (points for not having it), MustNot (a known yes "
        + "drops the offer).")]
    public required PreferenceImportance Importance { get; init; }

    [Description("The amenity of a Feature preference, e.g. Balcony, Lift, Parking, Garden, Dishwasher, AirConditioning.")]
    public Feature? Feature { get; init; }

    [Description("The building types a BuildingType preference wants: Block, Tenement, Apartment, House, Loft, Terraced, Infill.")]
    public IReadOnlyList<BuildingType> BuildingTypes { get; init; } = [];

    [Description("The conditions a Condition preference wants: ReadyToUse, ToRenovate, ToFinish.")]
    public IReadOnlyList<Condition> Conditions { get; init; } = [];

    [Description("The heatings a Heating preference wants: District, Gas, Electric, BoilerRoom, TiledStove.")]
    public IReadOnlyList<Heating> Heatings { get; init; } = [];

    [Description("Who a SellerType preference wants to list the offer: Private, Agency, Developer.")]
    public IReadOnlyList<OfferSellerType> SellerTypes { get; init; } = [];

    [Description("A range preference: the lowest ideal value, inclusive (in the criterion's unit).")]
    public decimal? IdealMin { get; init; }

    [Description("A range preference: the highest ideal value, inclusive.")]
    public decimal? IdealMax { get; init; }

    [Description("A range preference: below idealMin the points fall linearly to 0 at this value; without it, any value below "
        + "idealMin gets 0.")]
    public decimal? AcceptableMin { get; init; }

    [Description("A range preference: above idealMax the points fall linearly to 0 at this value; without it, any value above "
        + "idealMax gets 0.")]
    public decimal? AcceptableMax { get; init; }

    // What makes the preference unusable, said so the caller can fix it; null when it is fine.
    public string? FindProblem() => Criterion switch
    {
        PreferenceCriterion.Feature when Feature is null => "A Feature preference needs feature.",
        PreferenceCriterion.BuildingType when BuildingTypes.Count == 0 => "A BuildingType preference needs buildingTypes.",
        PreferenceCriterion.Condition when Conditions.Count == 0 => "A Condition preference needs conditions.",
        PreferenceCriterion.Heating when Heatings.Count == 0 => "A Heating preference needs heatings.",
        PreferenceCriterion.SellerType when SellerTypes.Count == 0 => "A SellerType preference needs sellerTypes.",
        PreferenceCriterion.TotalCostPln or PreferenceCriterion.PricePln or PreferenceCriterion.AreaM2 or PreferenceCriterion.Rooms
            or PreferenceCriterion.Floor or PreferenceCriterion.BuildYear => FindRangeProblem(),
        _ => null,
    };

    private string? FindRangeProblem()
    {
        if (IdealMin is null && IdealMax is null)
        {
            return $"A {Criterion} preference needs idealMin or idealMax.";
        }

        if (AcceptableMin is not null && IdealMin is null || AcceptableMax is not null && IdealMax is null)
        {
            return $"{Criterion}: acceptableMin needs idealMin and acceptableMax needs idealMax (the acceptable bound softens the ideal one on its side).";
        }

        if (IdealMin > IdealMax)
        {
            return $"{Criterion}: idealMin is above idealMax.";
        }

        if (AcceptableMin > IdealMin || AcceptableMax < IdealMax)
        {
            return $"{Criterion}: acceptableMin must be at most idealMin and acceptableMax at least idealMax.";
        }

        return null;
    }
}
