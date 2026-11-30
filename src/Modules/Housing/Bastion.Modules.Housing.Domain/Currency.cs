using System.Text.Json.Serialization;

namespace Bastion.Modules.Housing.Domain;

// Stored as integer in housing.offer.price_currency; never change the values.
public enum Currency
{
    [JsonStringEnumMemberName("PLN")]
    Pln = 1,

    // A few offers (about 1 in 4 000) are priced in euro; the money statistics and filters count only PLN.
    [JsonStringEnumMemberName("EUR")]
    Eur = 2,
}
