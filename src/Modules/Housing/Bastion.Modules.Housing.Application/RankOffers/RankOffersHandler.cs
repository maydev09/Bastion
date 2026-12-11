using System.Globalization;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Domain;
using Bastion.Platform.Abstractions;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.RankOffers;

// Ranks offers for one person's preferences, which come with the request and are never saved. The scoring reads only stored
// values (columns, amenities, the monthly cost, the value-for-money score), one row per offer, so all of Poland takes well
// under a second; the full offers are read only for the page shown.
public sealed class RankOffersHandler(IOfferRepository repository, ListOffersHandler offers, IOptions<PlaceSizeOptions> sizes)
{
    public const string Method =
        "Ranks the listed offers that match the filter (each flat once; offers the statistics leave out, such as rooms, parking "
        + "spaces, auctions and prices per person, only when the filter asks for them with countedInStatistics or exclusionReason) "
        + "by attractiveness for the given preferences. Each preference gives an offer 0 to 100 points: an amenity listed on the "
        + "detail page 100, not listed 0 (unknown for Must, as sellers leave amenities unticked); a yes/no attribute Yes 100, No 0; a set of values 100 when the offer's value is in it, "
        + "else 0; a range 100 from idealMin to idealMax, falling linearly to 0 at acceptableMin or acceptableMax (0 outside the "
        + "ideal range without them); Score the value-for-money score itself. RatherNot and MustNot count the opposite (100 minus "
        + "the points). A value the offer does not give (no detail page yet, not stated, no monthly cost or score) is unknown: 50 "
        + "points and known false, worth asking the seller; so is a monthly cost whose certainty is Incomplete (bills or the admin rent "
        + "on top, value incomplete). Must and MustNot drop an offer whose known points are 0 and keep it "
        + "when the value is unknown. score is the weighted mean of the points (Must, Important and MustNot weigh 3, Nice and "
        + "RatherNot 1); coveragePercent the share of the preferences the offer's data answers. Order: score, then coverage, "
        + "then the value-for-money score, then the newest offer. Reads stored values only; nothing is saved.";

    public async Task<OfferRanking> Handle(
        OfferFilter filter, IReadOnlyList<Preference> preferences, PageRequest page, CancellationToken cancellationToken)
    {
        // Rooms, parking spaces and the like are not what a flat seeker ranks, unless the filter asks for them.
        if (!filter.CountedInStatistics && filter.ExclusionReasons.Count == 0)
        {
            filter = filter with { CountedInStatistics = true };
        }

        var placeSizes = filter.PlaceSizes.Distinct().Select(sizes.Value.RangeOf).ToList();
        var rows = await repository.ListRankingRowsAsync(filter, placeSizes, cancellationToken);
        var rated = rows.Select(row => (Row: row, Ratings: preferences.Select(p => Rate(p, row)).ToList())).ToList();
        var ranked = rated
            .Where(r => !r.Ratings.Any(IsBroken))
            .Select(r => (r.Row, Attractiveness: Combine(r.Ratings)))
            .OrderByDescending(r => r.Attractiveness.Score)
            .ThenByDescending(r => r.Attractiveness.CoveragePercent)
            .ThenByDescending(r => r.Row.Score ?? -1)
            .ThenByDescending(r => r.Row.Id)
            .ToList();

        // A page beyond the ranked offers is empty (Offset is a long for very large page numbers).
        var shown = page.Offset < ranked.Count ? ranked.Skip((int)page.Offset).Take(page.PageSize).ToList() : [];
        var shownOffers = (await offers.GetMany(shown.Select(r => r.Row.Id).ToList(), cancellationToken)).ToDictionary(o => o.Id);
        var items = shown.Select(r => new RankedOffer(r.Attractiveness, shownOffers[r.Row.Id])).ToList();
        return new OfferRanking(Method, rows.Count, rows.Count - ranked.Count, ranked.Count, page.Page, page.PageSize, items);
    }

