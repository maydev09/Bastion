using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.CostComparisons;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Tests;

public class PricingModelTests
{
    // 200 flats of 30 to 90 m² in two districts of one place: 60 zł/m², a lift adds 10%, district 2 adds 20%; small noise.
    private static List<ComparisonInput> CreateMarket()
    {
        var random = new Random(7);
        return Enumerable.Range(1, 200).Select(i =>
        {
            var area = 30 + random.Next(61);
            var lift = i % 2 == 0;
            var district = i % 3 == 0 ? 2 : 1;
            var cost = 60.0 * area * (lift ? 1.1 : 1) * (district == 2 ? 1.2 : 1) * (1 + (random.NextDouble() - 0.5) * 0.04);
            return Flat(i, area, (decimal)cost, lift, district);
        }).ToList();
    }

    private static ComparisonInput Flat(int id, decimal area, decimal total, bool lift, int district) => new()
    {
        OfferId = id,
        FlatId = id,
        Rooms = 2,
        AreaM2 = area,
        Latitude = 52.2m,
        Longitude = 21m,
        Total = total,
        RentSource = RentSource.Stated,
        Certainty = MonthlyCostCertainty.Complete,
        CreatedAt = DateTimeOffset.UnixEpoch,
        Voivodeship = Voivodeship.Mazowieckie,
        PlaceId = 1,
        DistrictId = district,
        Features = lift ? [Feature.Lift] : [],
    };

    [Test]
    public void The_expected_cost_follows_the_attributes_and_the_location()
    {
        var model = PricingModel.Fit(CreateMarket());

        var plain = Math.Exp(model.PredictLogCost(Flat(0, 50m, 1m, lift: false, district: 1)));
        var withLift = Math.Exp(model.PredictLogCost(Flat(0, 50m, 1m, lift: true, district: 1)));
        var dearerDistrict = Math.Exp(model.PredictLogCost(Flat(0, 50m, 1m, lift: false, district: 2)));

        Assert.Multiple(() =>
        {
            Assert.That(plain, Is.EqualTo(3000).Within(3).Percent);
            Assert.That(withLift / plain, Is.EqualTo(1.1).Within(2).Percent);
            // The district's own 20% is pulled a little toward its place, as every location's effect.
            Assert.That(dearerDistrict / plain, Is.EqualTo(1.2).Within(4).Percent);
        });
    }

    [Test]
    public void A_flat_whose_cost_leaves_bills_out_is_expected_to_cost_less()
    {
        // Every fourth flat heats itself with gas and its monthly cost leaves heating out (8% less); every fifth has an
        // incomplete cost (18% less), so the cheaper cost is what such a flat costs, not a bargain.
        var market = CreateMarket().Select(o => o with
        {
            Heating = o.OfferId % 4 == 0 ? Heating.Gas : Heating.District,
            Certainty = o.OfferId % 5 == 0 ? MonthlyCostCertainty.Incomplete : MonthlyCostCertainty.Complete,
            Total = o.Total * (o.OfferId % 4 == 0 ? 0.92m : 1) * (o.OfferId % 5 == 0 ? 0.82m : 1),
        }).ToList();
        var model = PricingModel.Fit(market);
        var plain = Flat(0, 50m, 1m, lift: false, district: 1) with { Heating = Heating.District };

        var expected = Math.Exp(model.PredictLogCost(plain));
        var gasHeated = Math.Exp(model.PredictLogCost(plain with { Heating = Heating.Gas }));
        var incomplete = Math.Exp(model.PredictLogCost(plain with { Certainty = MonthlyCostCertainty.Incomplete }));

        Assert.Multiple(() =>
        {
            Assert.That(gasHeated / expected, Is.EqualTo(0.92).Within(2).Percent);
            Assert.That(incomplete / expected, Is.EqualTo(0.82).Within(3).Percent);
        });
    }

    [Test]
    public void A_few_absurd_prices_do_not_move_the_expected_cost()
    {
        var market = CreateMarket();
        var plain = Math.Exp(PricingModel.Fit(market).PredictLogCost(Flat(0, 50m, 1m, lift: false, district: 1)));
        // A zero too many in five offers.
        var withTypos = market.Select(o => o.OfferId % 40 == 1 ? o with { Total = o.Total * 10 } : o).ToList();

        var withTyposExpected = Math.Exp(PricingModel.Fit(withTypos).PredictLogCost(Flat(0, 50m, 1m, lift: false, district: 1)));

        Assert.That(withTyposExpected / plain, Is.EqualTo(1).Within(2).Percent);
    }
}
