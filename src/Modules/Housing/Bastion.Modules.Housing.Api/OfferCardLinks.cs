using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Platform.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Bastion.Modules.Housing.Api;

// The link to an offer's card in the Bastion UI, on the address the request came to (the UI and the API share it), so a
// person can open the card from an answer and go on from there to the portal.
public static class OfferCardLinks
{
    public static OfferListItem AddCardUrl(OfferListItem offer, HttpRequest request) =>
        offer with { CardUrl = $"{request.Scheme}://{request.Host}{request.PathBase}/housing/offers/{offer.Id}" };

    public static PagedResult<OfferListItem> AddCardUrls(PagedResult<OfferListItem> offers, HttpRequest request) =>
        offers with { Items = offers.Items.Select(o => AddCardUrl(o, request)).ToList() };
}
