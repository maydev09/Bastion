using Bastion.Platform.Abstractions;

namespace Bastion.Modules.Housing.Application.MarketStatistics;

// The offers of a filter compared across groups (places, districts, rooms, ...), with all of them together in Overall.
public sealed record MarketComparison
{
    public required MarketGroupBy GroupBy { get; init; }

    // A group with fewer offers counted in the statistics is uncertain.
    public required int MinGroupSize { get; init; }

    // How the values are computed and what they leave out, in words.
    public required string Method { get; init; }

    public required OfferSummary Overall { get; init; }

    public required PagedResult<MarketGroup> Groups { get; init; }
}
