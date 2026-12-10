using System.ComponentModel.DataAnnotations;

namespace Bastion.Modules.Housing.Application.Surroundings;

public sealed class SurroundingsOptions
{
    public const string Section = "Surroundings";

    // The nearest point of interest of a category is looked for at most this far; farther ones count as none.
    [Range(1, 100)]
    public int MaxDistanceKm { get; set; } = 10;
}
