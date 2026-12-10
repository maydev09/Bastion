namespace Bastion.Modules.Housing.Application.Abstractions;

// A listed offer's point, from which its surroundings are measured.
public sealed record OfferPoint(int OfferId, decimal Latitude, decimal Longitude);
