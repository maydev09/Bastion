using System.ComponentModel.DataAnnotations;

namespace Bastion.Modules.Housing.Application.ImportPointsOfInterest;

// The job's own settings in [Modules.Housing.Jobs.ImportPointsOfInterest], next to its schedule.
public sealed class ImportPointsOfInterestOptions
{
    public const string Section = "Jobs:ImportPointsOfInterest";

    // The OpenStreetMap extract of Poland (Geofabrik, PBF).
    [Required]
    public Uri ExtractUrl { get; set; } = null!;

    // Where the extract and osmium's output are written while the job runs; relative to the content root.
    [Required]
    public string Directory { get; set; } = "";

    // The osmium command: "osmium" in the image; elsewhere scripts/osmium.sh, which runs the image's own osmium.
    [Required]
    public string Osmium { get; set; } = "osmium";

    // Keeps the downloaded extract and reads it again instead of downloading a new one (development: 2 GB a run).
    public bool KeepExtract { get; set; }

    [Range(1, 1440)]
    public int DownloadTimeoutMinutes { get; set; } = 120;

    // A scheduled run imports only when the newest import is older than this; a run started by hand always imports.
    [Range(1, 365)]
    public int MaxAgeDays { get; set; } = 28;

    // Fewer points of interest mean a broken extract; the stored ones are kept.
    [Range(1, int.MaxValue)]
    public int MinPointsOfInterest { get; set; } = 100_000;

    // OpenStreetMap splits forests into many small pieces (median 0.5 ha); smaller ones are copses, not a forest to walk in.
    [Range(0, 10_000)]
    public double MinForestHectares { get; set; } = 10;

    // Outlines are simplified so that no point moves more than this many metres: distances to an edge stay this accurate
    // while a forest of thousands of points shrinks to a fraction.
    [Range(0, 100)]
    public double SimplifyToleranceM { get; set; } = 10;
}
