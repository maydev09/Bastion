using System.Net;
using System.Text.RegularExpressions;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.OfferDuplicates;

// Finds the offers that list a flat an earlier offer of the same seller already lists. Rules from the stored offers
// (2026-11-29, 31 685 offers): offers of one seller in the same place, with the same rooms and floor, nearly the same area
// and points close together are the candidates. Listed at the same time they are mostly different flats of one building
// with one template text (an agency's units "2." and "3."), told apart by the seller's own number: the same number is the
// same flat posted twice. When the earlier one was removed before the later one came, it is the flat listed again, under a
// new number at agencies; then only a nearly unchanged description tells. A removed offer is listed again by one offer:
// two that come while it is gone and are listed at the same time are units with one template text, and neither joins it.
// Different sellers are not matched: each agency writes its own text, and the numbers alone do not tell their flats from
// the neighbors.
public sealed partial class OfferDuplicateService(IOfferDuplicateRepository repository, IOptions<OfferDuplicateOptions> options, TimeProvider time)
{
    public async Task<OfferDuplicateResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var calculatedAt = time.GetUtcNow();
        var offers = await repository.ListInputsAsync(cancellationToken);
        var candidates = FindCandidates(offers);
        var relists = candidates.Where(c => IsRelist(c.Earlier, c.Later) && !HaveSameReference(c.Earlier, c.Later)).ToList();
        var descriptions = await repository.ListDescriptionsAsync(
            relists.SelectMany(c => new[] { c.Earlier.OfferId, c.Later.OfferId }).Distinct().ToList(), cancellationToken);

        var links = candidates.Where(c => HaveSameReference(c.Earlier, c.Later))
            .Select(c => (c.Earlier, c.Later, OfferDuplicateReason.SameReference))
            .ToList();
        var similar = relists
            .Where(c => descriptions.TryGetValue(c.Earlier.OfferId, out var before) && descriptions.TryGetValue(c.Later.OfferId, out var after)
                && MeasureSimilarity(before, after) >= options.Value.MinDescriptionSimilarity)
            .ToList();
        foreach (var (earlier, later) in similar)
        {
            // Other offers that seem to list the same earlier offer again, or that this one seems to list again; one under the
            // same reference is the same flat posted twice, no rival.
            var otherLaters = similar.Where(c => c.Earlier.OfferId == earlier.OfferId && c.Later.OfferId != later.OfferId)
                .Select(c => c.Later).Where(o => !HaveSameReference(o, later));
            var otherEarliers = similar.Where(c => c.Later.OfferId == later.OfferId && c.Earlier.OfferId != earlier.OfferId)
                .Select(c => c.Earlier).Where(o => !HaveSameReference(o, earlier));
            if (!otherLaters.Any(o => AreListedTogether(o, later)) && !otherEarliers.Any(o => AreListedTogether(o, earlier)))
            {
                links.Add((earlier, later, OfferDuplicateReason.SimilarDescription));
            }
        }

