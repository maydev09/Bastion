using Bastion.Modules.Housing.Application.Abstractions;

namespace Bastion.Modules.Housing.Application.ImportPointsOfInterest;

public sealed record ImportPointsOfInterestOutcome(ImportPointsOfInterestResult? Result, Failure? Failure);
