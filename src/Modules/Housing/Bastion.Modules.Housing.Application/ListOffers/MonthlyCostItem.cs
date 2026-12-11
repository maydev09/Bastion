using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// What an offer costs a month: Total = the price plus Rent, in Currency. Not all bills: what the admin rent covers
// (heating, water) differs per building.
public sealed record MonthlyCostItem
{
    public required decimal Total { get; init; }

    public required Currency Currency { get; init; }

    // The admin rent in Total.
    public required decimal Rent { get; init; }

    // Stated: the offer's rent field. Description: the amount the description states (RentQuote), as the field is empty,
    // nominal, implausible or lower by a tenth or more. Included: the description says the rent is in the price or there is none (0). Nominal: the field
    // says 0 or a token 1 zł and the description says nothing, taken as 0. Estimated: none of these (see Estimate).
    public required RentSource RentSource { get; init; }

    // Complete: the rent is stated and holds the building's bills. Estimated: the rent is estimated (RentSource.Estimated).
    // Incomplete: the rent is 0 or too low to hold heating, water and waste, so the tenant pays those or the admin rent on top
    // by amounts the offer does not state; such an offer gets no value-for-money score.
    public required MonthlyCostCertainty Certainty { get; init; }

    // The words of the description the rent was read from (Description, Included).
    public string? RentQuote { get; init; }

    // The monthly total the description states ("Łącznie: 2 766 zł miesięcznie + prąd"), in Currency, and its words. Not
    // part of Total: the seller's total often holds utilities by usage or a parking space. Null when the description states
    // none, or several different ones.
    public decimal? DescriptionTotal { get; init; }

    public string? DescriptionTotalQuote { get; init; }

    // When the cost got its current value. Every collecting run calculates the costs of all listed offers again at its end
    // and writes only those that change, so an older time means the cost has not changed since.
    public required DateTimeOffset CalculatedAt { get; init; }

    // How an estimated rent was made; null for the other sources.
    public RentEstimateItem? Estimate { get; init; }
}
