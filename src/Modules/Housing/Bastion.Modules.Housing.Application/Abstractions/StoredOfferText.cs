using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public sealed record StoredOfferText(int Id, Source Source, string Title, string? Description);
