using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// A change of an offer (housing.offer_change) with its old and new title and description; all null for a field that did
// not change.
public sealed record StoredChangeText(
    int Id, Source Source, string? OldTitle, string? NewTitle, string? OldDescription, string? NewDescription);