    public static PreferenceRating Rate(Preference preference, RankingRow row)
    {
        (int? Points, string? Value) reading = preference.Criterion switch
        {
            PreferenceCriterion.Feature when !row.DetailsFetched => (null, null),
            PreferenceCriterion.Feature when row.HasFeature(preference.Feature!.Value) => (100, "listed"),
            // Sellers often leave an amenity unticked that the description has (parking in the 2026-12-10 test), so a must
            // does not drop an offer for it: not listed is unknown there, and only counts as a weak no for the softer wishes.
            PreferenceCriterion.Feature when preference.Importance == PreferenceImportance.Must => (null, "not listed"),
            PreferenceCriterion.Feature => (0, "not listed"),
            PreferenceCriterion.Furnished => RateAnswer(row.Furnished),
            PreferenceCriterion.RentToStudents => RateAnswer(row.RentToStudents),
            PreferenceCriterion.BuildingType => RateChoice(row.BuildingType, preference.BuildingTypes),
            PreferenceCriterion.Condition => RateChoice(row.Condition, preference.Conditions),
            PreferenceCriterion.Heating => RateChoice(row.Heating, preference.Heatings),
            PreferenceCriterion.SellerType => RateChoice(row.SellerType, preference.SellerTypes),
            // An incomplete cost is only a part of what the tenant pays, so it is not known to fit the budget.
            PreferenceCriterion.TotalCostPln when row.Certainty == MonthlyCostCertainty.Incomplete => (null, "incomplete"),
            PreferenceCriterion.TotalCostPln => RateRange(row.TotalCostPln, preference),
            PreferenceCriterion.PricePln => RateRange(row.PricePln, preference),
            PreferenceCriterion.AreaM2 => RateRange(row.AreaM2, preference),
            PreferenceCriterion.Rooms => RateRange(row.Rooms, preference),
            PreferenceCriterion.Floor => RateRange(row.Floor, preference),
            PreferenceCriterion.BuildYear => RateRange(row.BuildYear, preference),
            PreferenceCriterion.Score => row.Score is { } score ? (score, score.ToString(CultureInfo.InvariantCulture)) : (null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(preference), preference.Criterion, null),
        };

        var feature = preference.Criterion == PreferenceCriterion.Feature ? preference.Feature : null;
        if (reading.Points is not { } known)
        {
            return new PreferenceRating(preference.Criterion, feature, preference.Importance, reading.Value, 50, Known: false);
        }

        var counted = preference.Importance is PreferenceImportance.RatherNot or PreferenceImportance.MustNot ? 100 - known : known;
        return new PreferenceRating(preference.Criterion, feature, preference.Importance, reading.Value, counted, Known: true);
    }

    // 100 inside the ideal range, falling linearly to 0 at the acceptable bound; 0 beyond it, or outside the ideal range
    // when the preference gives no acceptable bound on that side.
    public static int RateRange(decimal value, Preference preference)
    {
        if (value < preference.IdealMin)
        {
            return RateFall(preference.IdealMin.Value - value, preference.IdealMin.Value - preference.AcceptableMin);
        }

        if (value > preference.IdealMax)
        {
            return RateFall(value - preference.IdealMax.Value, preference.AcceptableMax - preference.IdealMax.Value);
        }

        return 100;
    }

    private static int RateFall(decimal distance, decimal? margin) =>
        margin is { } m && m > 0 && distance < m ? (int)Math.Round(100 * (1 - distance / m), MidpointRounding.AwayFromZero) : 0;

    private static (int?, string?) RateRange(decimal? value, Preference preference) =>
        value is { } v ? (RateRange(v, preference), v.ToString("0.##", CultureInfo.InvariantCulture)) : (null, null);

    private static (int?, string?) RateAnswer(Answer? answer) => answer switch
    {
        Answer.Yes => (100, "Yes"),
        Answer.No => (0, "No"),
        _ => (null, null),
    };

    private static (int?, string?) RateChoice<T>(T? value, IReadOnlyList<T> wanted) where T : struct, Enum =>
        value is { } v ? (wanted.Contains(v) ? 100 : 0, v.ToString()) : (null, null);

    private static bool IsBroken(PreferenceRating rating) =>
        rating is { Importance: PreferenceImportance.Must or PreferenceImportance.MustNot, Known: true, Points: 0 };

    private static Attractiveness Combine(List<PreferenceRating> ratings)
    {
        if (ratings.Count == 0)
        {
            return new Attractiveness(50, 100, ratings);
        }

        var weights = ratings.Sum(r => WeightOf(r.Importance));
        var score = (int)Math.Round((decimal)ratings.Sum(r => WeightOf(r.Importance) * r.Points) / weights, MidpointRounding.AwayFromZero);
        var coverage = (int)Math.Round(100m * ratings.Count(r => r.Known) / ratings.Count, MidpointRounding.AwayFromZero);
        return new Attractiveness(score, coverage, ratings);
    }

    private static int WeightOf(PreferenceImportance importance) => importance switch
    {
        PreferenceImportance.Must or PreferenceImportance.Important or PreferenceImportance.MustNot => 3,
        PreferenceImportance.Nice or PreferenceImportance.RatherNot => 1,
        _ => throw new ArgumentOutOfRangeException(nameof(importance), importance, null),
    };
}
