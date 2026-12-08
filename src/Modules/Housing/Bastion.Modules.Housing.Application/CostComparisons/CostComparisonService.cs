using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.MonthlyCosts;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.CostComparisons;

// Compares the monthly cost of every listed offer the statistics count with what it is expected to cost, and scores it
// against all of them. Its comparables are the nearest offers (up to Comparables, within MaxDistanceKm) with the same rooms
// (4 and more together) and an area at most MaxAreaRatio times larger or smaller. The expected cost is the PricingModel's for
// its attributes and location, moved by the median of how far its comparables lie from their own expected costs (pulled
// toward none by NeighborPull comparables): what the districts miss within a few hundred meters. The score is the offer's
// place among the compared flats by expected / own cost: 0 the dearest for what it is, 50 typical, 100 the best value.
// Each flat counts once, with its newest listing, as in the statistics: in the model, in the score's scale (an older
// listing is placed on the same scale) and never as a comparable of its own listings.
// Tested on the stored offers (2026-12-07, 24 367 counted, each flat priced without itself): the expected cost misses the
// offer's own by 8.9% (median); the comparables' median cost per m² alone by 10.5%, the median price per m² of the same
// rooms in the offer's place by 18%. 94% of the offers have at least MinComparables comparables.
public sealed class CostComparisonService(ICostComparisonRepository repository, IOptions<CostComparisonOptions> options, TimeProvider time)
{
    private const int MaxRooms = 4;
    private const double KmPerDegree = 111.2;

    // The comparables' median residual counts against this many comparables at zero.
    private const double NeighborPull = 10;

    // In a building without admin rent a rent of at least this much per m² holds the tenant's heating, water and waste bills
    // (2026-12-08: such offers state 344 to 1 000 zł, 9 zł/m² and more); below it the text says the bills come on top
    // (100 to 300 zł, under 6 zł/m², "media według zużycia").
    private const decimal MinBillsPerM2 = 7;

    // Farther first, and of two at the same distance the higher id.
    private static readonly Comparer<(double Km, int OfferId)> FarthestFirst = Comparer<(double Km, int OfferId)>.Create((a, b) => b.CompareTo(a));

