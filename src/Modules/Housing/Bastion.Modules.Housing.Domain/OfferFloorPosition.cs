namespace Bastion.Modules.Housing.Domain;

// Where the flat lies when the portal gives no floor number (housing.offer.floor is then null).
// Stored as integer in housing.offer.floor_position; never change the values.
public enum OfferFloorPosition
{
    // Above the 10th floor; the portal gives no exact number there.
    AboveTenth = 1,

    // Under the roof, at a floor the portal does not number.
    Attic = 2,
}
