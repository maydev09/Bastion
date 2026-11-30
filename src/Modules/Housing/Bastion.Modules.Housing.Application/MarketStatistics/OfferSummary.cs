using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.MarketStatistics;

// What the offers of a filter typically cost and offer; a value no offer has is null.
// Money is in PLN: an offer priced in euro counts at the fixed rate (CurrencyRateOptions). Excluded offers (rooms, parking spaces, typos, see
// StatisticsExclusionReason) are left out of every value; Count includes them. A flat listed more than once (see
// OfferDuplicateReason) is one offer, its newest listing, as in the offer list; Duplicates counts its older listings.
public sealed record OfferSummary
{
    public required int Count { get; init; }

    // The offers the values are computed from: Count without the excluded ones.
    public required int Counted { get; init; }

    // The offers of Count the values leave out, by reason; a reason no offer has is missing.
    public required IReadOnlyDictionary<StatisticsExclusionReason, int> Excluded { get; init; }

    // Older listings of the flats of Count that are still listed: not in Count, a newer listing of the flat stands for them.
    public required int Duplicates { get; init; }

    public Spread? Price { get; init; }

    public Spread? PricePerM2 { get; init; }

    // The admin rent of the offers whose rent is known: a plausible rent field, or an amount the description states.
    // Estimates, implausible values and offers without a rent (0, included) are left out.
    public Spread? Rent { get; init; }

    // The price plus the admin rent of the offers with a monthly cost (see OfferListItem.TotalCost).
    public Spread? TotalCost { get; init; }

    // TotalCost per m² of area, of the same offers that have an area.
    public Spread? TotalCostPerM2 { get; init; }

    // The offers in TotalCost by where their rent comes from (see OfferListItem.RentSource); a source no offer has is missing.
    public required IReadOnlyDictionary<RentSource, int> RentSources { get; init; }

    public Spread? AreaM2 { get; init; }

    // How many days the flats have been listed so far, from the portal's date of the flat's first offer (or ours when the
    // portal gives none): a flat listed again keeps the days of its earlier listings.
    public Spread? DaysListed { get; init; }
}
