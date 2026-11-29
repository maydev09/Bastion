namespace Bastion.Modules.Housing.Domain;

// Who lists an offer. Stored as integer in housing.offer.seller_type; never change the values.
public enum OfferSellerType
{
    Agency = 1,
    Private = 2,
    Developer = 3,
}
