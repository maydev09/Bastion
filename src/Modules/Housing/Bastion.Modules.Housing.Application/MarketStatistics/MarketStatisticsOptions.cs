using System.ComponentModel.DataAnnotations;

namespace Bastion.Modules.Housing.Application.MarketStatistics;

public sealed class MarketStatisticsOptions
{
    public const string Section = "MarketStatistics";

    // A group with fewer offers counted in the statistics is marked uncertain: its median can move a lot with one offer.
    [Range(1, 1_000)]
    public int MinGroupSize { get; set; } = 30;
}
