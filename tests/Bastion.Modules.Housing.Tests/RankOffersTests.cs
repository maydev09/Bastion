using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.RankOffers;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Tests;

public class RankOffersTests
{
    private const int MetropolisMinPopulation = 250_000;

    private static readonly RankingRow Fetched = new() { Id = 1, DetailsFetched = true };

    [TestCase(2800, 100)]
    [TestCase(3000, 100)]
    [TestCase(3150, 50)]
    [TestCase(3300, 0)]
    [TestCase(3600, 0)]
    public void A_range_falls_linearly_from_the_ideal_to_the_acceptable_bound(decimal totalCost, int points)
    {
        var preference = Range(PreferenceCriterion.TotalCostPln, idealMax: 3000, acceptableMax: 3300);

        Assert.That(RankOffersHandler.RateRange(totalCost, preference), Is.EqualTo(points));
    }

    [Test]
    public void Outside_the_ideal_range_without_an_acceptable_bound_gives_nothing()
    {
        var preference = Range(PreferenceCriterion.AreaM2, idealMin: 40);

        Assert.Multiple(() =>
        {
            Assert.That(RankOffersHandler.RateRange(39.5m, preference), Is.EqualTo(0));
            Assert.That(RankOffersHandler.RateRange(40m, preference), Is.EqualTo(100));
        });
    }

    [Test]
    public void An_amenity_is_unknown_until_the_detail_page_is_fetched()
    {
        var balcony = new Preference { Criterion = PreferenceCriterion.Feature, Feature = Feature.Balcony, Importance = PreferenceImportance.Nice };

        var notFetched = Rate(balcony, new RankingRow { Id = 1 });
        var notListed = Rate(balcony, Fetched);
        var listed = Rate(balcony, Fetched with { FeatureIds = [(int)Feature.Balcony] });

        Assert.Multiple(() =>
        {
            Assert.That((notFetched.Points, notFetched.Known), Is.EqualTo((50, false)));
            Assert.That((notListed.Points, notListed.Known), Is.EqualTo((0, true)));
            Assert.That((listed.Points, listed.Known), Is.EqualTo((100, true)));
        });
    }

    [Test]
    public void A_must_amenity_left_unticked_is_unknown_not_a_no()
    {
        var parking = new Preference { Criterion = PreferenceCriterion.Feature, Feature = Feature.Parking, Importance = PreferenceImportance.Must };

        var rating = Rate(parking, Fetched);

        Assert.That((rating.Points, rating.Known), Is.EqualTo((50, false)));
    }

    [Test]
    public void Rather_not_and_must_not_count_not_having_it()
    {
        var groundFloor = Fetched with { Floor = 0 };
        var thirdFloor = Fetched with { Floor = 3 };
        var ratherNotGround = Range(PreferenceCriterion.Floor, idealMax: 0) with { Importance = PreferenceImportance.RatherNot };
        var mustNotAgency = new Preference
        {
            Criterion = PreferenceCriterion.SellerType, SellerTypes = [OfferSellerType.Agency], Importance = PreferenceImportance.MustNot,
        };

        Assert.Multiple(() =>
        {
            Assert.That(Rate(ratherNotGround, groundFloor).Points, Is.EqualTo(0));
            Assert.That(Rate(ratherNotGround, thirdFloor).Points, Is.EqualTo(100));
            Assert.That(Rate(mustNotAgency, Fetched with { SellerType = OfferSellerType.Agency }).Points, Is.EqualTo(0));
            Assert.That(Rate(mustNotAgency, Fetched with { SellerType = OfferSellerType.Private }).Points, Is.EqualTo(100));
            Assert.That(Rate(mustNotAgency, Fetched).Known, Is.False);
        });
    }

    [Test]
    public void An_incomplete_monthly_cost_is_not_known_to_fit_the_budget()
    {
        var budget = Range(PreferenceCriterion.TotalCostPln, idealMax: 3000) with { Importance = PreferenceImportance.Must };

        var rating = Rate(budget, Fetched with { TotalCostPln = 2500m, Certainty = MonthlyCostCertainty.Incomplete });

        Assert.That((rating.Points, rating.Known, rating.Value), Is.EqualTo((50, false, "incomplete")));
    }

    [Test]
    public void An_incomplete_monthly_cost_already_above_the_budget_breaks_it()
    {
        var budget = Range(PreferenceCriterion.TotalCostPln, idealMax: 2500, acceptableMax: 2600) with { Importance = PreferenceImportance.Must };

        var rating = Rate(budget, Fetched with { TotalCostPln = 2700m, Certainty = MonthlyCostCertainty.Incomplete });

        Assert.That((rating.Points, rating.Known), Is.EqualTo((0, true)));
    }

    [Test]
    public void A_distance_from_an_approximate_pin_says_so()
    {
        var row = new RankingRow
        {
            Id = 1, SurroundingsMeasured = true, LocationRadiusM = 500,
            NearestCategoryIds = [(int)PointOfInterestCategory.Park], NearestDistancesM = [320],
        };

        var rating = Rate(Nearest(PointOfInterestCategory.Park, idealMax: 500), row);

        Assert.That(rating.Value, Does.Contain("500"));
    }

