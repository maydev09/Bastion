namespace Bastion.Modules.Housing.Domain;

// How far an offer's monthly cost can be trusted. Stored as integer in housing.monthly_cost.certainty; never change the
// values.
public enum MonthlyCostCertainty
{
    // The rent is stated (its field or the description) and high enough to hold the building's bills.
    Complete = 1,

    // The rent is estimated from similar offers nearby (RentSource.Estimated).
    Estimated = 2,

    // The rent is 0 or too low to hold heating, water and waste: the tenant pays those, or the admin rent, on top by
    // amounts the offer does not state, so the total is not the whole cost and the offer gets no value-for-money score.
    Incomplete = 3,
}
