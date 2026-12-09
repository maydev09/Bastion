namespace Bastion.Modules.Housing.Application.Surroundings;

// OfferCount: the offers measured in this run (new or moved ones; all after an import or a restart). NearestCount: the
// nearest points of interest found for them, at most one per offer and category.
public sealed record SurroundingsResult(int OfferCount, int NearestCount);
