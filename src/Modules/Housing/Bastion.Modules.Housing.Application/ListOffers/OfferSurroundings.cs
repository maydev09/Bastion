namespace Bastion.Modules.Housing.Application.ListOffers;

// The nearest point of interest of each category to the offer's point, from OpenStreetMap as imported at ImportedAt (the
// job's last import; the extract is at most a day older); a category with none within the search radius is missing.
// IsMeasured: false while the offer has not been measured yet (removed before the first import, or right after an
// import or a move of its point, until the recalculation measures it), so an empty Nearest never reads as "nothing nearby".
public sealed record OfferSurroundings(DateTimeOffset? ImportedAt, bool IsMeasured, IReadOnlyList<NearbyPointOfInterest> Nearest);
