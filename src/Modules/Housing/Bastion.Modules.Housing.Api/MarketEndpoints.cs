using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Platform.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Bastion.Modules.Housing.Api;

public static class MarketEndpoints
{
    public const string CompareGroupsSummary =
        "Compares the listed offers that match the filters across groups: places, districts, sizes of place, rooms (1, 2, 3, 4+), "
        + "voivodeships, building types, build-year ranges, floor ranges or furnished. Each group has its number of offers and, "
        + "for the price, price per m², admin rent, total monthly cost (price plus admin rent) and area (PLN, m²), the median "
        + "with its 95% interval, the middle half (quartiles) and the middle 80% (p10-p90); overall is all the offers together. "
        + "A group with fewer counted offers than minGroupSize is uncertain. offersQuery is the /offers query that lists exactly "
        + "the offers of a group. method says how the values are computed and what they leave out. "
        + "The filter keys are the same as for /offers.";

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/market/groups", async (
            MarketStatisticsHandler handler,
            CancellationToken cancellationToken,
            [AsParameters] OfferFilterQuery filter,
            [Description("What the offers are grouped by.")] MarketGroupBy groupBy = MarketGroupBy.Place,
            [Range(1, int.MaxValue)] int page = 1,
            [Range(1, PageRequest.MaxPageSize)] int pageSize = PageRequest.DefaultPageSize,
            [Description("Offers: the number of offers; Name: the group's name; the others: the group's median.")] MarketSort sort = MarketSort.Offers,
            SortDirection direction = SortDirection.Descending) =>
            TypedResults.Ok(await handler.CompareGroups(
                filter.ToFilter(), groupBy, new PageRequest(page, pageSize), sort, direction, cancellationToken)))
        .WithName("CompareHousingMarketGroups")
        .WithSummary(CompareGroupsSummary);
    }
}
