namespace Bastion.Modules.Housing.Application.MarketStatistics;

// A value across offers: the median, the middle half of the offers between Low and High (the quartiles) and the middle
// 80% between P10 and P90 (a tenth of the offers lies below P10, a tenth above P90). Count: how many offers have the value.
public sealed record Spread
{
    public required decimal P10 { get; init; }

    public required decimal Low { get; init; }

    public required decimal Median { get; init; }

    public required decimal High { get; init; }

    public required decimal P90 { get; init; }

    public required int Count { get; init; }

    // How far the median can be trusted: the median of other offers of the same kind would lie between MedianLow and
    // MedianHigh 95 times in 100 (a distribution-free interval from the order of the values). Null below 6 offers, where
    // no such interval exists.
    public decimal? MedianLow { get; init; }

    public decimal? MedianHigh { get; init; }

    // The farther of MedianLow and MedianHigh from the median, in percent of the median: "±4%".
    public decimal? MedianMarginPercent { get; init; }
}
