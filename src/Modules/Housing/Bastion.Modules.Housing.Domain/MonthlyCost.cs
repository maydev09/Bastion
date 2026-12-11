namespace Bastion.Modules.Housing.Domain;

// Table housing.monthly_cost: what an offer costs a month, its price plus the admin rent (Rent, from RentSource), in Currency,
// and how far it can be trusted (Certainty). A rent read from the description keeps the words it came from (RentQuote); an
// estimated one has a RentEstimate. DescriptionTotal is the one monthly total the description states ("łącznie 2 766 zł"),
// with its words (DescriptionTotalQuote): shown next to Total, never used in it, as it often holds utilities or parking.
public sealed record MonthlyCost(
    int OfferId,
    decimal Rent,
    RentSource RentSource,
    MonthlyCostCertainty Certainty,
    decimal Total,
    Currency Currency,
    DateTimeOffset CalculatedAt,
    string? RentQuote = null,
    decimal? DescriptionTotal = null,
    string? DescriptionTotalQuote = null);
