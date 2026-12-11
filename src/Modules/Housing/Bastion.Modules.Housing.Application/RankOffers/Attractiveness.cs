namespace Bastion.Modules.Housing.Application.RankOffers;

// How well an offer fits the person's preferences: Score 0 to 100 is the weighted mean of the points; CoveragePercent how
// many of the preferences the offer's data answers; Breakdown one rating per preference, in the order given.
public sealed record Attractiveness(int Score, int CoveragePercent, IReadOnlyList<PreferenceRating> Breakdown);
