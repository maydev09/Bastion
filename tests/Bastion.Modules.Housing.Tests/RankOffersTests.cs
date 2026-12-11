using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.RankOffers;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Tests;

public class RankOffersTests
{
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

        var notFetched = RankOffersHandler.Rate(balcony, new RankingRow { Id = 1 });
        var notListed = RankOffersHandler.Rate(balcony, Fetched);
        var listed = RankOffersHandler.Rate(balcony, Fetched with { FeatureIds = [(int)Feature.Balcony] });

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

        var rating = RankOffersHandler.Rate(parking, Fetched);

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
            Assert.That(RankOffersHandler.Rate(ratherNotGround, groundFloor).Points, Is.EqualTo(0));
            Assert.That(RankOffersHandler.Rate(ratherNotGround, thirdFloor).Points, Is.EqualTo(100));
            Assert.That(RankOffersHandler.Rate(mustNotAgency, Fetched with { SellerType = OfferSellerType.Agency }).Points, Is.EqualTo(0));
            Assert.That(RankOffersHandler.Rate(mustNotAgency, Fetched with { SellerType = OfferSellerType.Private }).Points, Is.EqualTo(100));
            Assert.That(RankOffersHandler.Rate(mustNotAgency, Fetched).Known, Is.False);
        });
    }

    [Test]
    public void An_incomplete_monthly_cost_is_not_known_to_fit_the_budget()
    {
        var budget = Range(PreferenceCriterion.TotalCostPln, idealMax: 3000) with { Importance = PreferenceImportance.Must };

        var rating = RankOffersHandler.Rate(budget, Fetched with { TotalCostPln = 2500m, Certainty = MonthlyCostCertainty.Incomplete });

        Assert.That((rating.Points, rating.Known, rating.Value), Is.EqualTo((50, false, "incomplete")));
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
        });
    }

    private static Preference Range(
        PreferenceCriterion criterion, decimal? idealMin = null, decimal? idealMax = null, decimal? acceptableMin = null, decimal? acceptableMax = null) =>
        new()
        {
            Criterion = criterion, Importance = PreferenceImportance.Important,
            IdealMin = idealMin, IdealMax = idealMax, AcceptableMin = acceptableMin, AcceptableMax = acceptableMax,
        };
}