        var duplicates = BuildDuplicates(links, calculatedAt);
        await repository.ReplaceAsync(duplicates, cancellationToken);
        return new OfferDuplicateResult(
            offers.Count, duplicates.Select(d => d.FirstOfferId).Distinct().Count(), duplicates.CountBy(d => d.Reason).ToDictionary());
    }

    // Pairs of offers of one seller that may be one flat, the one first seen first. A group is sorted by area, so each offer
    // is compared only with the next ones up to MaxAreaDifferenceM2 larger: a big agency's history stays cheap.
    private List<(DuplicateInput Earlier, DuplicateInput Later)> FindCandidates(IReadOnlyList<DuplicateInput> offers)
    {
        var limits = options.Value;
        var pairs = new List<(DuplicateInput, DuplicateInput)>();
        foreach (var group in offers.GroupBy(o => (o.SellerId, o.PlaceId, o.Rooms)))
        {
            var byArea = group.OrderBy(o => o.AreaM2).ToList();
            for (var i = 0; i < byArea.Count; i++)
            {
                for (var j = i + 1; j < byArea.Count && byArea[j].AreaM2 - byArea[i].AreaM2 <= limits.MaxAreaDifferenceM2; j++)
                {
                    var (a, b) = (byArea[i], byArea[j]);
                    if ((a.Floor is null || b.Floor is null || a.Floor == b.Floor) && MeasureDistanceM(a, b) <= limits.MaxDistanceM)
                    {
                        pairs.Add(IsSeenBefore(a, b) ? (a, b) : (b, a));
                    }
                }
            }
        }

        return pairs;
    }

    private static bool IsSeenBefore(DuplicateInput a, DuplicateInput b) =>
        a.CreatedAt < b.CreatedAt || (a.CreatedAt == b.CreatedAt && a.OfferId < b.OfferId);

    private static bool HaveSameReference(DuplicateInput earlier, DuplicateInput later) =>
        earlier.SellerReference is { } reference
        && string.Equals(reference, later.SellerReference, StringComparison.OrdinalIgnoreCase);

    // The earlier offer was last seen (RemovedAt) before the later one came: no scan saw both. An old listing taken off on
    // the day the new one came still counts, as the nightly scan did not see it again.
    private static bool IsRelist(DuplicateInput earlier, DuplicateInput later) =>
        earlier.RemovedAt is { } removedAt && removedAt <= later.CreatedAt;

    private static bool AreListedTogether(DuplicateInput a, DuplicateInput b) =>
        a.CreatedAt < (b.RemovedAt ?? DateTimeOffset.MaxValue) && b.CreatedAt < (a.RemovedAt ?? DateTimeOffset.MaxValue);

    // The offers linked to each other, directly or through others, are one flat. Its first offer (first seen) gets no row;
    // every other one gets the strongest reason (SameReference before SimilarDescription) of the links that join it to an
    // earlier offer, or of its other links when it has none.
    private static List<OfferDuplicate> BuildDuplicates(
        List<(DuplicateInput Earlier, DuplicateInput Later, OfferDuplicateReason Reason)> links, DateTimeOffset calculatedAt)
    {
        var linked = new Dictionary<int, List<DuplicateInput>>();
        var joinReasons = new Dictionary<int, OfferDuplicateReason>();
        var otherReasons = new Dictionary<int, OfferDuplicateReason>();
        foreach (var (earlier, later, reason) in links)
        {
            AddLink(earlier, later, reason, otherReasons);
            AddLink(later, earlier, reason, joinReasons);
        }

        void AddLink(DuplicateInput offer, DuplicateInput other, OfferDuplicateReason reason, Dictionary<int, OfferDuplicateReason> reasons)
        {
            linked.TryAdd(offer.OfferId, []);
            linked[offer.OfferId].Add(other);
            reasons[offer.OfferId] = reasons.TryGetValue(offer.OfferId, out var known) && known < reason ? known : reason;
        }

        // Each flat is walked from one of its offers along the links.
        var duplicates = new List<OfferDuplicate>();
        var visited = new HashSet<int>();
        foreach (var (start, _, _) in links)
        {
            if (!visited.Add(start.OfferId))
            {
                continue;
            }

            var flat = new List<DuplicateInput>();
            var toVisit = new Queue<DuplicateInput>([start]);
            while (toVisit.TryDequeue(out var offer))
            {
                flat.Add(offer);
                foreach (var other in linked[offer.OfferId].Where(o => visited.Add(o.OfferId)))
                {
                    toVisit.Enqueue(other);
                }
            }

            var first = flat.OrderBy(o => o.CreatedAt).ThenBy(o => o.OfferId).First();
            duplicates.AddRange(flat.Where(o => o.OfferId != first.OfferId)
                .Select(o => new OfferDuplicate(
                    o.OfferId, first.OfferId, joinReasons.TryGetValue(o.OfferId, out var reason) ? reason : otherReasons[o.OfferId], calculatedAt)));
        }

        return duplicates;
    }

    // Haversine on the Earth's mean radius.
    private static double MeasureDistanceM(DuplicateInput a, DuplicateInput b)
    {
        const double earthRadiusM = 6_371_000;
        var (lat1, lat2) = (ToRadians(a.Latitude), ToRadians(b.Latitude));
        var dLat = lat2 - lat1;
        var dLon = ToRadians(b.Longitude) - ToRadians(a.Longitude);
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(lat1) * Math.Cos(lat2) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * earthRadiusM * Math.Asin(Math.Sqrt(h));
    }

    private static double ToRadians(decimal degrees) => (double)degrees * Math.PI / 180;

    // The share of word triples (lowercase, markup left out) the two texts have in common, from 0 to 1.
    private static double MeasureSimilarity(string a, string b)
    {
        var (first, second) = (ReadTriples(a), ReadTriples(b));
        var union = first.Union(second).Count();
        return union == 0 ? 0 : (double)first.Intersect(second).Count() / union;
    }

    private static HashSet<string> ReadTriples(string text)
    {
        var words = Words().Matches(WebUtility.HtmlDecode(Tags().Replace(text, " ")).ToLowerInvariant()).Select(m => m.Value).ToList();
        return Enumerable.Range(0, Math.Max(0, words.Count - 2)).Select(i => $"{words[i]} {words[i + 1]} {words[i + 2]}").ToHashSet();
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Words();
}
