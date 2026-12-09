using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.CostComparisons;

// Compares the monthly cost of every listed offer the statistics count with what it is expected to cost, and scores it
// against all of them. Its comparables are the nearest offers (up to Comparables, within MaxDistanceKm) with the same rooms
// (4 and more together) and an area at most MaxAreaRatio times larger or smaller. The expected cost is the PricingModel's for
// its attributes and location, moved by the median of how far its comparables lie from their own expected costs (pulled
// toward none by NeighborPull comparables): what the districts miss within a few hundred meters. The score is the offer's
// place among the compared flats by expected / own cost: 0 the dearest for what it is, 50 typical, 100 the best value.
// Every offer with a complete cost gets one; with fewer comparables the expected cost is less sure, so the score is pulled
// toward 50 (WeighValue) and is approximate below ReliableComparables. Without that pull, unsure ones filled the top.
// Each flat counts once, with its newest listing, as in the statistics: in the model, in the score's scale (an older
// listing is placed on the same scale) and never as a comparable of its own listings. An offer whose cost is incomplete
// (MonthlyCostCertainty) is in the model, which learns what such costs leave out, but gets no score and is no comparable:
// how much it leaves out is not known, and such offers filled the top of the score (2026-12-09: 41% of the scores 98 to
// 100); a valuation of low confidence is not given.
// Tested on the stored offers (2026-12-07, 24 367 counted, each flat priced without itself): the expected cost misses the
// offer's own by 8.9% (median); the comparables' median cost per m² alone by 10.5%, the median price per m² of the same
// rooms in the offer's place by 18%. 94% of the offers have at least ReliableComparables comparables.
public sealed class CostComparisonService(ICostComparisonRepository repository, IOptions<CostComparisonOptions> options, TimeProvider time)
{
    // Below this many comparables the score is approximate.
    public const int ReliableComparables = 10;

    private const int MaxRooms = 4;
    private const double KmPerDegree = 111.2;

    // The comparables' median residual counts against this many comparables at zero.
    private const double NeighborPull = 10;

    // Farther first, and of two at the same distance the higher id.
    private static readonly Comparer<(double Km, int OfferId)> FarthestFirst = Comparer<(double Km, int OfferId)>.Create((a, b) => b.CompareTo(a));

    public async Task<CostComparisonResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var calculatedAt = time.GetUtcNow();
        var offers = await repository.ListInputsAsync(cancellationToken);
        var newest = offers
            .GroupBy(o => o.FlatId)
            .Select(flat => flat.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.OfferId).First())
            .ToList();
        if (newest.Count == 0)
        {
            await repository.ReplaceAsync([], cancellationToken);
            return new CostComparisonResult(offers.Count, 0, 0, 0);
        }

        var model = PricingModel.Fit(newest);
        if (!model.IsSolved())
        {
            // A sample the model cannot be solved on: the last scores stay, and the run's count of compared offers says 0.
            return new CostComparisonResult(offers.Count, 0, 0, 0);
        }

        // How far each flat's cost lies from its expected cost (ln), for the offers it is a comparable of.
        var residuals = newest.ToDictionary(o => o.OfferId, o => Math.Log((double)o.Total) - model.PredictLogCost(o));
        // The comparables of each room count, by latitude, so the ones near a point are looked for in a narrow band.
        var candidates = newest
            .Where(o => o.Certainty != MonthlyCostCertainty.Incomplete)
            .GroupBy(o => GroupRooms(o.Rooms))
            .ToDictionary(g => g.Key, g => g.Select(o => new Candidate((double)o.Latitude, (double)o.Longitude, (double)o.AreaM2, o))
                .OrderBy(c => c.Latitude).ToArray());

        var compared = new List<Compared>();
        var incomplete = 0;
        foreach (var offer in offers)
        {
            if (offer.Certainty == MonthlyCostCertainty.Incomplete)
            {
                incomplete++;
                continue;
            }

            var nearest = candidates.TryGetValue(GroupRooms(offer.Rooms), out var sameRooms) ? FindComparables(offer, sameRooms) : [];
            var neighbors = nearest.Select(n => residuals[n.Offer.OfferId]).ToList();
            var shift = neighbors.Count == 0 ? 0 : CalculateMedian(neighbors) * neighbors.Count / (neighbors.Count + NeighborPull);
            var logExpected = model.PredictLogCost(offer) + shift - FindModelBias(nearest.Count);
            compared.Add(new Compared(offer, nearest, logExpected - Math.Log((double)offer.Total)));
        }

        // The score: how many compared flats (each by its newest listing) have a lower weighed expected / own cost, out of 100.
        var newestIds = newest.Select(o => o.OfferId).ToHashSet();
        var flatValues = compared.Where(c => newestIds.Contains(c.Offer.OfferId)).Select(WeighValue).Order().ToArray();
        var comparisons = compared
            .Select(c => ToComparison(c, CalculateScore(flatValues, WeighValue(c)), calculatedAt))
            .ToList();

        await repository.ReplaceAsync(comparisons, cancellationToken);
        var approximate = compared.Count(c => c.Nearest.Count < ReliableComparables);
        return new CostComparisonResult(offers.Count, comparisons.Count, approximate, incomplete);
    }

    // How much of an offer's difference from its expected cost the score counts, and how much the model overrates the
    // expected cost (ln), by its number of comparables. Measured on the stored offers (2026-12-09, each flat priced by a model
    // fit without it, 10 folds): the expected cost misses by 8.7% (median) with 20 comparables, 10.5% with 10 to 14, 12.3%
    // with 5 to 9, 14.2% with 1 to 4 and 19.3% with none, and with few the model overrates it (by 16% with none: unusual
    // flats, small places pulled toward their region), so those flats looked cheap; 25% of those without comparables scored
    // 98 or more. The weight is how much more the differences spread than with 20 comparables ((spread at 20 / spread)²): with
    // it every group averages a score of 50 and flats with fewer than 10 comparables are 1% of the scores 98 to 100. The
    // groups assume CostComparisonOptions.Comparables = 20.
    private static double WeighValue(Compared compared) => compared.Nearest.Count switch
    {
        0 => 0.35 * compared.Value,
        < 5 => 0.44 * compared.Value,
        < 10 => 0.57 * compared.Value,
        < 15 => 0.66 * compared.Value,
        < 20 => 0.74 * compared.Value,
        _ => compared.Value,
    };

    private static double FindModelBias(int comparables) => comparables switch
    {
        0 => 0.150,
        < 5 => 0.058,
        < 10 => 0.022,
        < 15 => 0.027,
        < 20 => 0.012,
        _ => 0,
    };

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
            compared.Nearest.Count == 0 ? 0 : Math.Round((decimal)compared.Nearest[^1].Km, 2, MidpointRounding.AwayFromZero),
            now);
    }

    // The nearest first; none when no similar offer lies within MaxDistanceKm.
    private List<(double Km, ComparisonInput Offer)> FindComparables(ComparisonInput offer, Candidate[] sameRooms)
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

        return nearestSoFar.UnorderedItems
            .Select(item => (item.Priority.Km, Offer: item.Element))
            .OrderBy(n => n.Km).ThenBy(n => n.Offer.OfferId)
            .ToList();
    }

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
