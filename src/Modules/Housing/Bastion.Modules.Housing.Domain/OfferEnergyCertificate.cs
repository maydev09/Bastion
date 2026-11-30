namespace Bastion.Modules.Housing.Domain;

// The energy performance class of the flat's certificate, from A+ (most efficient) to G, or that the flat needs none.
// Stored as integer in housing.offer.energy_certificate; never change the values.
public enum OfferEnergyCertificate
{
    APlus = 1,
    A = 2,
    B = 3,
    BMinus = 4,
    C = 5,
    D = 6,
    E = 7,
    F = 8,
    G = 9,

    // The flat is exempt from having a certificate.
    Exempt = 10,
}
