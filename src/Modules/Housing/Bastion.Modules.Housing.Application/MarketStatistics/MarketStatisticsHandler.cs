using System.Globalization;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.Currencies;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Domain;
using Bastion.Platform.Abstractions;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.MarketStatistics;

// The statistics of the listed offers that match a filter: all of them together (Summarize) or compared across groups
// (CompareGroups). The repository reads one row per offer; every value is computed here, so the HTTP API and the MCP tools
// get the same numbers.
public sealed class MarketStatisticsHandler(
    IOfferRepository repository,
    IOptions<PlaceSizeOptions> sizes,
    IOptions<MarketStatisticsOptions> options,
    IOptions<CurrencyRateOptions> currencies,
    TimeProvider time)
{
    public const string Method =
        "Values are the median and the middle half of the offers (the lower and upper quartile, interpolated linearly), "
        + "with the number of offers that have the value. Only listed offers count. Money is in PLN; the few offers priced in "
        + "euro count at a fixed rate set in the configuration (the average NBP rate of the half year before it was set). Offers excluded from the statistics (rooms, parking spaces, typos, sale or "
        + "token prices, auctions, workers' quarters, prices per m² far outside their group by Tukey's fences) are in count but "
        + "left out of every value; excluded counts them by reason and counted is what is left. rent counts only known admin "
        + "rents (the plausible rent field, or the amount the description states). totalCost is the price plus the admin rent, "
        + "where the rent may be estimated: rentSources says from where (Stated, Description, Included, Nominal, Estimated); "
        + "totalCostPerM2 is that total per m² of area, pricePerM2 the price alone. "
        + "p10 and p90 bound the middle 80% of the offers. medianLow and medianHigh are a 95% interval of the median from the "
        + "order of the values (no distribution assumed): the median of other offers of the same kind would lie in it 95 times "
        + "in 100; medianMarginPercent is its wider half in percent of the median. "
        + "A flat one seller lists more than once (posted twice under the seller's same number, or listed again after the earlier "
        + "offer was removed, with a nearly unchanged description) is one offer, its newest listing, as in the offer list; "
        + "duplicates counts its older listings that are still listed, which count leaves out. daysListed is counted from the portal's first date of the flat's first offer, which sellers keep "
        + "when they renew an offer. A group with fewer counted offers than minGroupSize is uncertain. The same flat listed by "
        + "several agencies is still counted once per listing (about 3-5% of the offers).";

    // The Rooms group that also holds the offers with more rooms.
    private const int MoreRoomsFrom = 4;

    // Build years by the eras of Polish housing: pre-war, post-war, large-panel blocks, the 1990s and 2000s, the 2010s and
    // new builds; null is an open end.
    private static readonly List<(int? Min, int? Max)> BuildYearRanges =
        [(null, 1944), (1945, 1969), (1970, 1989), (1990, 2009), (2010, 2019), (2020, null)];

    // The cellar (-1), the ground floor, low and middle floors and high ones; the portal gives no exact floor above 10.
    private static readonly List<(int? Min, int? Max)> FloorRanges = [(-1, -1), (0, 0), (1, 3), (4, 6), (7, null)];

    private static readonly StringComparer Names = StringComparer.Create(CultureInfo.GetCultureInfo("pl-PL"), ignoreCase: true);

    public async Task<OfferSummary> Summarize(OfferFilter filter, CancellationToken cancellationToken)
    {
        var rows = await ListRowsAsync(filter, cancellationToken);
        return Summarize(rows, time.GetUtcNow());
    }

    public async Task<MarketComparison> CompareGroups(
        OfferFilter filter,
        MarketGroupBy groupBy,
        PageRequest page,
        MarketSort sort,
        SortDirection direction,
        CancellationToken cancellationToken)
    {
        var rows = await ListRowsAsync(filter, cancellationToken);
        var now = time.GetUtcNow();
        // A group of only older listings (the newer listing of their flat lies in another group) has no offer.
        var built = BuildGroups(rows, filter, groupBy, now).Where(g => g.Statistics.Count > 0).ToList();
        var groups = SortGroups(built, groupBy, sort, direction);
        return new MarketComparison
        {
            GroupBy = groupBy,
            MinGroupSize = options.Value.MinGroupSize,
            Method = Method,
            Overall = Summarize(rows, now),
            Groups = new PagedResult<MarketGroup>(
                groups.Skip((int)Math.Min(page.Offset, groups.Count)).Take(page.PageSize).ToList(), page.Page, page.PageSize, groups.Count),
        };
    }

    private async Task<IReadOnlyList<StatisticsRow>> ListRowsAsync(OfferFilter filter, CancellationToken cancellationToken)
    {
        var placeSizes = filter.PlaceSizes.Distinct().Select(sizes.Value.RangeOf).ToList();
        var rows = await repository.ListStatisticsRowsAsync(filter, placeSizes, cancellationToken);
        return rows.Select(r => r.ToPln(currencies.Value)).ToList();
    }

    private List<MarketGroup> BuildGroups(IReadOnlyList<StatisticsRow> rows, OfferFilter filter, MarketGroupBy groupBy, DateTimeOffset now)
    {
        MarketGroup Group(IEnumerable<StatisticsRow> groupRows, OfferFilter? offers)
        {
            var statistics = Summarize(groupRows.ToList(), now);
            return new MarketGroup
            {
                Uncertain = statistics.Counted < options.Value.MinGroupSize,
                Statistics = statistics,
                OffersQuery = offers?.ToQuery(),
            };
        }

        switch (groupBy)
        {
            case MarketGroupBy.Place:
                return rows.GroupBy(r => r.PlaceId).Select(g => Group(g, FilterPlace(filter, g.Key, g)) with
                {
                    Name = g.First().PlaceName,
                    PlaceId = g.Key,
                    PlaceName = g.First().PlaceName,
                    Voivodeship = g.First().Voivodeship,
                }).ToList();

            case MarketGroupBy.District:
                var placesWithDistricts = rows.Where(r => r.DistrictId is not null).Select(r => r.PlaceId).ToHashSet();
                return rows.GroupBy(r => (r.PlaceId, r.DistrictId)).Select(g =>
                {
                    var offers = g.Key.DistrictId is { } districtId
                        // The place stays picked, so the list shows it; the picked district narrows it.
                        ? filter with
                        {
                            Voivodeships = [],
                            PlaceIds = g.Key.PlaceId is { } placeId ? [placeId] : [],
                            WithoutPlace = false,
                            DistrictIds = [districtId],
                            NeighborhoodIds = SelectSeen(filter.NeighborhoodIds, g),
                        }
                        // Outside any district: a place filter lists these offers only when no offer of the place has one.
                        : placesWithDistricts.Contains(g.Key.PlaceId) ? null : FilterPlace(filter, g.Key.PlaceId, g);
                    return Group(g, offers) with
                    {
                        Name = g.First().DistrictName,
                        PlaceId = g.Key.PlaceId,
                        PlaceName = g.First().PlaceName,
                        Voivodeship = g.First().Voivodeship,
                        DistrictId = g.Key.DistrictId,
                    };
                }).ToList();

            case MarketGroupBy.PlaceSize:
                return rows.GroupBy(FindPlaceSize).Select(g => Group(g, g.Key is { } size ? filter with { PlaceSizes = [size] } : null) with
                {
                    Name = g.Key?.ToString(),
                    PlaceSize = g.Key,
                }).ToList();

            case MarketGroupBy.Rooms:
                return rows.GroupBy(r => r.Rooms is { } rooms ? Math.Min(rooms, MoreRoomsFrom) : (int?)null).Select(g =>
                    Group(g, g.Key is { } rooms ? FilterRooms(filter, rooms) : null) with
                    {
                        Name = g.Key is MoreRoomsFrom ? $"{MoreRoomsFrom}+" : g.Key?.ToString(CultureInfo.InvariantCulture),
                        Rooms = g.Key,
                        MoreRooms = g.Key is null ? null : g.Key == MoreRoomsFrom,
                    }).ToList();

            case MarketGroupBy.Voivodeship:
                return rows.GroupBy(r => r.Voivodeship).Select(g => Group(g, FilterVoivodeship(filter, g.Key, g)) with
                {
                    Name = g.Key?.ToString(),
                    Voivodeship = g.Key,
                }).ToList();

            case MarketGroupBy.BuildingType:
                return rows.GroupBy(r => r.BuildingType).Select(g =>
                    Group(g, g.Key is { } type ? filter with { BuildingTypes = [type] } : null) with
                    {
                        Name = g.Key?.ToString(),
                        BuildingType = g.Key,
                    }).ToList();

            case MarketGroupBy.BuildYear:
                return rows.GroupBy(r => FindRange(BuildYearRanges, r.BuildYear)).Select(g =>
                {
                    var offers = g.Key is { } range
                        ? filter with
                        {
                            BuildYearMin = Narrow(filter.BuildYearMin, range.Min, Math.Max),
                            BuildYearMax = Narrow(filter.BuildYearMax, range.Max, Math.Min),
                        }
                        : null;
                    return Group(g, offers) with
                    {
                        Name = g.Key is { } named ? NameBuildYears(named) : null,
                        BuildYearMin = g.Key?.Min,
                        BuildYearMax = g.Key?.Max,
                    };
                }).ToList();

            case MarketGroupBy.Floor:
                return rows.GroupBy(r => FindRange(FloorRanges, r.Floor)).Select(g =>
                {
                    var offers = g.Key is { } range
                        ? filter with
                        {
                            FloorMin = Narrow(filter.FloorMin, range.Min, Math.Max),
                            FloorMax = Narrow(filter.FloorMax, range.Max, Math.Min),
                        }
                        : null;
                    return Group(g, offers) with
                    {
                        Name = g.Key is { } named ? NameFloors(named) : null,
                        FloorMin = g.Key?.Min,
                        FloorMax = g.Key?.Max,
                    };
                }).ToList();

            case MarketGroupBy.Furnished:
                // Null: the details are not fetched yet, which no filter value expresses.
                return rows.GroupBy(r => r.Furnished).Select(g =>
                    Group(g, g.Key is { } answer ? filter with { Furnished = [answer] } : null) with
                    {
                        Name = g.Key?.ToString(),
                        Furnished = g.Key,
                    }).ToList();

            default:
                throw new ArgumentOutOfRangeException(nameof(groupBy), groupBy, null);
        }
    }

    // The range a value falls into; null without the value.
    private static (int? Min, int? Max)? FindRange(List<(int? Min, int? Max)> ranges, int? value)
    {
        if (value is not { } known)
        {
            return null;
        }

        foreach (var range in ranges)
        {
            if ((range.Min is null || known >= range.Min) && (range.Max is null || known <= range.Max))
            {
                return range;
            }
        }

        return null;
    }

    // A group's bound within the filter's own: the tighter of the two, so the group's query lists only its offers.
    private static int? Narrow(int? filterBound, int? groupBound, Func<int, int, int> tighter) =>
        filterBound is { } f && groupBound is { } g ? tighter(f, g) : filterBound ?? groupBound;

    private static string NameBuildYears((int? Min, int? Max) range) => range switch
    {
        (null, { } max) => $"{max} or earlier",
        ({ } min, null) => $"{min} or later",
        _ => $"{range.Min}-{range.Max}",
    };

    private static string NameFloors((int? Min, int? Max) range) => range switch
    {
        (-1, -1) => "cellar",
        (0, 0) => "ground floor",
        ({ } min, null) => $"{min} or higher",
        _ => $"{range.Min}-{range.Max}",
    };

    private PlaceSize? FindPlaceSize(StatisticsRow row) =>
        row.Population is { } population ? sizes.Value.Of(row.PlaceKind, population) : null;

    // The filter narrowed to one place (or to the offers without a place), keeping the districts picked in it.
    private static OfferFilter FilterPlace(OfferFilter filter, int? placeId, IEnumerable<StatisticsRow> rows) => placeId is { } id
        ? filter with
        {
            Voivodeships = [],
            PlaceIds = [id],
            WithoutPlace = false,
            DistrictIds = SelectSeen(filter.DistrictIds, rows),
            NeighborhoodIds = SelectSeen(filter.NeighborhoodIds, rows),
        }
        : FilterWithoutPlace(filter);

    private static OfferFilter FilterWithoutPlace(OfferFilter filter) =>
        filter with { Voivodeships = [], PlaceIds = [], DistrictIds = [], NeighborhoodIds = [], WithoutPlace = true };

    // A voivodeship the filter picked (or no location at all) is the whole voivodeship; otherwise the filter picked places
    // and districts in it, and the group keeps those.
    private static OfferFilter FilterVoivodeship(OfferFilter filter, Voivodeship? voivodeship, IEnumerable<StatisticsRow> rows)
    {
        if (voivodeship is not { } picked)
        {
            return FilterWithoutPlace(filter);
        }

        var noLocation = filter.Voivodeships.Count == 0 && filter.PlaceIds.Count == 0 && filter.DistrictIds.Count == 0
            && filter.NeighborhoodIds.Count == 0;
        if (noLocation || filter.Voivodeships.Contains(picked))
        {
            return filter with { Voivodeships = [picked], PlaceIds = [], DistrictIds = [], NeighborhoodIds = [], WithoutPlace = false };
        }

        var places = rows.Select(r => r.PlaceId).ToHashSet();
        return filter with
        {
            Voivodeships = [],
            PlaceIds = filter.PlaceIds.Where(id => places.Contains(id)).ToList(),
            DistrictIds = SelectSeen(filter.DistrictIds, rows),
            NeighborhoodIds = SelectSeen(filter.NeighborhoodIds, rows),
            WithoutPlace = false,
        };
    }

    // "4+" holds the offers with at least 4 rooms that the filter's own room counts let in.
    private static OfferFilter FilterRooms(OfferFilter filter, int rooms)
    {
        if (rooms < MoreRoomsFrom)
        {
            return filter with { Rooms = [rooms], RoomsMin = null };
        }

        var largerRooms = filter.Rooms.Where(r => r >= MoreRoomsFrom).ToList();
        return filter.Rooms.Count > 0 && filter.RoomsMin is null
            ? filter with { Rooms = largerRooms }
            : filter with { Rooms = largerRooms, RoomsMin = Math.Max(MoreRoomsFrom, filter.RoomsMin ?? MoreRoomsFrom) };
    }

    // The picked districts or neighborhoods that the group's offers lie in.
    private static List<int> SelectSeen(IReadOnlyList<int> picked, IEnumerable<StatisticsRow> rows)
    {
        var seen = rows.SelectMany(r => new[] { r.DistrictId, r.NeighborhoodId }).ToHashSet();
        return picked.Where(id => seen.Contains(id)).ToList();
    }

    private static List<MarketGroup> SortGroups(List<MarketGroup> groups, MarketGroupBy groupBy, MarketSort sort, SortDirection direction)
    {
        // Groups with an order of their own keep it, since the UI shows them by translated names: ranges by their start
        // ("1945-1969" before "2020 or later", the cellar before the ground floor), sizes of place from the smallest,
        // building types and answers in the order of their enums.
        Func<MarketGroup, int>? orderOf = groupBy switch
        {
            MarketGroupBy.BuildYear => g => g.BuildYearMin ?? int.MinValue,
            MarketGroupBy.Floor => g => g.FloorMin ?? int.MinValue,
            MarketGroupBy.PlaceSize => g => (int)g.PlaceSize!.Value,
            MarketGroupBy.BuildingType => g => (int)g.BuildingType!.Value,
            MarketGroupBy.Furnished => g => (int)g.Furnished!.Value,
            _ => null,
        };
        if (sort == MarketSort.Name && orderOf is not null)
        {
            var ordered = groups.Where(g => g.Name is not null);
            var sortedByOrder = direction == SortDirection.Ascending ? ordered.OrderBy(orderOf) : ordered.OrderByDescending(orderOf);
            return [.. sortedByOrder, .. groups.Where(g => g.Name is null)];
        }

        if (sort == MarketSort.Name)
        {
            var named = groups.Where(g => g.Name is not null);
            var sortedByName = direction == SortDirection.Ascending
                ? named.OrderBy(g => g.Name, Names).ThenBy(g => g.PlaceName, Names)
                : named.OrderByDescending(g => g.Name, Names).ThenByDescending(g => g.PlaceName, Names);
            return [.. sortedByName, .. groups.Where(g => g.Name is null)];
        }

        Func<MarketGroup, decimal?> valueOf = sort switch
        {
            MarketSort.Offers => g => g.Statistics.Count,
            MarketSort.Price => g => g.Statistics.Price?.Median,
            MarketSort.PricePerM2 => g => g.Statistics.PricePerM2?.Median,
            MarketSort.Rent => g => g.Statistics.Rent?.Median,
            MarketSort.TotalCost => g => g.Statistics.TotalCost?.Median,
            MarketSort.AreaM2 => g => g.Statistics.AreaM2?.Median,
            _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, null),
        };
        var withValue = groups.Where(g => valueOf(g) is not null);
        var sorted = direction == SortDirection.Ascending ? withValue.OrderBy(valueOf) : withValue.OrderByDescending(valueOf);
        return [.. sorted.ThenByDescending(g => g.Statistics.Count).ThenBy(g => g.Name is null).ThenBy(g => g.Name, Names), .. groups.Where(g => valueOf(g) is null)];
    }

    private static OfferSummary Summarize(IReadOnlyList<StatisticsRow> rows, DateTimeOffset now)
    {
        // A flat listed more than once is one offer, its newest listing, as in the offer list.
        var offers = rows.Where(r => !r.IsOlderListing).ToList();
        var counted = offers.Where(r => r.ExclusionReason is null).ToList();
        var priced = counted.Where(r => r.PriceCurrency == OfferFilter.PriceCurrency).ToList();
        var costs = counted.Where(r => r.CostCurrency == OfferFilter.PriceCurrency && r.TotalCost is not null).ToList();
        return new OfferSummary
        {
            Count = offers.Count,
            Counted = counted.Count,
            Excluded = offers.Where(r => r.ExclusionReason is not null)
                .GroupBy(r => r.ExclusionReason!.Value)
                .ToDictionary(g => g.Key, g => g.Count()),
            Duplicates = rows.Count - offers.Count,
            Price = ComputeSpread(priced.Select(r => r.Price)),
            PricePerM2 = ComputeSpread(priced.Select(r => r.AreaM2 > 0 ? r.Price / r.AreaM2 : null)),
            Rent = ComputeSpread(costs.Where(r => r.RentSource is RentSource.Stated or RentSource.Description).Select(r => r.Rent)),
            TotalCost = ComputeSpread(costs.Select(r => r.TotalCost)),
            TotalCostPerM2 = ComputeSpread(costs.Select(r => r.AreaM2 > 0 ? r.TotalCost / r.AreaM2 : null)),
            RentSources = costs.GroupBy(r => r.RentSource!.Value).ToDictionary(g => g.Key, g => g.Count()),
            AreaM2 = ComputeSpread(counted.Select(r => r.AreaM2)),
            DaysListed = ComputeSpread(counted.Select(r => (decimal?)(decimal)(now - r.ListedSince).TotalDays)),
        };
    }

    // The quantiles as PostgreSQL's percentile_cont computes them: linear interpolation between the two nearest values.
    private static Spread? ComputeSpread(IEnumerable<decimal?> values)
    {
        var sorted = values.Where(v => v is not null).Select(v => v!.Value).Order().ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        decimal ComputeQuantile(decimal fraction)
        {
            var position = fraction * (sorted.Count - 1);
            var below = (int)Math.Floor(position);
            var above = Math.Min(below + 1, sorted.Count - 1);
            return Math.Round(sorted[below] + (position - below) * (sorted[above] - sorted[below]), 2);
        }

        var median = ComputeQuantile(0.5m);
        var rank = FindMedianRank(sorted.Count);
        decimal? medianLow = rank > 0 ? Math.Round(sorted[rank - 1], 2) : null;
        decimal? medianHigh = rank > 0 ? Math.Round(sorted[^rank], 2) : null;
        return new Spread
        {
            P10 = ComputeQuantile(0.1m),
            Low = ComputeQuantile(0.25m),
            Median = median,
            High = ComputeQuantile(0.75m),
            P90 = ComputeQuantile(0.9m),
            Count = sorted.Count,
            MedianLow = medianLow,
            MedianHigh = medianHigh,
            MedianMarginPercent = medianLow is { } low && medianHigh is { } high && median > 0
                ? Math.Round(Math.Max(median - low, high - median) / median * 100, 1)
                : null,
        };
    }

    // The 95% interval of a median without assuming any distribution: from the k-th lowest to the k-th highest of n values,
    // where k is the largest rank with P(Binomial(n, 1/2) < k) <= 2.5%. 0 when n is too small (below 6) for any such k.
    // The binomial probabilities are summed in logarithms, so a large n does not underflow.
    private static int FindMedianRank(int n)
    {
        var logProbability = n * Math.Log(0.5);
        var cumulative = 0.0;
        for (var k = 0; k < n; k++)
        {
            cumulative += Math.Exp(logProbability);
            if (cumulative > 0.025)
            {
                return k;
            }

            logProbability += Math.Log((double)(n - k) / (k + 1));
        }

        return 0;
    }
}
