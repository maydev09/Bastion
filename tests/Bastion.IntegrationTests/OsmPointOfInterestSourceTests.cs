using System.Net;
using System.Text;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;
using Bastion.Modules.Housing.Domain;
using Bastion.Modules.Housing.Infrastructure.Osm;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Bastion.IntegrationTests;

// Runs the real osmium through scripts/osmium.sh (Docker, the image's own version) on a made-up extract; no
// OpenStreetMap data is committed.
public class OsmPointOfInterestSourceTests
{
    private static readonly Uri ExtractUrl = new("https://download.example.test/europe/poland-latest.osm");

    // Around 52°N 21°E: 0.0036° of latitude is about 400 m, 0.00584° of longitude too. Nodes first, then ways, each by id,
    // as osmium expects.
    private const string Extract = """
        <?xml version="1.0" encoding="UTF-8"?>
        <osm version="0.6" generator="test">
          <node id="1" lat="52.0000" lon="21.0000" version="1">
            <tag k="shop" v="supermarket"/><tag k="name" v="Lidl"/>
          </node>
          <node id="2" lat="52.0010" lon="21.0010" version="1">
            <tag k="amenity" v="parcel_locker"/><tag k="brand" v="Paczkomat InPost"/>
          </node>
          <node id="3" lat="52.0020" lon="21.0020" version="1">
            <tag k="amenity" v="parcel_locker"/><tag k="brand" v="DHL BOX 24/7"/>
          </node>
          <node id="4" lat="52.0030" lon="21.0030" version="1">
            <tag k="amenity" v="parking"/><tag k="access" v="private"/>
          </node>
          <node id="5" lat="52.0040" lon="21.0040" version="1">
            <tag k="leisure" v="swimming_pool"/>
          </node>
          <node id="11" lat="52.0100" lon="21.0000" version="1"/>
          <node id="12" lat="52.0100" lon="21.00584" version="1"/>
          <node id="13" lat="52.0136" lon="21.00584" version="1"/>
          <node id="14" lat="52.0136" lon="21.0000" version="1"/>
          <node id="21" lat="52.0200" lon="21.0000" version="1"/>
          <node id="22" lat="52.0200" lon="21.00073" version="1"/>
          <node id="23" lat="52.02045" lon="21.00073" version="1"/>
          <node id="24" lat="52.02045" lon="21.0000" version="1"/>
          <node id="31" lat="52.0300" lon="21.0000" version="1"/>
          <node id="32" lat="52.0300" lon="21.0100" version="1"/>
          <way id="100" version="1">
            <nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="14"/><nd ref="11"/>
            <tag k="landuse" v="forest"/><tag k="name" v="Las Testowy"/>
          </way>
          <way id="200" version="1">
            <nd ref="21"/><nd ref="22"/><nd ref="23"/><nd ref="24"/><nd ref="21"/>
            <tag k="natural" v="wood"/>
          </way>
          <way id="300" version="1">
            <nd ref="31"/><nd ref="32"/>
            <tag k="leisure" v="park"/>
          </way>
        </osm>
        """;

    private string _directory = "";

    [SetUp]
    public void CreateDirectory() =>
        // Inside the repository: scripts/osmium.sh mounts only the repository into its container.
        _directory = Directory.CreateDirectory(Path.Combine(TestContext.CurrentContext.WorkDirectory, $"osm-{Guid.NewGuid():N}")).FullName;

    [TearDown]
    public void DeleteDirectory() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task Reads_our_categories_and_leaves_out_the_rest()
    {
        var source = CreateSource(new ExtractHandler(HttpStatusCode.OK, Extract));

        var fetch = await source.FetchAsync(CancellationToken.None);
        var points = new List<ParsedPointOfInterest>();
        await using (var extract = fetch.Extract!)
        {
            await foreach (var point in extract.ReadAsync(CancellationToken.None))
            {
                points.Add(point);
            }
        }

        Assert.Multiple(() =>
        {
            Assert.That(fetch.Failure, Is.Null);
            // Left out: the DHL locker, the private car park, the unnamed (garden) pool, the 0.2 ha copse, and the park
            // whose outline is not closed (no area can be built from it).
            Assert.That(points.Select(p => (p.Category, p.Name, p.OsmElement)), Is.EquivalentTo(new[]
            {
                (PointOfInterestCategory.Supermarket, (string?)"Lidl", "node/1"),
                (PointOfInterestCategory.ParcelLocker, null, "node/2"),
                (PointOfInterestCategory.Forest, "Las Testowy", "way/100"),
            }));
            // The forest keeps its whole outline for the database to measure.
            Assert.That(points.Single(p => p.Category == PointOfInterestCategory.Forest).GeoJson, Does.Contain("Polygon"));
            Assert.That(Directory.GetFiles(_directory), Is.Empty, "the extract and osmium's output are deleted");
        });
    }

    [Test]
    public async Task A_failed_download_gives_no_points()
    {
        var source = CreateSource(new ExtractHandler(HttpStatusCode.NotFound, ""));

        var fetch = await source.FetchAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(fetch.Failure?.Code, Is.EqualTo(OsmPointOfInterestSource.Unavailable));
            Assert.That(fetch.Extract, Is.Null);
            Assert.That(Directory.GetFiles(_directory), Is.Empty);
        });
    }

    [Test]
    public async Task An_extract_osmium_cannot_read_gives_no_points()
    {
        var source = CreateSource(new ExtractHandler(HttpStatusCode.OK, "<html>Service unavailable</html>"));

        var fetch = await source.FetchAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(fetch.Failure?.Code, Is.EqualTo(OsmPointOfInterestSource.Failed));
            Assert.That(fetch.Extract, Is.Null);
            Assert.That(Directory.GetFiles(_directory), Is.Empty);
        });
    }

    private OsmPointOfInterestSource CreateSource(HttpMessageHandler handler)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_directory);
        var options = new ImportPointsOfInterestOptions
        {
            ExtractUrl = ExtractUrl,
            Directory = ".",
            Osmium = Path.Combine(FindRepository(), "scripts", "osmium.sh"),
        };
        return new OsmPointOfInterestSource(
            new HttpClient(handler), Options.Create(options), environment, NullLogger<OsmPointOfInterestSource>.Instance);
    }

    private static string FindRepository()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.WorkDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Bastion.slnx")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The repository root was not found.");
        }

        return directory.FullName;
    }

    private sealed class ExtractHandler(HttpStatusCode status, string content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(content, Encoding.UTF8) });
    }
}
