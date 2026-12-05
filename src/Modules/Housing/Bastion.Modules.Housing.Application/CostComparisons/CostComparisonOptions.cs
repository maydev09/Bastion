using System.ComponentModel.DataAnnotations;

namespace Bastion.Modules.Housing.Application.CostComparisons;

// Which offers count as similar to an offer (its comparables); the values were chosen on the stored offers (2026-12-02), see
// CostComparisonService.
public sealed class CostComparisonOptions : IValidatableObject
{
    public const string Section = "CostComparisons";

    // The nearest offers with the same rooms and a similar area, at most this many...
    [Range(1, 200)]
    public int Comparables { get; set; } = 20;

    // ...and at least this many, else the offer gets no comparison.
    [Range(1, 200)]
    public int MinComparables { get; set; } = 10;

    // ...at most this far.
    [Range(0.1, 500)]
    public double MaxDistanceKm { get; set; } = 25;

    // A similar area is at most this many times larger or smaller (1.25: 40 to 62.5 m² for 50 m²).
    [Range(1, 10)]
    public decimal MaxAreaRatio { get; set; } = 1.25m;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (MinComparables > Comparables)
        {
            yield return new ValidationResult("MinComparables must not be above Comparables.");
        }
    }
}
