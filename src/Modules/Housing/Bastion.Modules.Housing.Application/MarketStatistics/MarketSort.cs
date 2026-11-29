namespace Bastion.Modules.Housing.Application.MarketStatistics;

// The value the market groups are sorted by: the group's name, its number of offers (excluded ones too), or a median;
// groups without the value come last in both directions.
public enum MarketSort
{
    Offers = 1,
    Name = 2,
    Price = 3,
    PricePerM2 = 4,
    Rent = 5,
    TotalCost = 6,
    AreaM2 = 7,
}
