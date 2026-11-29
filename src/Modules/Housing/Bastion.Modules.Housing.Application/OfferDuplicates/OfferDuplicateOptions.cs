using System.ComponentModel.DataAnnotations;

namespace Bastion.Modules.Housing.Application.OfferDuplicates;

// When two offers of one seller list the same flat; the values were chosen on the stored offers (2026-11-29), see
// OfferDuplicateService.
public sealed class OfferDuplicateOptions
{
    public const string Section = "OfferDuplicates";

    // The points of the same flat lie this close (87% of the listed offers have an exact point).
    [Range(0, 1_000)]
    public double MaxDistanceM { get; set; } = 50;

    // Sellers round the area differently from one listing to the next (45 and 45.5 m²).
    [Range(0, 10)]
    public decimal MaxAreaDifferenceM2 { get; set; } = 1;

    // The share of word triples two descriptions have in common (Jaccard). A flat listed again keeps nearly all its text
    // (0.8 or more in 87% of the candidate pairs); different flats of one seller reach it mostly when listed at once.
    [Range(0.1, 1)]
    public double MinDescriptionSimilarity { get; set; } = 0.8;
}
