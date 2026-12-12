namespace Bastion.Modules.Housing.Application.RankOffers;

// How one offer meets one preference: Points 0 to 100 after the importance (RatherNot and MustNot count not having it);
// Known false when the offer does not say, which scores 50 and is worth asking the seller about. Feature, Category and Tier
// repeat what the preference is about.
public sealed record PreferenceRating(
    PreferenceCriterion Criterion,
    Domain.Feature? Feature,
    Domain.PointOfInterestCategory? Category,
    Domain.NearbyTier? Tier,
    PreferenceImportance Importance,
    string? Value,
    int Points,
    bool Known);