    [Test]
    public void A_category_with_nothing_within_the_radius_is_farther_than_any_bound()
    {
        var notMeasured = new RankingRow { Id = 1 };
        var measured = new RankingRow
        {
            Id = 1, SurroundingsMeasured = true, NearestCategoryIds = [(int)PointOfInterestCategory.Supermarket], NearestDistancesM = [400],
        };
        var nearStation = Nearest(PointOfInterestCategory.RailStation, idealMax: 800);
        var farFromWorks = Nearest(PointOfInterestCategory.IndustrialWorks, idealMin: 1000);
        var nearShop = Nearest(PointOfInterestCategory.Supermarket, idealMax: 300, acceptableMax: 500);

        Assert.Multiple(() =>
        {
            Assert.That(Rate(nearStation, notMeasured).Known, Is.False);
            Assert.That((Rate(nearStation, measured).Points, Rate(nearStation, measured).Known), Is.EqualTo((0, true)));
            Assert.That(Rate(farFromWorks, measured).Points, Is.EqualTo(100));
            Assert.That(Rate(nearShop, measured).Points, Is.EqualTo(50));
        });
    }

    [Test]
    public void A_place_that_meets_the_tier_itself_is_at_no_distance_from_it()
    {
        var nearCapital = Range(PreferenceCriterion.CityDistanceKm, idealMax: 20, acceptableMax: 60) with { Tier = NearbyTier.VoivodeshipCapital };
        var capital = new RankingRow
        {
            Id = 1, PlaceLocated = true, PlaceKind = PlaceKind.Town, PlaceRole = PlaceRole.VoivodeshipCapital, Population = 200_000,
            NearbyTierIds = [(int)NearbyTier.Metropolis], NearbyKms = [290m],
        };
        var village = new RankingRow
        {
            Id = 1, PlaceLocated = true, PlaceKind = PlaceKind.Village,
            NearbyTierIds = [(int)NearbyTier.VoivodeshipCapital], NearbyKms = [40m],
        };
        // A village whose nearby places were not computed: not a capital, so its distance is not known.
        var notComputed = village with { NearbyTierIds = [], NearbyKms = [] };

        Assert.Multiple(() =>
        {
            Assert.That(Rate(nearCapital, capital).Points, Is.EqualTo(100));
            Assert.That(Rate(nearCapital, village).Points, Is.EqualTo(50));
            Assert.That(Rate(nearCapital, notComputed).Known, Is.False);
            Assert.That(Rate(nearCapital, new RankingRow { Id = 1 }).Known, Is.False);
        });
    }

    [Test]
    public void A_preference_without_its_target_says_what_is_missing()
    {
        Assert.Multiple(() =>
        {
            Assert.That(new Preference { Criterion = PreferenceCriterion.Feature, Importance = PreferenceImportance.Nice }.FindProblem(), Does.Contain("feature"));
            Assert.That(new Preference { Criterion = PreferenceCriterion.Rooms, Importance = PreferenceImportance.Nice }.FindProblem(), Does.Contain("idealMin"));
            Assert.That(Range(PreferenceCriterion.TotalCostPln, idealMax: 3000, acceptableMax: 2500).FindProblem(), Is.Not.Null);
            Assert.That(Range(PreferenceCriterion.AreaM2, idealMin: 40, acceptableMax: 70).FindProblem(), Does.Contain("acceptableMax needs idealMax"));
            Assert.That(Range(PreferenceCriterion.TotalCostPln, idealMax: 3000, acceptableMax: 3300).FindProblem(), Is.Null);
            Assert.That(Range(PreferenceCriterion.NearestDistanceM, idealMax: 800).FindProblem(), Does.Contain("category"));
            Assert.That(Range(PreferenceCriterion.PointDistanceM, idealMax: 800).FindProblem(), Does.Contain("latitude"));
            // Katowice with latitude and longitude swapped.
            Assert.That((Range(PreferenceCriterion.PointDistanceM, idealMax: 800) with { Latitude = 19.02m, Longitude = 50.26m }).FindProblem(), Does.Contain("Poland"));
            Assert.That((Range(PreferenceCriterion.PointDistanceM, idealMax: 800) with { Latitude = 50.26m, Longitude = 19.02m }).FindProblem(), Is.Null);
            Assert.That((Range(PreferenceCriterion.CityDistanceKm, idealMax: 30) with { Tier = NearbyTier.BigCity }).FindProblem(), Does.Contain("tier"));
            Assert.That(Nearest(PointOfInterestCategory.Park, idealMax: 300).FindProblem(), Is.Null);
        });
    }

    private static PreferenceRating Rate(Preference preference, RankingRow row) =>
        RankOffersHandler.Rate(preference, row, MetropolisMinPopulation);

    private static Preference Nearest(
        PointOfInterestCategory category, decimal? idealMin = null, decimal? idealMax = null, decimal? acceptableMax = null) =>
        Range(PreferenceCriterion.NearestDistanceM, idealMin, idealMax, acceptableMax: acceptableMax) with { Category = category };

    private static Preference Range(
        PreferenceCriterion criterion, decimal? idealMin = null, decimal? idealMax = null, decimal? acceptableMin = null, decimal? acceptableMax = null) =>
        new()
        {
            Criterion = criterion, Importance = PreferenceImportance.Important,
            IdealMin = idealMin, IdealMax = idealMax, AcceptableMin = acceptableMin, AcceptableMax = acceptableMax,
        };
}
