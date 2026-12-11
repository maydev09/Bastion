using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.Currencies;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.MonthlyCosts;

// The monthly cost of an offer is its price plus the admin rent, taken in this order (RentSource):
// the amount the description states, when the rent field is missing, nominal, implausible, lower by a tenth or more (the
// field often holds only the admin part, the text the whole charge: "opłaty eksploatacyjne: ok. 550 zł" with 100 zł in the
// field) or above the price (a total or a typo: 3 634 zł for "czynsz najmu 3000 zł, czynsz administracyjny 634 zł"; a field
// above the price is right when the text says nothing else: "700 zł odstępne + 850 zł czynsz do wspólnoty"); else the rent
// field when it is plausible; else the amount the description gives for the rent with utilities ("opłaty administracyjne i
// media 900 zł": what the tenant is told to pay, closer than an estimate of the rent alone); else an amount above the price
// right after its label (low price, higher fees); else the description saying the rent is included or none; else a nominal
// field (0 or 1 zł) counts as no rent; else an estimate from similar offers nearby (RentEstimator).
// Next to it the cost keeps the monthly total the description states (TotalInDescription), never used in it.
// The rent field is never changed. Rates, estimates and amounts read from descriptions are in PLN.
public sealed class MonthlyCostService(
    IMonthlyCostRepository repository, IOptions<MonthlyCostOptions> options, IOptions<CurrencyRateOptions> currencies, TimeProvider time)
{
    // The rates from the listed offers, then the cost of every listed offer with them. A removed offer keeps the cost it had
    // while it was listed (the market of its own time, for statistics over time); one removed before it got a cost gets one
    // now. An offer listed again is saved again, and so gets a new cost.
    public async Task<MonthlyCostResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var samples = await ListRateSamplesAsync(cancellationToken);
        var rates = RentEstimator.CalculateRates(samples, time.GetUtcNow());
        await repository.ReplaceRatesAsync(rates, cancellationToken);

        var calculatedAt = time.GetUtcNow();
        // Everything in PLN: a price in euro gets its monthly cost in PLN too.
        var offers = (await repository.ListInputsAsync(cancellationToken)).Select(o => o.ToPln(currencies.Value)).ToList();
        var (costs, estimates) = CalculateCosts(offers, new RentEstimator(options.Value, rates, samples), calculatedAt);
        await repository.SaveAsync(offers.Select(o => o.OfferId).ToList(), calculatedAt, costs, estimates, cancellationToken);
        return new MonthlyCostResult(
            rates.Count,
            costs.Count(c => c.RentSource == RentSource.Stated),
            costs.Count(c => c.RentSource == RentSource.Nominal),
            costs.Count(c => c.RentSource == RentSource.Description),
            costs.Count(c => c.RentSource == RentSource.Included),
            costs.Count(c => c.RentSource == RentSource.Estimated),
            offers.Count - costs.Count);
    }

    // The offers whose rent the typical rents are made of: listed offers with a plausible rent field in PLN.
    private async Task<List<CostInput>> ListRateSamplesAsync(CancellationToken cancellationToken) =>
        (await repository.ListRateSamplesAsync(cancellationToken)).Select(o => o.ToPln(currencies.Value)).Where(IsRateSample).ToList();

    private (List<MonthlyCost> Costs, List<RentEstimate> Estimates) CalculateCosts(
        IReadOnlyList<CostInput> offers, RentEstimator estimator, DateTimeOffset now)
    {
        var costs = new List<MonthlyCost>();
        var estimates = new List<RentEstimate>();
        foreach (var offer in offers)
        {
            var (cost, estimate) = CalculateCost(offer, estimator, now);
            if (cost is not null)
            {
                costs.Add(AddDescriptionTotal(cost, offer));
            }

            if (estimate is not null)
            {
                estimates.Add(estimate);
            }
        }

        return (costs, estimates);
    }

    // Null without a price, or when the rent needs an estimate that cannot be made. An estimate as high as the price comes
    // from a wrong area (e.g. 5 158 m² for 2 200 zł), so it gives no cost either.
    private (MonthlyCost? Cost, RentEstimate? Estimate) CalculateCost(CostInput offer, RentEstimator estimator, DateTimeOffset now)
    {
        if (offer is not { Price: { } price, PriceCurrency: { } currency })
        {
            return (null, null);
        }

        var stated = offer.RentCurrency == currency ? offer.Rent : null;
        decimal? plausible = stated is { } rent && !IsNominal(rent) && IsPlausible(rent, price, offer.AreaM2) ? rent : null;
        var reading = currency == Currency.Pln ? RentInDescription.Read(offer.Title, offer.Description) : null;
        if (reading is not null
            && PickAmount(reading.Amounts, price, offer.AreaM2) is { } mention
            && (plausible is null || mention.Amount >= plausible * DescriptionOverStated || plausible > price))
        {
            return (CreateCost(offer, mention.Amount, RentSource.Description, price, currency, now, mention.Quote), null);
        }

        if (plausible is { } statedRent)
        {
            return (CreateCost(offer, statedRent, RentSource.Stated, price, currency, now), null);
        }

        if (reading is null)
        {
            return (null, null);
        }

        // Never instead of a plausible field: an offer that names its utilities would look dearer than one silent about them.
        if (PickAmount(reading.AmountsWithUtilities, price, offer.AreaM2) is { } withUtilities)
        {
            return (CreateCost(offer, withUtilities.Amount, RentSource.Description, price, currency, now, withUtilities.Quote), null);
        }

        if (PickAmountAbovePrice([.. reading.Amounts, .. reading.AmountsWithUtilities], price, offer.AreaM2) is { } abovePrice)
        {
            return (CreateCost(offer, abovePrice.Amount, RentSource.Description, price, currency, now, abovePrice.Quote), null);
        }

        if (reading.Included)
        {
            return (CreateCost(offer, 0, RentSource.Included, price, currency, now, reading.IncludedQuote), null);
        }

        // The description says nothing: a 0 or 1 zł is taken as no rent (maintainer's decision; about half of them really are).
        if (stated is { } nominal && IsNominal(nominal))
        {
            return (CreateCost(offer, 0, RentSource.Nominal, price, currency, now), null);
        }

        if (estimator.Calculate(offer) is not { } estimate)
        {
            return (null, null);
        }

        var rentEstimate = Math.Round(estimate.RatePerM2 * offer.AreaM2!.Value, 0, MidpointRounding.AwayFromZero);
        if (rentEstimate >= price)
        {
            return (null, null);
        }

        return (CreateCost(offer, rentEstimate, RentSource.Estimated, price, currency, now), estimate);
    }

    // The one total the description states that is at least the price (a smaller one is the rent or a part: "opłaty
    // eksploatacyjne łącznie 1200 zł"); several different ones (with and without parking, for one or two persons, two
    // flats in one listing) leave it out. An amount equal to the price is kept: the price then holds the rent already
    // ("Odstępne: 1700 zł, Czynsz administracyjny: 450 zł, Łącznie: 2150 zł" with 2 150 zł as the price). Under half the
    // cost's total it is a part, not the whole, and the price is implausible ("razem 200 zł" for parking with a price of
    // 1 zł); a price holding the rent is at least half its price plus the rent.
    private static MonthlyCost AddDescriptionTotal(MonthlyCost cost, CostInput offer)
    {
        if (cost.Currency != Currency.Pln || offer.Price is not { } price)
        {
            return cost;
        }

        var totals = TotalInDescription.Read(offer.Title, offer.Description)
            .Where(t => t.Amount >= price && t.Amount >= cost.Total / 2)
            .ToList();
        return totals.Select(t => t.Amount).Distinct().Count() == 1
            ? cost with { DescriptionTotal = totals[0].Amount, DescriptionTotalQuote = totals[0].Quote }
            : cost;
    }

    private static MonthlyCost CreateCost(
        CostInput offer, decimal rent, RentSource source, decimal price, Currency currency, DateTimeOffset now, string? quote = null) =>
        new(offer.OfferId, rent, source, DetermineCertainty(source, rent, offer.AreaM2), price + rent, currency, now, quote);

    // A stated rent below MinCompleteRentPerM2 leaves the bills or the admin rent out, whatever the reason ("bezczynszowe",
    // "czynsz administracyjny opłaca właściciel" with the tenant paying heating and water, a field of 0 with "+ czynsz" in the
    // text). Without an area only a rent of 0 shows it.
    private static MonthlyCostCertainty DetermineCertainty(RentSource source, decimal rent, decimal? areaM2)
    {
        if (source == RentSource.Estimated)
        {
            return MonthlyCostCertainty.Estimated;
        }

        return rent == 0 || (areaM2 is > 0 && rent / areaM2.Value < MinCompleteRentPerM2)
            ? MonthlyCostCertainty.Incomplete
            : MonthlyCostCertainty.Complete;
    }

    // A rent of at least this much per m² holds the building's heating, water and waste (2026-12-08: buildings without admin
    // rent state 344 to 1 000 zł for them, 9 zł/m² and more, or 100 to 300 zł, under 6 zł/m², with "media według zużycia").
    // Below it the cost is incomplete (2026-12-09: 8% of the offers, but 41% of the scores 98 to 100; of 30 of those read by
    // hand, 11 left bills or the rent out and the rule marks 9).
    private const decimal MinCompleteRentPerM2 = 7;

    // How much higher than a plausible rent field the description's amount must be to replace it; a smaller difference is
    // rounding or an older amount (2026-12-08: 379 of 576 offers whose text states more are less than a tenth above).
    private const decimal DescriptionOverStated = 1.1m;

    // The one plausible amount the description states; two different ones leave the rent unknown. An amount as high as the
    // price is a total with the rent ("łącznie 2 310 zł", "czynsz najmu oraz opłata administracyjna wynoszą 2 049,28 zł").
    private RentInDescription.Mention? PickAmount(IReadOnlyList<RentInDescription.Mention> amounts, decimal price, decimal? areaM2)
    {
        var plausible = amounts.Where(m => m.Amount < price && IsPlausible(m.Amount, price, areaM2)).ToList();
        return plausible.Select(m => m.Amount).Distinct().Count() == 1 ? plausible[0] : null;
    }

    // A low price with higher fees ("odstępne 1500 zł + opłata na rzecz spółdzielni 1530 zł", "cena najmu 950 zł, opłaty
    // administracyjne 1 150 zł"): an amount above the price counts only right after its own label, and only when nothing else
    // gives the rent (2026-12-11: of 7 listed offers estimated instead, 4 like these, all scored 97 to 100; the other 3 were a
    // deposit or a total, read before a label or after a joined one). Amounts below the price that disagree leave the rent
    // unknown: an amount above them is no answer.
    private RentInDescription.Mention? PickAmountAbovePrice(IReadOnlyList<RentInDescription.Mention> amounts, decimal price, decimal? areaM2)
    {
        if (amounts.Any(m => m.Amount < price))
        {
            return null;
        }

        var plausible = amounts.Where(m => m.FollowsLabel && m.Amount > price && IsPlausible(m.Amount, price, areaM2)).ToList();
        return plausible.Select(m => m.Amount).Distinct().Count() == 1 ? plausible[0] : null;
    }

    // A nominal rent (0, 1 zł) says nothing about the rent per m², so it is no sample.
    private bool IsRateSample(CostInput offer) =>
        offer is { Rent: { } rent, RentCurrency: Currency.Pln, AreaM2: > 0 }
        && !IsNominal(rent)
        && IsPlausible(rent, offer.Price, offer.AreaM2);

    private bool IsNominal(decimal rent) => rent < options.Value.NominalRentBelow;

    // Without an area only a rent typed twice (equal to the price) shows.
    private bool IsPlausible(decimal rent, decimal? price, decimal? areaM2)
    {
        if (rent == price)
        {
            return false;
        }

        if (areaM2 is not > 0)
        {
            return true;
        }

        var perM2 = rent / areaM2.Value;
        return perM2 >= options.Value.MinRentPerM2 && perM2 <= options.Value.MaxRentPerM2;
    }
}
