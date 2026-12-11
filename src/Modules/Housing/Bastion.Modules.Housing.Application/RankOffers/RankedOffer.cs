using Bastion.Modules.Housing.Application.ListOffers;

namespace Bastion.Modules.Housing.Application.RankOffers;

public sealed record RankedOffer(Attractiveness Attractiveness, OfferListItem Offer);
