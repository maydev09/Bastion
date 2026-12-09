namespace Bastion.Modules.Housing.Application.ListOffers;

// The nearest point of interest of each category to the offer's point, from OpenStreetMap as imported at ImportedAt (the
// job's last import; the extract is at most a day older); a category with none within the search radius is missing.
public sealed record OfferSurroundings(DateTimeOffset? ImportedAt, IReadOnlyList<NearbyPointOfInterest> Nearest);
