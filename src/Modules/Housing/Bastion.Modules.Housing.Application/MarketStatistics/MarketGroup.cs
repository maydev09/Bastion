using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.MarketStatistics;

// One group of the market comparison: what it is, the statistics of its offers and the query that lists them.
public sealed record MarketGroup
{
    // The place, district, size of place, voivodeship, building type or furnished answer (the enum name), the rooms ("2",
    // "4+"), the build years ("1945-1969", "2020 or later") or the floors ("ground floor", "1-3"); null when the offers lack
    // the value: no place, no district, no room count, a place of unknown size, no building type, build year or floor.
    public string? Name { get; init; }

    // The place of a Place or District group.
    public int? PlaceId { get; init; }

    public string? PlaceName { get; init; }

    // The voivodeship of a Voivodeship group, and of the place of a Place or District group.
    public Voivodeship? Voivodeship { get; init; }

    public int? DistrictId { get; init; }

    // A Rooms group: the room count, and whether the group also holds the offers with more rooms ("4+").
    public int? Rooms { get; init; }

    public bool? MoreRooms { get; init; }

    public PlaceSize? PlaceSize { get; init; }

    public BuildingType? BuildingType { get; init; }

    // A BuildYear or Floor group: its range, both ends inclusive; null at an open end (up to 1944, 2020 or later).
    public int? BuildYearMin { get; init; }

    public int? BuildYearMax { get; init; }

    // -1 is the cellar, 0 the ground floor.
    public int? FloorMin { get; init; }

    public int? FloorMax { get; init; }

    public Answer? Furnished { get; init; }

    // Fewer offers counted in the statistics than MarketComparison.MinGroupSize: one offer can move the median a lot.
    public required bool Uncertain { get; init; }

    public required OfferSummary Statistics { get; init; }

    // The /offers query that lists exactly the offers of the group (e.g. "place=12&rooms=2"); null when no filter can
    // express the group (the offers of a place with districts that lie outside any district, offers without the value).
    public string? OffersQuery { get; init; }
}