    public async Task<CostComparisonResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var calculatedAt = time.GetUtcNow();
        var offers = (await repository.ListInputsAsync(cancellationToken))
            .Select(o => o with { PaysBillsSeparately = PaysBillsSeparately(o) })
            .ToList();
        var newest = offers
            .GroupBy(o => o.FlatId)
            .Select(flat => flat.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.OfferId).First())
            .ToList();
        if (newest.Count == 0)
        {
            await repository.ReplaceAsync([], cancellationToken);
            return new CostComparisonResult(offers.Count, 0);
        }

        var model = PricingModel.Fit(newest);
        if (!model.IsSolved())
        {
            // A sample the model cannot be solved on: the last scores stay, and the run's count of compared offers says 0.
            return new CostComparisonResult(offers.Count, 0);
        }

        // How far each flat's cost lies from its expected cost (ln), for the offers it is a comparable of.
        var residuals = newest.ToDictionary(o => o.OfferId, o => Math.Log((double)o.Total) - model.PredictLogCost(o));
        // The comparables of each room count, by latitude, so the ones near a point are looked for in a narrow band.
        var candidates = newest
            .GroupBy(o => GroupRooms(o.Rooms))
            .ToDictionary(g => g.Key, g => g.Select(o => new Candidate((double)o.Latitude, (double)o.Longitude, (double)o.AreaM2, o))
                .OrderBy(c => c.Latitude).ToArray());

        var compared = new List<Compared>();
        foreach (var offer in offers)
        {
            if (candidates.TryGetValue(GroupRooms(offer.Rooms), out var sameRooms) && FindComparables(offer, sameRooms) is { } nearest)
            {
                var neighbors = nearest.Select(n => residuals[n.Offer.OfferId]).ToList();
                var logExpected = model.PredictLogCost(offer) + CalculateMedian(neighbors) * neighbors.Count / (neighbors.Count + NeighborPull);
                compared.Add(new Compared(offer, nearest, logExpected - Math.Log((double)offer.Total)));
            }
        }

        // The score: how many compared flats (each by its newest listing) have a lower expected / own cost, out of 100.
        var newestIds = newest.Select(o => o.OfferId).ToHashSet();
        var flatValues = compared.Where(c => newestIds.Contains(c.Offer.OfferId)).Select(c => c.Value).Order().ToArray();
        var comparisons = compared
            .Select(c => ToComparison(c, CalculateScore(flatValues, c.Value), calculatedAt))
            .ToList();

        await repository.ReplaceAsync(comparisons, cancellationToken);
        return new CostComparisonResult(offers.Count, comparisons.Count);
    }

    // 0 when no flat has a lower value, 100 when all others have; an older listing above every flat is 100 too.
    private static int CalculateScore(double[] flatValues, double value)
    {
        if (flatValues.Length <= 1)
        {
            return 50;
        }

        var lower = FindFirstAtOrAbove(flatValues, value);
        return Math.Min(100, (int)Math.Round(100.0 * lower / (flatValues.Length - 1)));
    }

    private static CostComparison ToComparison(Compared compared, int score, DateTimeOffset now)
    {
        var offer = compared.Offer;
        var typical = Math.Round(offer.Total * (decimal)Math.Exp(compared.Value), 2, MidpointRounding.AwayFromZero);
        var ownPerM2 = offer.Total / offer.AreaM2;
        return new CostComparison(
            offer.OfferId,
            typical,
            Currency.Pln,
            Math.Round((offer.Total / typical - 1) * 100, 1, MidpointRounding.AwayFromZero),
            score,
            compared.Nearest.Select(n => n.Offer.OfferId).ToList(),
            compared.Nearest.Count(n => n.Offer.Total / n.Offer.AreaM2 < ownPerM2),
            compared.Nearest.Count(n => n.Offer.RentSource == RentSource.Estimated),
            Math.Round((decimal)compared.Nearest[^1].Km, 2, MidpointRounding.AwayFromZero),
            now);
    }

    // The nearest first; null when the offer has fewer than MinComparables.
    private List<(double Km, ComparisonInput Offer)>? FindComparables(ComparisonInput offer, Candidate[] sameRooms)
    {
        var limits = options.Value;
        var lat = (double)offer.Latitude;
        var lon = (double)offer.Longitude;
        var (smallest, largest) = ((double)offer.AreaM2 / (double)limits.MaxAreaRatio, (double)offer.AreaM2 * (double)limits.MaxAreaRatio);
        var kmPerLongitude = KmPerDegree * Math.Cos(lat * Math.PI / 180);
        // The nearest ones found so far, the farthest of them on top, so a nearer one replaces it; offers at the same
        // distance (one building) go by id, so a run picks the same ones as the last.
        var nearestSoFar = new PriorityQueue<ComparisonInput, (double Km, int OfferId)>(limits.Comparables, FarthestFirst);

        // How far north or south a nearer one can still lie: MaxDistanceKm, and once enough are found, the farthest of them.
        double MeasureReachKm() =>
            nearestSoFar.Count == limits.Comparables && nearestSoFar.TryPeek(out _, out var farthest) ? farthest.Km : limits.MaxDistanceKm;

        void Consider(Candidate candidate)
        {
            if (candidate.AreaM2 < smallest || candidate.AreaM2 > largest || candidate.Offer.FlatId == offer.FlatId)
            {
                return;
            }

            var north = (candidate.Latitude - lat) * KmPerDegree;
            var east = (candidate.Longitude - lon) * kmPerLongitude;
            var km = Math.Sqrt(north * north + east * east);
            var other = candidate.Offer;
            if (km > limits.MaxDistanceKm)
            {
                return;
            }

            if (nearestSoFar.Count < limits.Comparables)
            {
                nearestSoFar.Enqueue(other, (km, other.OfferId));
            }
            else if (nearestSoFar.TryPeek(out _, out var farthest) && FarthestFirst.Compare((km, other.OfferId), farthest) > 0)
            {
                nearestSoFar.DequeueEnqueue(other, (km, other.OfferId));
            }
        }

        // From the offer's latitude north, then south, each until the reach: in a city the nearest fill up within a few
        // hundred meters, so the search stops there instead of crossing the whole country's band of latitude.
        var start = FindFirstAtOrAbove(sameRooms, lat);
        for (var i = start; i < sameRooms.Length && (sameRooms[i].Latitude - lat) * KmPerDegree <= MeasureReachKm(); i++)
        {
            Consider(sameRooms[i]);
        }

        for (var i = start - 1; i >= 0 && (lat - sameRooms[i].Latitude) * KmPerDegree <= MeasureReachKm(); i--)
        {
            Consider(sameRooms[i]);
        }

        if (nearestSoFar.Count < limits.MinComparables)
        {
            return null;
        }

        return nearestSoFar.UnorderedItems
            .Select(item => (item.Priority.Km, Offer: item.Element))
            .OrderBy(n => n.Km).ThenBy(n => n.Offer.OfferId)
            .ToList();
    }

    // Whether the tenant pays heating, water and waste outside the monthly cost: a building without admin rent whose rent does
    // not hold them.
    private static bool PaysBillsSeparately(ComparisonInput offer) =>
        RentInDescription.IsWithoutAdminRent(offer.Title, offer.Description) && offer.Rent / offer.AreaM2 < MinBillsPerM2;

    private static int GroupRooms(int rooms) => Math.Min(rooms, MaxRooms);

    // Binary search in the candidates ordered by latitude.
    private static int FindFirstAtOrAbove(Candidate[] candidates, double latitude)
    {
        int low = 0, high = candidates.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (candidates[middle].Latitude < latitude)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // Binary search in values ordered from the lowest.
    private static int FindFirstAtOrAbove(double[] values, double value)
    {
        int low = 0, high = values.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (values[middle] < value)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    private static double CalculateMedian(List<double> values)
    {
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }

    // An offer that may be a comparable, with its point and area as doubles: the search compares them thousands of times per offer.
    private readonly record struct Candidate(double Latitude, double Longitude, double AreaM2, ComparisonInput Offer);

    // An offer with its comparables (the nearest first) and ln(expected / own monthly cost): above 0 it costs less than expected.
    private sealed record Compared(ComparisonInput Offer, List<(double Km, ComparisonInput Offer)> Nearest, double Value);
}
