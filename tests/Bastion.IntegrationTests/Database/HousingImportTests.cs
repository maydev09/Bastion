using System.Net;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bastion.BuildingBlocks.Scraping;
using Bastion.BuildingBlocks.Jobs;
using Bastion.Host;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.FetchDetails;
using Bastion.Modules.Housing.Application.ImportOffers;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.ListPlaces;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Application.ReparseOffers;
using Bastion.Modules.Housing.Domain;
using Bastion.Modules.Housing.Infrastructure.Osm;
using Bastion.Modules.Housing.Infrastructure.OtoDom;
using Bastion.Platform.Abstractions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Npgsql;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ZstdSharp;

namespace Bastion.IntegrationTests.Database;

public class HousingImportTests
{
    private const string Import = "/api/housing/jobs/ImportNewOffers";
    private const string Scan = "/api/housing/jobs/SyncAllOffers";
    private const string ImportPlaces = "/api/housing/jobs/ImportPlaces";
    private const string LinkPlaces = "/api/housing/jobs/LinkPlaces";
    private const string Reparse = "/api/housing/jobs/ReparseOffers";
    private const string RecalculateDerivedData = "/api/housing/jobs/RecalculateDerivedData";
    private const string ImportPointsOfInterest = "/api/housing/jobs/ImportPointsOfInterest";
    private const string AnonymizeStoredData = "/api/housing/jobs/AnonymizeStoredData";

    private const string WarszawaKey = "mazowieckie/warszawa/warszawa/warszawa";
    private const string GoscicinoKey = "pomorskie/wejherowski/gmina-wiejska--wejherowo/goscicino";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly ParsedOffer Small = new("1", "Small apartment", new Uri("https://www.otodom.pl/pl/oferta/small-ID1"), PropertyType.Apartment, Transaction.Rent, At(12), 2200m, Currency.Pln, 30m, 1);
    private static readonly ParsedOffer Medium = new("3", "Medium apartment", new Uri("https://www.otodom.pl/pl/oferta/medium-ID3"), PropertyType.Apartment, Transaction.Rent, At(11), 3000m, Currency.Pln, 50m, 2);
    private static readonly ParsedOffer Large = new("2", "Large apartment", new Uri("https://www.otodom.pl/pl/oferta/large-ID2"), PropertyType.Apartment, Transaction.Rent, At(10), 4100m, Currency.Pln, 72.5m, 3);

    private static readonly Place Warszawa = new("0918123", "Warszawa", Voivodeship.Mazowieckie, null, null, PlaceKind.Town, PlaceRole.VoivodeshipCapital, 1_863_056, 2021, PlaceSource.Wikidata, 52.2297m, 21.0122m);
    private static readonly Place Goscicino = new("0176503", "Gościcino", Voivodeship.Pomorskie, "wejherowski", "Wejherowo", PlaceKind.Village, null, 6_134, 2021, PlaceSource.Wikidata, 54.6011m, 18.2369m);

    // Around the Warszawa offer point (52.2297, 21.0122): Lidl about 300 m north (0.0027° of latitude), another supermarket
    // 2.2 km north, and a forest whose west edge runs about 198 m east (0.0029° of longitude at 52°N), its far side 2 km away.
    private static readonly ParsedPointOfInterest Lidl = new(
        PointOfInterestCategory.Supermarket, "Lidl", "node/1", """{"type":"Point","coordinates":[21.0122,52.2324]}""");
    private static readonly ParsedPointOfInterest FarSupermarket = new(
        PointOfInterestCategory.Supermarket, "Far", "node/2", """{"type":"Point","coordinates":[21.0122,52.2500]}""");
    private static readonly ParsedPointOfInterest Forest = new(
        PointOfInterestCategory.Forest,
        null,
        "way/3",
        """{"type":"Polygon","coordinates":[[[21.0151,52.2200],[21.0450,52.2200],[21.0450,52.2400],[21.0151,52.2400],[21.0151,52.2200]]]}""");

    private FakeOfferSource _source = new();
    private IPlaceSource _places = Substitute.For<IPlaceSource>();
    private IPointOfInterestSource _pointsOfInterest = Substitute.For<IPointOfInterestSource>();
    private string _rawPath = "";

    [SetUp]
    public async Task ClearData()
    {
        _source = new FakeOfferSource();
        _places = Substitute.For<IPlaceSource>();
        _places.FetchAsync(Arg.Any<CancellationToken>()).Returns(new PlaceFetchResult([Warszawa, Goscicino]));
        _pointsOfInterest = Substitute.For<IPointOfInterestSource>();
        _pointsOfInterest.FetchAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new PointOfInterestFetchResult(new ListExtract([Lidl, FarSupermarket, Forest])));
        _rawPath = Directory.CreateTempSubdirectory("bastion-raw-").FullName;
        await Sql("DELETE FROM housing.job_run; DELETE FROM housing.offer; DELETE FROM housing.raw_capture; DELETE FROM housing.rent_rate; DELETE FROM housing.price_fence; DELETE FROM housing.place; DELETE FROM housing.point_of_interest;");
    }

    [TearDown]
    public void DeleteRawFiles() => Directory.Delete(_rawPath, recursive: true);

    [Test]
    public async Task Importing_twice_stores_each_offer_once()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];

        var first = await RunImport(client);
        var second = await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That((first.Added, first.Updated, first.Unchanged), Is.EqualTo((2, 0, 0)));
            Assert.That((second.Added, second.Updated, second.Unchanged), Is.EqualTo((0, 0, 2)));
            Assert.That(list!.TotalCount, Is.EqualTo(2));
            Assert.That(list.Items.Select(o => o.Title), Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
        });
    }

    [Test]
    public async Task Stored_offers_are_linked_to_imported_places_by_their_own_job()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small with { LocationKey = WarszawaKey }, Medium with { LocationKey = "podlaskie/moniecki/krypno/krypno-koscielne" }, Large with { LocationKey = GoscicinoKey }]];
        await RunImport(client);
        var before = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        var first = await JobRuns.Run(client, ImportPlaces);
        var second = await JobRuns.Run(client, ImportPlaces);
        var afterImport = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);
        var link = await JobRuns.Run(client, LinkPlaces);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);
        var small = list!.Items.Single(o => o.Title == "Small apartment");

        Assert.Multiple(() =>
        {
            Assert.That(before!.Items.Select(o => o.PlaceName), Is.All.Null);
            Assert.That(first.Summary!.Counts, Is.EquivalentTo(new Dictionary<string, long>
            {
                ["places"] = 2, ["added"] = 2, ["updated"] = 0,
            }));
            Assert.That(afterImport!.Items.Select(o => o.PlaceName), Is.All.Null, "importing places links no stored offer");
            Assert.That(link.Summary!.Counts, Is.EquivalentTo(new Dictionary<string, long>
            {
                ["linkedOffers"] = 2, ["unlinkedOffers"] = 1,
            }));
            Assert.That((second.Summary!.Counts["added"], second.Summary.Counts["updated"]), Is.EqualTo((0, 0)));
            Assert.That(list.Items.Select(o => (o.Title, o.PlaceName)), Is.EquivalentTo(new[]
            {
                ("Small apartment", "Warszawa"), ("Medium apartment", null), ("Large apartment", "Gościcino"),
            }));
            Assert.That((small.PlaceKind, small.PlaceSize, small.PlaceRole, small.Voivodeship, small.Population, small.PopulationYear),
                Is.EqualTo(((PlaceKind?)PlaceKind.Town, (PlaceSize?)PlaceSize.Metropolis, (PlaceRole?)PlaceRole.VoivodeshipCapital,
                    (Voivodeship?)Voivodeship.Mazowieckie, (int?)1_863_056, (int?)2021)));
        });
    }

    [Test]
    public async Task Offers_imported_after_the_places_get_their_place_at_once()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[Large with { LocationKey = GoscicinoKey }]];

        await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        var offer = list!.Items.Single();
        var detail = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{offer.Id}", Json);
        var missing = await client.GetAsync(new Uri($"/api/housing/offers/{offer.Id + 1000}", UriKind.Relative));

        Assert.Multiple(() =>
        {
            Assert.That((offer.PlaceName, offer.County), Is.EqualTo(("Gościcino", "wejherowski")));
            Assert.That((detail!.PlaceName, detail.PlaceSize), Is.EqualTo(("Gościcino", (PlaceSize?)PlaceSize.VeryLargeVillage)));
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
            Assert.That(offer.Nearby.Select(n => (n.Tier, n.Name)), Is.EqualTo(new[]
            {
                (NearbyTier.Town, "Warszawa"), (NearbyTier.CountySeat, "Warszawa"),
                (NearbyTier.VoivodeshipCapital, "Warszawa"), (NearbyTier.Metropolis, "Warszawa"),
            }));
            Assert.That(offer.Nearby[0].Km, Is.InRange(300m, 340m));
        });
    }

    [Test]
    public async Task Stored_offer_gets_its_location_without_counting_as_changed()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[Large]];
        await RunImport(client);

        _source.Pages = [[Large with { LocationKey = GoscicinoKey }]];
        var result = await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That((result.Added, result.Updated, result.Unchanged), Is.EqualTo((0, 0, 1)));
            Assert.That(list!.Items.Single().PlaceName, Is.EqualTo("Gościcino"));
        });
    }

    [Test]
    public async Task Offer_card_shows_the_nearest_place_of_each_category_to_its_edge()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(client);

        var run = await JobRuns.Run(client, ImportPointsOfInterest);
        var card = await GetCardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That(run.Summary!.Counts["pointsOfInterest"], Is.EqualTo(3));
            Assert.That(card.Surroundings!.ImportedAt, Is.EqualTo(run.FinishedAt).Within(TimeSpan.FromSeconds(1)));
            Assert.That(card.Surroundings.IsMeasured, Is.True);
            Assert.That(card.Surroundings.Nearest.Select(n => (n.Category, n.Name, n.OsmElement)), Is.EqualTo(new[]
            {
                (PointOfInterestCategory.Forest, (string?)null, "way/3"),
                (PointOfInterestCategory.Supermarket, "Lidl", "node/1"),
            }));
            Assert.That(card.Surroundings.Nearest.Select(n => n.DistanceM), Is.EqualTo(new[] { 198, 300 }).Within(2));
        });
    }

    [Test]
    public async Task A_shape_the_database_cannot_read_is_skipped_and_the_rest_imported()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(client);
        var broken = new ParsedPointOfInterest(PointOfInterestCategory.Park, "Broken", "way/9", """{"type":"Polygon","coordinates":"x"}""");
        _pointsOfInterest.FetchAsync(Arg.Any<CancellationToken>())
            .Returns(_ => new PointOfInterestFetchResult(new ListExtract([Lidl, broken, Forest])));

        var run = await JobRuns.Run(client, ImportPointsOfInterest);
        var card = await GetCardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That((run.Summary!.Counts["pointsOfInterest"], run.Summary.Counts["skipped"]), Is.EqualTo((2L, 1L)));
            Assert.That(card.Surroundings!.Nearest.Select(n => n.Name), Does.Contain("Lidl"));
        });
    }

    [Test]
    public async Task Offer_without_measured_surroundings_says_so_instead_of_nothing_nearby()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPointsOfInterest);
        // No details yet, so no point to measure from.
        _source.Pages = [[Small]];

        await RunImport(client);
        var card = await GetCardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(card.Surroundings!.IsMeasured, Is.False);
            Assert.That(card.Surroundings.Nearest, Is.Empty);
        });
    }

    [Test]
    public async Task Recalculation_during_an_import_of_points_of_interest_waits_for_it()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(client);
        await JobRuns.Run(client, ImportPointsOfInterest);
        var extract = new HeldExtract([Lidl, FarSupermarket, Forest]);
        _pointsOfInterest.FetchAsync(Arg.Any<CancellationToken>()).Returns(_ => new PointOfInterestFetchResult(extract));

        var import = await JobRuns.Start(client, ImportPointsOfInterest);
        await extract.Held.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var recalculation = await JobRuns.Start(client, RecalculateDerivedData);
        await Task.Delay(500);
        var waiting = await client.GetFromJsonAsync<LatestJobRun>($"{RecalculateDerivedData}/runs/latest", Json);
        extract.Release.SetResult();
        var imported = await JobRuns.WaitForFinish(client, ImportPointsOfInterest, import.Id);
        var recalculated = await JobRuns.WaitForFinish(client, RecalculateDerivedData, recalculation.Id);
        var card = await GetCardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(waiting!.Run!.FinishedAt, Is.Null, "the recalculation waits while the import holds the lock");
            Assert.That((imported.Status, recalculated.Status), Is.EqualTo((JobRunStatus.Succeeded, JobRunStatus.Succeeded)));
            Assert.That(card.Surroundings!.Nearest.Select(n => n.Name), Does.Contain("Lidl"));
        });
    }

    [Test]
    public async Task New_offer_gets_its_surroundings_in_the_run_that_imports_it()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPointsOfInterest);
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);

        await RunImport(client);
        var card = await GetCardAsync(client);

        Assert.That(card.Surroundings!.Nearest.Select(n => n.Name), Does.Contain("Lidl"));
    }

    [Test]
    public async Task Offer_whose_point_moves_is_measured_again_from_the_new_point()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(client);
        await JobRuns.Run(client, ImportPointsOfInterest);

        // The details are due again and put the offer next to the far supermarket.
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2500m, Longitude: 21.0122m);
        await Sql("DELETE FROM housing.offer_detail_fetch");
        await RunImport(client);
        var card = await GetCardAsync(client);

        var supermarket = card.Surroundings!.Nearest.Single(n => n.Category == PointOfInterestCategory.Supermarket);
        Assert.That((supermarket.Name, supermarket.DistanceM), Is.EqualTo(("Far", 0)));
    }

    [TestCase(ExtractProblem.DownloadFails, OsmPointOfInterestSource.Unavailable)]
    [TestCase(ExtractProblem.Empty, ImportPointsOfInterestHandler.Incomplete)]
    [TestCase(ExtractProblem.BreaksOffMidway, OsmPointOfInterestSource.Failed)]
    public async Task Failed_import_of_points_of_interest_keeps_the_stored_ones(ExtractProblem problem, string expectedCode)
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(client);
        await JobRuns.Run(client, ImportPointsOfInterest);
        _pointsOfInterest.FetchAsync(Arg.Any<CancellationToken>()).Returns(_ => problem switch
        {
            ExtractProblem.DownloadFails => PointOfInterestFetchResult.Failed(
                new Failure(OsmPointOfInterestSource.Unavailable, "Geofabrik timed out", FailureKind.Unavailable)),
            ExtractProblem.Empty => new PointOfInterestFetchResult(new ListExtract([])),
            _ => new PointOfInterestFetchResult(new ListExtract([FarSupermarket], BreaksOffAfterPoints: true)),
        });

        var run = await JobRuns.Run(client, ImportPointsOfInterest);
        var card = await GetCardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(run.ErrorCode, Is.EqualTo(expectedCode));
            Assert.That(card.Surroundings!.Nearest.Select(n => n.Name), Does.Contain("Lidl"));
        });
    }

    [Test]
    public async Task Failed_place_import_shows_why()
    {
        _places.FetchAsync(Arg.Any<CancellationToken>()).Returns(PlaceFetchResult.Failed(
            new Failure("housing.placesUnavailable", "Wikidata timed out", FailureKind.Unavailable)));
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();

        var run = await JobRuns.Run(client, ImportPlaces);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(run.ErrorCode, Is.EqualTo("housing.placesUnavailable"));
        });
    }

    [Test]
    public async Task Changed_offer_is_updated()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        await RunImport(client);

        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }, Large]];
        var result = await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That((result.Added, result.Updated, result.Unchanged), Is.EqualTo((0, 1, 1)));
            Assert.That(list!.Items.Single(o => o.Title == "Small apartment").Price, Is.EqualTo(2000m));
        });
    }

    [Test]
    public async Task List_is_paged()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        await RunImport(client);

        var page = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?page=2&pageSize=1", Json);
        var tooLarge = await client.GetAsync(new Uri($"/api/housing/offers?pageSize={PageRequest.MaxPageSize + 1}", UriKind.Relative));
        var farAway = await client.GetFromJsonAsync<PagedResult<OfferListItem>>($"/api/housing/offers?page={int.MaxValue}&pageSize={PageRequest.MaxPageSize}", Json);

        Assert.Multiple(() =>
        {
            Assert.That(page!.Items, Has.Count.EqualTo(1));
            Assert.That(page.TotalCount, Is.EqualTo(2));
            Assert.That(tooLarge.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(farAway!.Items, Is.Empty);
        });
    }

    [Test]
    public async Task List_is_sorted_by_the_chosen_column_with_missing_values_last()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        var noPrice = new ParsedOffer("4", "Apartment without price", new Uri("https://www.otodom.pl/pl/oferta/none-ID4"), PropertyType.Apartment, Transaction.Rent, At(13), AreaM2: 40m, Rooms: 2);
        _source.Pages = [[noPrice, Small, Medium, Large]];
        await RunImport(client);

        var cheapest = await ListedTitles(client, "?sort=Price&direction=Ascending");
        var dearest = await ListedTitles(client, "?sort=Price&direction=Descending");
        var perM2 = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=PricePerM2&direction=Ascending", Json);

        Assert.Multiple(() =>
        {
            Assert.That(cheapest, Is.EqualTo(new[] { "Small apartment", "Medium apartment", "Large apartment", "Apartment without price" }));
            Assert.That(dearest, Is.EqualTo(new[] { "Large apartment", "Medium apartment", "Small apartment", "Apartment without price" }));
            Assert.That(perM2!.Items.Select(o => (o.Title, o.PricePerM2)), Is.EqualTo(new[]
            {
                ("Large apartment", (decimal?)56.55m), ("Medium apartment", 60m), ("Small apartment", 73.33m), ("Apartment without price", null),
            }));
        });
    }

    [Test]
    public async Task List_is_filtered_by_price_area_rooms_and_features()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        var noPrice = new ParsedOffer("4", "Apartment without price", new Uri("https://www.otodom.pl/pl/oferta/none-ID4"), PropertyType.Apartment, Transaction.Rent, At(13), AreaM2: 50m, Rooms: 2);
        _source.Pages = [[
            noPrice,
            Small with { Features = [Feature.Balcony] },
            Medium with { Features = [Feature.Balcony, Feature.Lift] },
            Large with { Features = [Feature.Lift] },
        ]];
        await RunImport(client);

        var byPrice = await ListedTitles(client, "?priceMin=3000&priceMax=4100&sort=Price&direction=Ascending");
        var byAreaAndRooms = await ListedTitles(client, "?areaMin=30.5&areaMax=50&rooms=2");
        var oneOrThreeAndMore = await ListedTitles(client, "?rooms=1&roomsMin=3");
        var byFeatures = await ListedTitles(client, "?feature=Lift&feature=Balcony");
        var byAnyFeature = await ListedTitles(client, "?feature=Lift&feature=Balcony&featureMatch=Any");
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?feature=Lift&pageSize=1", Json);

        Assert.Multiple(() =>
        {
            Assert.That(byPrice, Is.EqualTo(new[] { "Medium apartment", "Large apartment" }));
            Assert.That(byAreaAndRooms, Is.EquivalentTo(new[] { "Medium apartment", "Apartment without price" }));
            Assert.That(oneOrThreeAndMore, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That(byFeatures, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(byAnyFeature, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment", "Large apartment" }));
            Assert.That((list!.Items.Count, list.TotalCount), Is.EqualTo((1, 2)));
        });
    }

    [Test]
    public async Task List_is_filtered_by_place_and_by_its_size_under_the_configured_thresholds()
    {
        await using var factory = App(WithFakes, ("Modules:Housing:PlaceSizes:Town:Metropolis", "2000000"));
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[Small with { LocationKey = WarszawaKey }, Medium, Large with { LocationKey = GoscicinoKey }]];
        await RunImport(client);
        var warszawa = (await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=warszawa", Json))!.Single();

        var inPomorskie = await ListedTitles(client, "?voivodeship=Pomorskie");
        var inPomorskieOrWarszawa = await ListedTitles(client, $"?voivodeship=Pomorskie&place={warszawa.Id}");
        var withoutPlace = await ListedTitles(client, "?withoutPlace=true");
        var inPomorskieOrWithoutPlace = await ListedTitles(client, "?voivodeship=Pomorskie&withoutPlace=true");
        var metropolis = await ListedTitles(client, "?size=Metropolis");
        var bigCityOrVillage = await ListedTitles(client, "?size=VeryLargeCity&size=VeryLargeVillage");

        Assert.Multiple(() =>
        {
            Assert.That(inPomorskie, Is.EqualTo(new[] { "Large apartment" }));
            Assert.That(inPomorskieOrWarszawa, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That(withoutPlace, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(inPomorskieOrWithoutPlace, Is.EquivalentTo(new[] { "Medium apartment", "Large apartment" }));
            Assert.That(metropolis, Is.Empty);
            Assert.That(bigCityOrVillage, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
        });
    }

    [Test]
    public async Task Offers_get_their_district_and_neighborhood_and_are_filtered_by_them()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        var wola = Small with { ExternalId = "4", Title = "Wola apartment", LocationKey = WarszawaKey, DistrictName = "Wola" };
        _source.Pages = [[
            Small with { LocationKey = WarszawaKey, DistrictName = "Mokotów", NeighborhoodName = "Stegny" },
            Medium with { LocationKey = WarszawaKey, DistrictName = "Mokotów" },
            Small with { ExternalId = "5", Title = "Sielce apartment", LocationKey = WarszawaKey, DistrictName = "Mokotów", NeighborhoodName = "Sielce" },
            Large with { LocationKey = GoscicinoKey },
            wola,
        ]];
        await RunImport(client);
        // The same district spelled differently on a later page is the same district.
        _source.Pages = [[wola with { DistrictName = "WOLA" }]];
        await RunImport(client);
        var warszawa = (await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=warszawa", Json))!.Single();
        var goscicino = (await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=goscicino", Json))!.Single();

        var districts = await client.GetFromJsonAsync<DistrictListItem[]>($"/api/housing/places/{warszawa.Id}/districts", Json);
        var mokotow = districts!.Single(d => d.Name == "Mokotów");
        var stegny = districts!.Single(d => d.Name == "Stegny");
        var wolaId = districts!.Single(d => d.Name == "Wola").Id;
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        var inMokotow = await ListedTitles(client, $"?place={warszawa.Id}&district={mokotow.Id}");
        var inStegny = await ListedTitles(client, $"?place={warszawa.Id}&neighborhood={stegny.Id}");
        var inStegnyOrWola = await ListedTitles(client, $"?place={warszawa.Id}&district={mokotow.Id}&district={wolaId}&neighborhood={stegny.Id}");
        var inStegnyOrGoscicino = await ListedTitles(client, $"?place={warszawa.Id}&place={goscicino.Id}&neighborhood={stegny.Id}");
        var ofGoscicino = await client.GetFromJsonAsync<DistrictListItem[]>($"/api/housing/places/{goscicino.Id}/districts", Json);
        // Counted under the other filters (the 3000 zł apartment in Mokotów is too dear) and without the location ones.
        var cheapFacets = await Facets(client, $"?place={warszawa.Id}&district={wolaId}&priceMax=2500");

        Assert.Multiple(() =>
        {
            Assert.That(districts!.Select(d => (d.Name, d.ParentId, d.OfferCount)), Is.EqualTo(new[]
            {
                ("Mokotów", (int?)null, 3), ("Sielce", mokotow.Id, 1), ("Stegny", mokotow.Id, 1), ("Wola", null, 1),
            }));
            Assert.That(list!.Items.Select(o => (o.Title, o.District, o.Neighborhood)), Is.EquivalentTo(new[]
            {
                ("Small apartment", "Mokotów", "Stegny"), ("Medium apartment", "Mokotów", null), ("Sielce apartment", "Mokotów", "Sielce"),
                ("Large apartment", null, null), ("Wola apartment", (string?)"Wola", (string?)null),
            }));
            Assert.That(inMokotow, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment", "Sielce apartment" }));
            Assert.That(inStegny, Is.EqualTo(new[] { "Small apartment" }));
            // A neighborhood narrows its district; another picked district stays whole.
            Assert.That(inStegnyOrWola, Is.EquivalentTo(new[] { "Small apartment", "Wola apartment" }));
            // A neighborhood narrows only its own place; another picked place stays whole.
            Assert.That(inStegnyOrGoscicino, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That(ofGoscicino, Is.Empty);
            Assert.That(cheapFacets.Districts, Is.EquivalentTo(new Dictionary<int, int>
            {
                [mokotow.Id] = 2, [stegny.Id] = 1, [districts!.Single(d => d.Name == "Sielce").Id] = 1, [wolaId] = 1,
            }));
        });
    }

    [Test]
    public async Task List_is_filtered_by_the_seat_of_the_place_and_by_the_price_per_m2_as_shown()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[Small with { LocationKey = WarszawaKey }, Medium, Large with { LocationKey = GoscicinoKey }]];
        await RunImport(client);

        var capitals = await ListedTitles(client, "?role=VoivodeshipCapital");
        var countyOrMunicipalitySeats = await ListedTitles(client, "?role=CountySeat&role=MunicipalitySeat");
        // Shown as 56.55, 60 and 73.33 zł/m²; the bounds are inclusive and compare with the shown value.
        var perM2 = await ListedTitles(client, "?pricePerM2Min=56.55&pricePerM2Max=73.33");
        var cheapPerM2 = await ListedTitles(client, "?pricePerM2Max=60");
        var capitalAbove70 = await Facets(client, "?role=VoivodeshipCapital&pricePerM2Min=70");
        var upTo60 = await Facets(client, "?pricePerM2Max=60");

        Assert.Multiple(() =>
        {
            Assert.That(capitals, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(countyOrMunicipalitySeats, Is.Empty);
            Assert.That(perM2, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment", "Large apartment" }));
            Assert.That(cheapPerM2, Is.EquivalentTo(new[] { "Medium apartment", "Large apartment" }));
            // Seats join with OR, so they are counted without the picked one, under the other filters.
            Assert.That(capitalAbove70.PlaceRoles, Is.EquivalentTo(new Dictionary<PlaceRole, int> { [PlaceRole.VoivodeshipCapital] = 1 }));
            Assert.That(upTo60.PlaceRoles, Is.Empty);
            // The histogram of the price per m² ignores its own bounds.
            Assert.That(capitalAbove70.PricePerM2!.Counts.Sum(), Is.EqualTo(1));
            Assert.That(upTo60.PricePerM2!.Counts.Sum(), Is.EqualTo(3));
        });
    }

    [Test]
    public async Task A_price_per_m2_halfway_between_two_values_is_shown_and_filtered_alike()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        // 2261.80 zł for 40 m² is exactly 56.545 zł/m².
        _source.Pages = [[Medium with { PriceAmount = 2261.80m, PriceCurrency = Currency.Pln, AreaM2 = 40m }]];
        await RunImport(client);

        var shown = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().PricePerM2;
        var upToShown = await ListedTitles(client, $"?pricePerM2Max={shown}");
        var belowShown = await ListedTitles(client, "?pricePerM2Max=56.54");

        Assert.Multiple(() =>
        {
            Assert.That(shown, Is.EqualTo(56.55m));
            Assert.That(upToShown, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(belowShown, Is.Empty);
        });
    }

    [Test]
    public async Task Place_sizes_show_the_configured_thresholds()
    {
        await using var factory = App(WithFakes, ("Modules:Housing:PlaceSizes:Town:Metropolis", "2000000"));
        using var client = factory.CreateClient();

        var sizes = (await client.GetFromJsonAsync<PlaceSizeListItem[]>("/api/housing/place-sizes", Json))!;

        Assert.Multiple(() =>
        {
            Assert.That(sizes.Select(s => s.Size), Is.EquivalentTo(Enum.GetValues<PlaceSize>()));
            Assert.That(sizes.Single(s => s.Size == PlaceSize.Metropolis),
                Is.EqualTo(new PlaceSizeListItem(PlaceSize.Metropolis, PlaceKind.Town, 2_000_000, null)));
            Assert.That(sizes.Single(s => s.Size == PlaceSize.VeryLargeCity).MaxPopulation, Is.EqualTo(2_000_000));
            Assert.That(sizes.Single(s => s.Size == PlaceSize.SmallVillage),
                Is.EqualTo(new PlaceSizeListItem(PlaceSize.SmallVillage, PlaceKind.Village, 0, 200)));
        });
    }

    [Test]
    public async Task Facets_count_what_each_choice_would_show_with_the_other_filters()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[
            Small with { LocationKey = WarszawaKey, Features = [Feature.Balcony] },
            Medium with { Features = [Feature.Balcony, Feature.Lift] },
            Large with { LocationKey = GoscicinoKey, Features = [Feature.Lift] },
        ]];
        await RunImport(client);

        var inPomorskie = await Facets(client, "?voivodeship=Pomorskie");
        var withBalcony = await Facets(client, "?feature=Balcony");
        var withBalconyOrMore = await Facets(client, "?feature=Balcony&featureMatch=Any");

        Assert.Multiple(() =>
        {
            // Location choices join with OR, so they are counted without the picked voivodeship; the size under it.
            Assert.That(inPomorskie.Voivodeships, Is.EquivalentTo(new Dictionary<Voivodeship, int> { [Voivodeship.Mazowieckie] = 1, [Voivodeship.Pomorskie] = 1 }));
            Assert.That(inPomorskie.PlaceSizes, Is.EquivalentTo(new Dictionary<PlaceSize, int> { [PlaceSize.VeryLargeVillage] = 1 }));
            Assert.That(inPomorskie.WithoutPlace, Is.EqualTo(1));
            Assert.That(withBalcony.Features, Is.EquivalentTo(new Dictionary<Feature, int> { [Feature.Balcony] = 2, [Feature.Lift] = 1 }));
            Assert.That(withBalconyOrMore.Features, Is.EquivalentTo(new Dictionary<Feature, int> { [Feature.Balcony] = 2, [Feature.Lift] = 2 }));
        });
    }

    [Test]
    public async Task Summary_shows_typical_values_and_histograms_ignore_their_own_bounds()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large]];
        await RunImport(client);

        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);
        var cheap = await Facets(client, "?priceMax=2500");
        var large = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=Price&direction=Descending&pageSize=1", Json))!.Items.Single();
        var others = await client.GetFromJsonAsync<OfferSummary>($"/api/housing/offers/summary?excludeOffer={large.Id}", Json);

        Assert.Multiple(() =>
        {
            Assert.That(summary!.Count, Is.EqualTo(3));
            Assert.That(summary.Price, Is.EqualTo(new Spread { P10 = 2360m, Low = 2600m, Median = 3000m, High = 3550m, P90 = 3880m, Count = 3 }));
            Assert.That(summary.AreaM2!.Median, Is.EqualTo(50m));
            Assert.That(summary.Rent, Is.Null);
            Assert.That(summary.DaysListed!.Count, Is.EqualTo(3));
            Assert.That(summary.DaysListed.Median, Is.InRange(summary.DaysListed.Low, summary.DaysListed.High));
            // The price bound does not narrow the price histogram: it shows all three, in five 500 zł bars from 2 000 zł.
            Assert.That((cheap.Price!.From, cheap.Price.Width), Is.EqualTo((2000m, 500m)));
            Assert.That(cheap.Price.Counts, Is.EqualTo(new[] { 1, 0, 1, 0, 1 }));
            Assert.That(cheap.AreaM2!.Counts.Sum(), Is.EqualTo(1));
            // An offer compared with the others is not one of them.
            Assert.That((others!.Count, others.Price!.Median), Is.EqualTo((2, 2600m)));
        });
    }

    [Test]
    public async Task Market_compares_groups_and_each_group_leads_to_exactly_its_offers()
    {
        await using var factory = App(WithFakes, ("Modules:Housing:MarketStatistics:MinGroupSize", "2"));
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[
            Small with { LocationKey = WarszawaKey, DistrictName = "Mokotów", NeighborhoodName = "Stegny" },
            Medium with { LocationKey = WarszawaKey, DistrictName = "Mokotów" },
            Small with { ExternalId = "4", Title = "Wola apartment", Url = new Uri("https://www.otodom.pl/pl/oferta/wola-ID4"), LocationKey = WarszawaKey, DistrictName = "Wola" },
            Medium with { ExternalId = "5", Title = "Big apartment", Url = new Uri("https://www.otodom.pl/pl/oferta/big-ID5"), LocationKey = WarszawaKey, Rooms = 5, PriceAmount = 6000m },
            Large with { LocationKey = GoscicinoKey },
            Small with { ExternalId = "6", Title = "Apartment somewhere" },
        ]];
        _source.Details["1"] = new ParsedOfferDetails(BuildingType: BuildingType.Block, BuildYear: 1975, Floor: 0, Furnished: Answer.Yes);
        _source.Details["3"] = new ParsedOfferDetails(BuildingType: BuildingType.Block, BuildYear: 2021, Floor: 4, Furnished: Answer.No);
        _source.Details["4"] = new ParsedOfferDetails(BuildingType: BuildingType.Tenement, BuildYear: 1930, Floor: 2, Furnished: Answer.Yes);
        _source.Details["5"] = new ParsedOfferDetails(BuildingType: BuildingType.Apartment, BuildYear: 2022, Floor: 8, Furnished: Answer.Yes);
        await RunImport(client);
        var warszawa = (await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=warszawa", Json))!.Single();

        var byPlace = await Market(client, "groupBy=Place");
        var byDistrict = await Market(client, "groupBy=District");
        var byRooms = await Market(client, "groupBy=Rooms&sort=Name&direction=Ascending");
        var bySize = await Market(client, "groupBy=PlaceSize");
        // Places and voivodeships join with OR: the Mazowieckie group of this filter is Warszawa only.
        var byVoivodeship = await Market(client, $"groupBy=Voivodeship&place={warszawa.Id}&voivodeship=Pomorskie");
        var byPrice = await Market(client, "groupBy=Place&sort=Price&direction=Descending");
        var byBuildingType = await Market(client, "groupBy=BuildingType");
        // The filter's own bound narrows the group's: the 2020-or-later group of this filter is 2022 only.
        var byBuildYear = await Market(client, "groupBy=BuildYear&buildYearMax=2022&sort=Name&direction=Ascending");
        var byFloor = await Market(client, "groupBy=Floor&sort=Name&direction=Ascending");
        var byFurnished = await Market(client, "groupBy=Furnished");

        Assert.Multiple(() =>
        {
            Assert.That(byPlace.Groups.Items.Select(g => (g.Name, g.Statistics.Count, g.Uncertain)), Is.EqualTo(new (string?, int, bool)[]
            {
                ("Warszawa", 4, false), ("Gościcino", 1, true), (null, 1, true),
            }));
            Assert.That(byPlace.Overall.Count, Is.EqualTo(6));
            Assert.That(byPlace.Groups.Items[0].Statistics.Price!.Median, Is.EqualTo(2600m));
            Assert.That(byDistrict.Groups.Items.Select(g => (g.PlaceName, g.Name, g.Statistics.Count)), Is.EquivalentTo(new (string?, string?, int)[]
            {
                ("Warszawa", "Mokotów", 2), ("Warszawa", "Wola", 1), ("Warszawa", null, 1), ("Gościcino", null, 1), (null, null, 1),
            }));
            // No filter lists the Warszawa offer outside any district; Gościcino has no districts, so its place filter does.
            Assert.That(byDistrict.Groups.Items.Single(g => g is { PlaceName: "Warszawa", Name: null }).OffersQuery, Is.Null);
            Assert.That(byDistrict.Groups.Items.Single(g => g.PlaceName == "Gościcino").OffersQuery, Is.Not.Null);
            Assert.That(byRooms.Groups.Items.Select(g => (g.Name, g.Statistics.Count)), Is.EqualTo(new (string?, int)[]
            {
                ("1", 3), ("2", 1), ("3", 1), ("4+", 1),
            }));
            Assert.That(bySize.Groups.Items.Select(g => (g.PlaceSize, g.Statistics.Count)), Is.EquivalentTo(new (PlaceSize?, int)[]
            {
                (PlaceSize.Metropolis, 4), (PlaceSize.VeryLargeVillage, 1), (null, 1),
            }));
            Assert.That(byVoivodeship.Groups.Items.Select(g => (g.Voivodeship, g.Statistics.Count)), Is.EquivalentTo(new (Voivodeship?, int)[]
            {
                (Voivodeship.Mazowieckie, 4), (Voivodeship.Pomorskie, 1),
            }));
            Assert.That(byPrice.Groups.Items.Select(g => g.Name), Is.EqualTo(new string?[] { "Gościcino", "Warszawa", null }));
            Assert.That(byBuildingType.Groups.Items.Select(g => (g.BuildingType, g.Statistics.Count)), Is.EquivalentTo(new (BuildingType?, int)[]
            {
                (BuildingType.Block, 2), (BuildingType.Tenement, 1), (BuildingType.Apartment, 1), (null, 2),
            }));
            Assert.That(byBuildYear.Groups.Items.Select(g => (g.Name, g.Statistics.Count)), Is.EqualTo(new (string?, int)[]
            {
                ("1944 or earlier", 1), ("1970-1989", 1), ("2020 or later", 2),
            }));
            Assert.That(byFloor.Groups.Items.Select(g => (g.FloorMin, g.FloorMax, g.Statistics.Count)), Is.EqualTo(new (int?, int?, int)[]
            {
                (0, 0, 1), (1, 3, 1), (4, 6, 1), (7, null, 1), (null, null, 2),
            }));
            Assert.That(byFurnished.Groups.Items.Select(g => (g.Furnished, g.Statistics.Count)), Is.EquivalentTo(new (Answer?, int)[]
            {
                (Answer.Yes, 3), (Answer.No, 1), (null, 2),
            }));
            // Six prices: the quantiles interpolate, and the 95% interval of their median runs from the lowest to the highest.
            Assert.That(byPlace.Overall.Price, Is.EqualTo(new Spread
            {
                P10 = 2200m, Low = 2200m, Median = 2600m, High = 3825m, P90 = 5050m, Count = 6,
                MedianLow = 2200m, MedianHigh = 6000m, MedianMarginPercent = 130.8m,
            }));
        });

        // Every group that has a query lists exactly its own offers.
        foreach (var group in new[] { byPlace, byDistrict, byRooms, bySize, byVoivodeship, byBuildingType, byBuildYear, byFloor, byFurnished }
            .SelectMany(c => c.Groups.Items))
        {
            if (group.OffersQuery is { } query)
            {
                var offers = await client.GetFromJsonAsync<PagedResult<OfferListItem>>($"/api/housing/offers?{query}", Json);
                Assert.That(offers!.TotalCount, Is.EqualTo(group.Statistics.Count), query);
            }
        }
    }

    [Test]
    public async Task Mcp_tools_only_read_and_give_the_numbers_of_the_http_api()
    {
        await using var factory = App(WithFakes);
        using var http = factory.CreateClient();
        await JobRuns.Run(http, ImportPlaces);
        _source.Pages = [[Small with { LocationKey = WarszawaKey }, Medium with { LocationKey = WarszawaKey }, Large with { LocationKey = GoscicinoKey }]];
        await RunImport(http);
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") }, http);
        await using var mcp = await McpClient.CreateAsync(transport);
        var arguments = JsonSerializer.Deserialize<Dictionary<string, object?>>("""
            { "groupBy": "Rooms", "filter": { "voivodeship": ["Mazowieckie"], "priceMax": 3000 } }
            """);

        var tools = await mcp.ListToolsAsync();
        var called = await mcp.CallToolAsync("housing_compare_market", arguments);
        var viaMcp = JsonSerializer.Deserialize<MarketComparison>(((TextContentBlock)called.Content.Single()).Text, Json);
        var viaHttp = await Market(http, "groupBy=Rooms&voivodeship=Mazowieckie&priceMax=3000");

        Assert.Multiple(() =>
        {
            Assert.That(tools.Select(t => t.Name), Is.SupersetOf(new[]
            {
                "housing_compare_market", "housing_summarize_offers", "housing_list_offers", "housing_get_offer",
                "housing_search_places", "housing_list_districts", "housing_rank_offers",
            }));
            Assert.That(tools.Select(t => t.ProtocolTool.Annotations?.ReadOnlyHint), Is.All.True);
            Assert.That(called.IsError, Is.Not.True);
            Assert.That(viaMcp!.Groups.Items.Select(g => (g.Name, g.Statistics.Count)), Is.EqualTo(new (string?, int)[] { ("1", 1), ("2", 1) }));
            Assert.That(viaMcp.Groups.Items.Select(g => g.Statistics), Is.EqualTo(viaHttp.Groups.Items.Select(g => g.Statistics)).Using<OfferSummary>(
                (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json)));
        });
    }

    [Test]
    public async Task Mcp_results_are_plain_and_compact()
    {
        await using var factory = App(WithFakes);
        using var http = factory.CreateClient();
        await JobRuns.Run(http, ImportPlaces);
        _source.Pages = [[Small with { LocationKey = WarszawaKey }]];
        _source.Details["1"] = new ParsedOfferDetails(
            DepositAmount: 2200m, DepositCurrency: Currency.Pln, Floor: 2, SellerType: OfferSellerType.Private,
            Description: "<p>Mieszkanie &quot;Słoneczne&quot;</p><ul><li>balkon</li><li>piwnica</li></ul>", Features: [Feature.Balcony]);
        await RunDetails(http);
        _source.Pages = [[Small with { LocationKey = WarszawaKey, PriceAmount = 2100m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = _source.Details["1"] with { Description = "<p>Mieszkanie &quot;Słoneczne&quot; od zaraz</p>" };
        await RunDetails(http);
        var id = (await http.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") }, http);
        await using var mcp = await McpClient.CreateAsync(transport);

        async Task<JsonElement> Call(string tool, string arguments)
        {
            var result = await mcp.CallToolAsync(tool, JsonSerializer.Deserialize<Dictionary<string, object?>>(arguments));
            Assert.That(result.IsError, Is.Not.True, ((TextContentBlock)result.Content.Single()).Text);
            return JsonDocument.Parse(((TextContentBlock)result.Content.Single()).Text).RootElement.Clone();
        }

        var item = (await Call("housing_list_offers", "{}")).GetProperty("items")[0];
        var card = await Call("housing_get_offer", $$"""{ "id": {{id}} }""");
        var changes = card.GetProperty("changes").EnumerateArray().SelectMany(c => c.GetProperty("changes").EnumerateArray()).ToList();
        var inPolishTime = await Call("housing_list_offers", """{ "filter": { "addedSince": "2026-11-19T08:00:00+01:00" } }""");
        var byDate = await Call("housing_list_offers", """{ "filter": { "addedSince": "2026-11-19" } }""");
        var place = (await Call("housing_search_places", """{ "search": "warsz" }"""))[0];

        Assert.Multiple(() =>
        {
            Assert.That(mcp.ServerInstructions, Does.Contain("housing_get_offer"));
            Assert.That(item.GetProperty("cardUrl").GetString(), Is.EqualTo($"{http.BaseAddress!.GetLeftPart(UriPartial.Authority)}/housing/offers/{id}"));
            Assert.That(card.GetProperty("cardUrl").GetString(), Is.EqualTo(item.GetProperty("cardUrl").GetString()));
            Assert.That(item.TryGetProperty("features", out _) || item.TryGetProperty("changes", out _) || item.TryGetProperty("listings", out _), Is.False);
            Assert.That(item.TryGetProperty("description", out _), Is.False, "a null key is left out");
            Assert.That((item.GetProperty("sellerType").GetString(), item.GetProperty("floor").GetInt32(), item.GetProperty("deposit").GetDecimal()),
                Is.EqualTo(("Private", 2, 2200m)));
            Assert.That(card.GetProperty("description").GetString(), Is.EqualTo("Mieszkanie \"Słoneczne\" od zaraz"));
            Assert.That(changes.Select(c => c.GetProperty("field").GetString()), Does.Contain("description").And.Contain("price"));
            Assert.That(changes.Single(c => c.GetProperty("field").GetString() == "description").TryGetProperty("before", out _), Is.False);
            Assert.That(inPolishTime.GetProperty("totalCount").GetInt32(), Is.EqualTo(1));
            Assert.That(byDate.GetProperty("totalCount").GetInt32(), Is.EqualTo(1));
            Assert.That(place.GetProperty("population").GetInt32(), Is.EqualTo(Warszawa.Population));
        });
    }

    [Test]
    public async Task Mcp_ranks_offers_by_the_preferences_and_explains_each()
    {
        await using var factory = App(WithFakes);
        using var http = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Features: [Feature.Balcony], Furnished: Answer.Yes);
        _source.Details["3"] = new ParsedOfferDetails(Furnished: Answer.No);
        _source.Details["2"] = new ParsedOfferDetails(Features: [Feature.Balcony]);
        await RunImport(http);
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") }, http);
        await using var mcp = await McpClient.CreateAsync(transport);
        const string Preferences = """
            [{ "criterion": "Furnished", "importance": "Must" },
             { "criterion": "Feature", "feature": "Balcony", "importance": "Nice" }]
            """;

        var ranked = await mcp.CallToolAsync("housing_rank_offers", JsonSerializer.Deserialize<Dictionary<string, object?>>(
            $$"""{ "preferences": {{Preferences}} }"""));
        var invalid = await mcp.CallToolAsync("housing_rank_offers", JsonSerializer.Deserialize<Dictionary<string, object?>>(
            """{ "preferences": [{ "criterion": "Feature", "importance": "Must" }] }"""));
        var result = JsonDocument.Parse(((TextContentBlock)ranked.Content.Single()).Text).RootElement;
        var items = result.GetProperty("items").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(ranked.IsError, Is.Not.True, ((TextContentBlock)ranked.Content.Single()).Text);
            // The medium flat is not furnished, a Must: it drops out. The large one does not say whether it is furnished:
            // it stays with 50 points for that wish, flagged as unknown.
            Assert.That(items.Select(i => i.GetProperty("offer").GetProperty("title").GetString()), Is.EqualTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That(items.Select(i => i.GetProperty("attractiveness").GetProperty("score").GetInt32()), Is.EqualTo(new[] { 100, 63 }));
            Assert.That(result.GetProperty("droppedCount").GetInt32(), Is.EqualTo(1));
            var furnished = items[1].GetProperty("attractiveness").GetProperty("breakdown")[0];
            Assert.That((furnished.GetProperty("criterion").GetString(), furnished.GetProperty("known").GetBoolean()), Is.EqualTo(("Furnished", false)));
            Assert.That(items[0].GetProperty("offer").GetProperty("cardUrl").GetString(), Does.EndWith($"/housing/offers/{items[0].GetProperty("offer").GetProperty("id").GetInt32()}"));
            Assert.That(invalid.IsError, Is.True);
            Assert.That(((TextContentBlock)invalid.Content.Single()).Text, Does.Contain("feature"));
        });
    }

    [Test]
    public async Task Mcp_ranks_offers_by_their_distances()
    {
        await using var factory = App(WithFakes, FewPointsOfInterest);
        using var http = factory.CreateClient();
        await JobRuns.Run(http, ImportPlaces);
        await JobRuns.Run(http, ImportPointsOfInterest);
        _source.Pages = [[Small with { LocationKey = WarszawaKey }, Large with { LocationKey = GoscicinoKey }]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2297m, Longitude: 21.0122m);
        await RunImport(http);
        var transport = new HttpClientTransport(new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp") }, http);
        await using var mcp = await McpClient.CreateAsync(transport);
        const string Preferences = """
            [{ "criterion": "NearestDistanceM", "category": "Supermarket", "importance": "Important", "idealMax": 500 },
             { "criterion": "PointDistanceM", "latitude": 52.2297, "longitude": 21.0280, "importance": "Nice", "idealMax": 500, "acceptableMax": 1500 },
             { "criterion": "CityDistanceKm", "tier": "VoivodeshipCapital", "importance": "Nice", "idealMax": 50 }]
            """;

        var ranked = await mcp.CallToolAsync("housing_rank_offers", JsonSerializer.Deserialize<Dictionary<string, object?>>(
            $$"""{ "preferences": {{Preferences}} }"""));
        var result = JsonDocument.Parse(((TextContentBlock)ranked.Content.Single()).Text).RootElement;
        var items = result.GetProperty("items").EnumerateArray().ToList();
        var inWarszawa = items[0].GetProperty("attractiveness").GetProperty("breakdown").EnumerateArray().ToList();
        var inGoscicino = items[1].GetProperty("attractiveness").GetProperty("breakdown").EnumerateArray().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(ranked.IsError, Is.Not.True, ((TextContentBlock)ranked.Content.Single()).Text);
            Assert.That(items.Select(i => i.GetProperty("offer").GetProperty("title").GetString()), Is.EqualTo(new[] { "Small apartment", "Large apartment" }));
            // Lidl is about 300 m away; the point about 1 070 m east (0.0158° of longitude at 52°N); Warszawa is a
            // voivodeship capital itself.
            Assert.That(inWarszawa.Select(r => (r.GetProperty("points").GetInt32(), r.GetProperty("known").GetBoolean())),
                Is.EqualTo(new[] { (100, true), (42, true), (100, true) }));
            Assert.That(inWarszawa[0].GetProperty("category").GetString(), Is.EqualTo("Supermarket"));
            // The Gościcino offer has no point, so its surroundings and the distance to the point are unknown; its village
            // is some 300 km from Warszawa, the only voivodeship capital of this test.
            Assert.That(inGoscicino.Select(r => (r.GetProperty("points").GetInt32(), r.GetProperty("known").GetBoolean())),
                Is.EqualTo(new[] { (50, false), (50, false), (0, true) }));
        });
    }

    [Test]
    public async Task Price_histogram_copes_with_a_price_far_beyond_the_others()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large with { PriceAmount = 90_000_000m, PriceCurrency = Currency.Pln }]];
        await RunImport(client);

        var facets = await Facets(client, "");

        Assert.That(facets.Price!.Counts.Sum(), Is.EqualTo(3));
    }

    [Test]
    public async Task List_is_filtered_by_when_bastion_first_saw_an_offer()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        await RunImport(client);
        _source.Pages = [[Medium, Small]];
        await RunImport(client);
        var medium = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=Price&direction=Ascending", Json))!.Items[1];

        var since = Uri.EscapeDataString(medium.CreatedAt.ToString("O"));
        var added = await ListedTitles(client, $"?addedSince={since}");
        var sameMomentInPoland = Uri.EscapeDataString(medium.CreatedAt.ToOffset(TimeSpan.FromHours(1)).ToString("O"));
        var addedInPolishTime = await ListedTitles(client, $"?addedSince={sameMomentInPoland}");
        var counts = await Facets(client, $"?countAddedSince={since}&countAddedSince={Uri.EscapeDataString(At(0).ToString("O"))}");

        Assert.Multiple(() =>
        {
            Assert.That(added, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(addedInPolishTime, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(counts.AddedSince, Is.EqualTo(new[] { 1, 2 }));
        });
    }

    [Test]
    public async Task Places_are_found_by_the_start_of_a_word_in_their_name_with_offers_first()
    {
        var bielsko = new Place("0943000", "Bielsko-Biała", Voivodeship.Slaskie, Kind: PlaceKind.Town, Population: 168_000);
        _places.FetchAsync(Arg.Any<CancellationToken>()).Returns(new PlaceFetchResult([Warszawa, Goscicino, bielsko]));
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        _source.Pages = [[Small with { LocationKey = "slaskie/bielsko--biala/bielsko--biala/bielsko--biala" }, Large with { LocationKey = GoscicinoKey }]];
        await RunImport(client);

        var byWord = await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=Biała", Json);
        var withoutOffers = await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=warsz", Json);
        var gościcino = (await client.GetFromJsonAsync<PlaceListItem[]>("/api/housing/places?search=gości", Json))!.Single();
        var byId = await client.GetFromJsonAsync<PlaceListItem>($"/api/housing/places/{gościcino.Id}", Json);
        var missing = await client.GetAsync(new Uri($"/api/housing/places/{gościcino.Id + 1000}", UriKind.Relative));

        Assert.Multiple(() =>
        {
            Assert.That(byWord!.Select(p => (p.Name, p.OfferCount)), Is.EqualTo(new[] { ("Bielsko-Biała", 1) }));
            Assert.That(withoutOffers!.Select(p => (p.Name, p.OfferCount)), Is.EqualTo(new[] { ("Warszawa", 0) }));
            Assert.That((byId!.Name, byId.County, byId.Kind, byId.OfferCount), Is.EqualTo(("Gościcino", "wejherowski", (PlaceKind?)PlaceKind.Village, 1)));
            Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        });
    }

    [Test]
    public async Task List_is_filtered_by_recorded_changes_and_price_cuts()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large]];
        await RunImport(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }, Medium with { PriceAmount = 3200m, PriceCurrency = Currency.Pln }, Large]];
        await RunImport(client);

        var cut = await ListedTitles(client, "?priceCut=true");
        var raised = await ListedTitles(client, "?priceRaised=true");
        var changed = await ListedTitles(client, "?changed=true");
        var unchanged = await ListedTitles(client, "?changed=false");
        var facets = await Facets(client, "?changed=true");
        var previous = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=Price&direction=Ascending", Json))!
            .Items.Select(o => (o.Title, o.Price, o.PreviousPrice));

        Assert.Multiple(() =>
        {
            Assert.That(cut, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(raised, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(changed, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment" }));
            Assert.That(unchanged, Is.EqualTo(new[] { "Large apartment" }));
            Assert.That((facets.Changed, facets.Unchanged, facets.PriceCut, facets.PriceRaised), Is.EqualTo((2, 1, 1, 1)));
            Assert.That(previous, Is.EqualTo(new[]
            {
                ("Small apartment", (decimal?)2000m, (decimal?)2200m), ("Medium apartment", 3200m, 3000m), ("Large apartment", 4100m, null),
            }));
        });
    }

    [Test]
    public async Task Furnished_and_rent_come_from_the_detail_page_and_furnished_changes_are_recorded()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large]];
        _source.Details["1"] = new ParsedOfferDetails(RentAmount: 500m, RentCurrency: Currency.Pln, Furnished: Answer.Yes);
        _source.Details["3"] = new ParsedOfferDetails(RentAmount: 300m, RentCurrency: Currency.Pln, Furnished: Answer.No);
        await RunDetails(client);

        var furnished = await ListedTitles(client, "?furnished=Yes");
        var unfurnished = await ListedTitles(client, "?furnished=No");
        var byRent = await ListedTitles(client, "?sort=Rent&direction=Ascending");
        var small = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?furnished=Yes", Json))!.Items.Single();

        _source.Pages = [[Small with { PriceAmount = 2100m, PriceCurrency = Currency.Pln }, Medium, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Furnished: Answer.No);
        await RunDetails(client);
        var card = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{small.Id}", Json);

        Assert.Multiple(() =>
        {
            Assert.That(furnished, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(unfurnished, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(byRent, Is.EqualTo(new[] { "Medium apartment", "Small apartment", "Large apartment" }));
            Assert.That((small.Rent, small.Furnished), Is.EqualTo(((decimal?)500m, (Answer?)Answer.Yes)));
            Assert.That(card!.Furnished, Is.EqualTo(Answer.No));
            var change = card.Changes!.SelectMany(c => c.Changes).Single(c => c.Field == "furnished");
            Assert.That((change.Before?.ToString(), change.After?.ToString()), Is.EqualTo(("Yes", "No")));
        });
    }

    [Test]
    public async Task Detail_attributes_are_filtered_by_value_and_by_a_fetched_page_that_does_not_state_them()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium, Large]];
        _source.Details["1"] = new ParsedOfferDetails(
            RentAmount: 500m, RentCurrency: Currency.Pln, Condition: Condition.ReadyToUse, WindowFrame: OfferWindowFrame.Plastic,
            SellerType: OfferSellerType.Agency, LocationRadiusM: 0, RentToStudents: Answer.Yes, FloorPosition: OfferFloorPosition.Attic,
            Features: [Feature.Balcony]);
        // Medium's page states none of them; Large has no detail page (HTTP 404), so nothing about it is "not stated".
        _source.Details["3"] = new ParsedOfferDetails(SellerType: OfferSellerType.Private, LocationRadiusM: 500);
        await RunDetails(client);

        var readyToUse = await ListedTitles(client, "?condition=ReadyToUse");
        var conditionNotStated = await ListedTitles(client, "?notStated=Condition");
        var readyOrNotStated = await ListedTitles(client, "?condition=ReadyToUse&notStated=Condition");
        var plasticAndNotStatedCondition = await ListedTitles(client, "?windowFrame=Plastic&notStated=Condition");
        var withoutBalcony = await ListedTitles(client, "?withoutFeature=Balcony");
        var studentsNotStated = await ListedTitles(client, "?rentToStudents=NotStated");
        var studentsYesOrNotStated = await ListedTitles(client, "?rentToStudents=Yes&rentToStudents=NotStated");
        var privateSellers = await ListedTitles(client, "?sellerType=Private");
        var exact = await ListedTitles(client, "?exactLocation=true");
        var approximate = await ListedTitles(client, "?exactLocation=false");
        var attic = await ListedTitles(client, "?attic=true");
        var statedRent = await ListedTitles(client, "?rentSource=Stated");
        var facets = await Facets(client, "?condition=ReadyToUse");
        var allFacets = await Facets(client, "");

        Assert.Multiple(() =>
        {
            Assert.That(readyToUse, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(conditionNotStated, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(readyOrNotStated, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment" }));
            Assert.That(plasticAndNotStatedCondition, Is.Empty);
            Assert.That(withoutBalcony, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(studentsNotStated, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(studentsYesOrNotStated, Is.EquivalentTo(new[] { "Small apartment", "Medium apartment" }));
            Assert.That(privateSellers, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(exact, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(approximate, Is.EqualTo(new[] { "Medium apartment" }));
            Assert.That(attic, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(statedRent, Is.EqualTo(new[] { "Small apartment" }));
            // The condition is counted without its own choice; the other attributes under it.
            Assert.That(facets.Total, Is.EqualTo(1));
            Assert.That(facets.Conditions, Is.EquivalentTo(new Dictionary<Condition, int> { [Condition.ReadyToUse] = 1 }));
            Assert.That(facets.NotStated[DetailField.Condition], Is.EqualTo(1));
            Assert.That(facets.NotStated[DetailField.WindowFrame], Is.Zero);
            Assert.That(facets.RentToStudents, Is.EquivalentTo(new Dictionary<Answer, int> { [Answer.Yes] = 1 }));
            Assert.That((facets.Features[Feature.Balcony], facets.WithoutFeatures[Feature.Balcony], facets.WithoutFeatures[Feature.Lift]), Is.EqualTo((1, 0, 1)));
            Assert.That((facets.ExactLocation, facets.ApproximateLocation, facets.Attic), Is.EqualTo((1, 0, 1)));
            // Large has no detail page, so no pin radius yet: "any pin" lists all three.
            Assert.That((allFacets.ExactLocation, allFacets.ApproximateLocation, allFacets.UnknownLocation), Is.EqualTo((1, 1, 1)));
        });
    }

    [Test]
    public async Task Monthly_cost_adds_the_stated_rent_or_the_one_the_description_states_and_takes_a_silent_0_as_no_rent()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        var included = new ParsedOffer("5", "Included", new Uri("https://www.otodom.pl/pl/oferta/included-ID5"), PropertyType.Apartment, Transaction.Rent, At(9), 2700m, Currency.Pln, 40m, 2, RentAmount: 0m, RentCurrency: Currency.Pln);
        var inText = new ParsedOffer("4", "In the text", new Uri("https://www.otodom.pl/pl/oferta/text-ID4"), PropertyType.Apartment, Transaction.Rent, At(9), 2500m, Currency.Pln, 40m, 2, RentAmount: 1m, RentCurrency: Currency.Pln);
        _source.Pages = [[
            Small with { RentAmount = 600m, RentCurrency = Currency.Pln },
            Medium with { RentAmount = 0m, RentCurrency = Currency.Pln },
            Large,
            inText,
            included,
            inText with { ExternalId = "6", Title = "Two amounts", Url = new Uri("https://www.otodom.pl/pl/oferta/two-ID6"), RentAmount = null },
            inText with { ExternalId = "7", Title = "With a total", Url = new Uri("https://www.otodom.pl/pl/oferta/total-ID7"), PriceAmount = 2000m, RentAmount = null },
        ]];
        _source.Details["6"] = new ParsedOfferDetails(Description: "Czynsz administracyjny 400 zł, a od stycznia czynsz do wspólnoty 450 zł.");
        _source.Details["7"] = new ParsedOfferDetails(Description: "2000 zł + czynsz administracyjny 310 zł, łącznie z czynszem administracyjnym 2310 zł.");
        _source.Details["4"] = new ParsedOfferDetails(RentAmount: 1m, RentCurrency: Currency.Pln, Description: "<p>Koszty: czynsz najmu 2500 zł + czynsz administracyjny: 544,08 zł.</p>");
        _source.Details["5"] = new ParsedOfferDetails(RentAmount: 0m, RentCurrency: Currency.Pln, Description: "<p>Czynsz administracyjny w cenie najmu.</p>");
        await RunDetails(client);

        var list = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=TotalCost&direction=Ascending", Json))!.Items;
        var cheap = await ListedTitles(client, "?totalCostMax=2900");
        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);
        var facets = await Facets(client, "?totalCostMax=2900");

        Assert.Multiple(() =>
        {
            Assert.That(list.Select(o => (o.Title, o.MonthlyCost?.Total, o.MonthlyCost?.RentSource)), Is.EqualTo(new (string, decimal?, RentSource?)[]
            {
                // The description states the rent and the total with it.
                ("With a total", 2310m, RentSource.Description),
                ("Included", 2700m, RentSource.Included),
                ("Small apartment", 2800m, RentSource.Stated),
                ("Medium apartment", 3000m, RentSource.Nominal),
                // The field says 1 zł; the description states the rent.
                ("In the text", 3044.08m, RentSource.Description),
                // Two different amounts: the rent is unknown, so it is estimated (from Small's 20 zł/m², the only stated rent).
                ("Two amounts", 3320m, RentSource.Estimated),
                // No rent at all: estimated the same way, a little less per m² for the bigger flat.
                ("Large apartment", 5436m, RentSource.Estimated),
            }));
            // A rent of 0 leaves the bills or the rent out; an estimate is marked as such.
            Assert.That(list.Select(o => (o.Title, o.MonthlyCost?.Certainty)), Is.EquivalentTo(new (string, MonthlyCostCertainty?)[]
            {
                ("With a total", MonthlyCostCertainty.Complete),
                ("Included", MonthlyCostCertainty.Incomplete),
                ("Small apartment", MonthlyCostCertainty.Complete),
                ("Medium apartment", MonthlyCostCertainty.Incomplete),
                ("In the text", MonthlyCostCertainty.Complete),
                ("Two amounts", MonthlyCostCertainty.Estimated),
                ("Large apartment", MonthlyCostCertainty.Estimated),
            }));
            Assert.That(list.Single(o => o.Title == "In the text").MonthlyCost!.RentQuote, Does.Contain("544,08 zł"));
            // The total the description states stands next to the cost, with its words.
            Assert.That(list.Single(o => o.Title == "With a total").MonthlyCost!.DescriptionTotal, Is.EqualTo(2310m));
            Assert.That(list.Single(o => o.Title == "With a total").MonthlyCost!.DescriptionTotalQuote, Does.Contain("2310 zł"));
            Assert.That(list.Single(o => o.Title == "In the text").MonthlyCost!.DescriptionTotal, Is.Null);
            Assert.That(list.Single(o => o.Title == "In the text").Rent, Is.EqualTo(1m));
            Assert.That(list.Where(o => o.MonthlyCost is not null).Select(o => o.MonthlyCost!.CalculatedAt), Has.All.GreaterThan(DateTimeOffset.MinValue));
            Assert.That(cheap, Is.EquivalentTo(new[] { "With a total", "Included", "Small apartment" }));
            Assert.That((summary!.TotalCost!.Median, summary.TotalCost.Count), Is.EqualTo((3000m, 7)));
            // The typical rent counts the known rents only (600 stated, 544.08 and 310 from descriptions), not the 0s.
            Assert.That((summary.Rent!.Count, summary.Rent.Median), Is.EqualTo((3, 544.08m)));
            Assert.That(summary.RentSources, Is.EquivalentTo(new Dictionary<RentSource, int>
            {
                [RentSource.Stated] = 1, [RentSource.Nominal] = 1, [RentSource.Description] = 2, [RentSource.Included] = 1, [RentSource.Estimated] = 2,
            }));
            // The bound does not narrow its own histogram.
            Assert.That(facets.TotalCost!.Counts.Sum(), Is.EqualTo(7));
        });
    }

    [Test]
    public async Task A_description_that_states_a_tenth_more_than_the_rent_field_gives_the_rent()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        // The field holds only the admin part (100 zł); the text the whole charge. A text a little above the field is rounding.
        var onlyAdmin = new ParsedOffer("4", "Only admin", new Uri("https://www.otodom.pl/pl/oferta/admin-ID4"), PropertyType.Apartment, Transaction.Rent, At(9), 2000m, Currency.Pln, 40m, 2, RentAmount: 100m, RentCurrency: Currency.Pln);
        var rounded = onlyAdmin with { ExternalId = "5", Title = "Rounded", Url = new Uri("https://www.otodom.pl/pl/oferta/rounded-ID5"), RentAmount = 520m };
        var aTenthMore = onlyAdmin with { ExternalId = "6", Title = "A tenth more", Url = new Uri("https://www.otodom.pl/pl/oferta/tenth-ID6"), PriceAmount = 2100m, RentAmount = 500m };
        _source.Pages = [[onlyAdmin, rounded, aTenthMore]];
        _source.Details["4"] = new ParsedOfferDetails(RentAmount: 100m, RentCurrency: Currency.Pln, Description: "<p>Bezczynszowe. Opłaty eksploatacyjne: ok. 550 zł (woda, c.o., śmieci), prąd wg licznika.</p>");
        _source.Details["5"] = new ParsedOfferDetails(RentAmount: 520m, RentCurrency: Currency.Pln, Description: "<p>Opłaty eksploatacyjne: ok. 550 zł.</p>");
        _source.Details["6"] = new ParsedOfferDetails(RentAmount: 500m, RentCurrency: Currency.Pln, Description: "<p>Opłaty eksploatacyjne: ok. 550 zł.</p>");
        await RunDetails(client);

        var list = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=TotalCost&direction=Ascending", Json))!.Items;

        Assert.That(list.Select(o => (o.Title, o.Rent, o.MonthlyCost?.Total, o.MonthlyCost?.RentSource)), Is.EqualTo(new (string, decimal?, decimal?, RentSource?)[]
        {
            ("Rounded", 520m, 2520m, RentSource.Stated),
            ("Only admin", 100m, 2550m, RentSource.Description),
            ("A tenth more", 500m, 2650m, RentSource.Description),
        }));
    }

    [Test]
    public async Task The_description_gives_the_rent_with_utilities_above_the_price_or_in_the_price_when_the_field_cannot()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        ParsedOffer Flat(string id, string title, decimal price, decimal? rent) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/flat-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(9),
                price, Currency.Pln, 40m, 2, RentAmount: rent, RentCurrency: rent is null ? null : Currency.Pln);
        _source.Pages = [[
            Flat("1", "With utilities", 1300m, null),
            Flat("2", "With utilities and a field", 2500m, 1000m),
            Flat("3", "Low price, higher fees", 1500m, null),
            Flat("4", "Field above the price", 3000m, 3634m),
            Flat("5", "Czynsz w cenie | 3 pokoje", 8000m, null),
            Flat("6", "Amounts that disagree", 1500m, null),
        ]];
        _source.Details["1"] = new ParsedOfferDetails(Description: "Koszt wynajmu 1300 zł + 900 zł czynsz z mediami.");
        _source.Details["2"] = new ParsedOfferDetails(RentAmount: 1000m, RentCurrency: Currency.Pln, Description: "1300 zł - czynsz administracyjny, prąd, gaz, internet.");
        _source.Details["3"] = new ParsedOfferDetails(Description: "Kwota najmu odstępne 1500 zł + opłata na rzecz spółdzielni 1530 zł w tym zaliczka na ogrzewanie.");
        _source.Details["4"] = new ParsedOfferDetails(RentAmount: 3634m, RentCurrency: Currency.Pln, Description: "Czynsz najmu: 3000 zł Czynsz administracyjny: 634 zł");
        _source.Details["5"] = new ParsedOfferDetails(Description: "Mieszkanie blisko metra.");
        _source.Details["6"] = new ParsedOfferDetails(Description: "Czynsz administracyjny 400 zł, od stycznia czynsz do wspólnoty 450 zł. Opłata na rzecz spółdzielni 1600 zł.");
        await RunDetails(client);

        var list = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=TotalCost&direction=Ascending", Json))!.Items;

        // Amounts below the price that disagree leave the rent unknown; the one above them is no answer.
        Assert.That(list.Single(o => o.Title == "Amounts that disagree").MonthlyCost?.RentSource, Is.Not.EqualTo(RentSource.Description));
        Assert.That(list.Where(o => o.Title != "Amounts that disagree").Select(o => (o.Title, o.MonthlyCost?.Total, o.MonthlyCost?.RentSource)), Is.EqualTo(new (string, decimal?, RentSource?)[]
        {
            // The amount with utilities is what the tenant is told to pay, closer than an estimate of the rent alone...
            ("With utilities", 2200m, RentSource.Description),
            // ...but never instead of a plausible field: an offer naming its utilities would look dearer than a silent one.
            ("Low price, higher fees", 3030m, RentSource.Description),
            ("With utilities and a field", 3500m, RentSource.Stated),
            // The field holds the total; the text the admin rent.
            ("Field above the price", 3634m, RentSource.Description),
            ("Czynsz w cenie | 3 pokoje", 8000m, RentSource.Included),
        }));
    }

    [Test]
    public async Task A_missing_or_implausible_rent_is_estimated_from_similar_offers()
    {
        // Without the area correction, so the rates read plainly.
        await using var factory = App(WithFakes, NoAreaCorrection);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer InWarszawa(string id, decimal price, decimal area, decimal? rent) =>
            new(id, $"Offer {id}", new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, area, 2, LocationKey: WarszawaKey, RentAmount: rent, RentCurrency: rent is null ? null : Currency.Pln);
        _source.Pages = [[
            InWarszawa("1", 3000m, 40m, 800m),  // 20 zł/m²
            InWarszawa("2", 4000m, 50m, 1500m), // 30 zł/m²
            InWarszawa("3", 2500m, 40m, null),
            InWarszawa("4", 3200m, 40m, 3200m), // the price typed twice
        ]];
        await RunImport(client);
        var afterImport = await CardOf(client, "Offer 3");

        // The same calculation on its own, as after a change of the rules.
        var run = await JobRuns.Run(client, RecalculateDerivedData);
        var missing = await CardOf(client, "Offer 3");
        var typedTwice = await CardOf(client, "Offer 4");
        _source.Pages = [[InWarszawa("5", 2000m, 30m, null), InWarszawa("6", 2200m, 5158m, null)]];
        await RunImport(client);
        var newOffer = await CardOf(client, "Offer 5");
        var wrongArea = await CardOf(client, "Offer 6");
        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);
        var byRent = await ListedTitles(client, "?sort=Rent&direction=Ascending");

        Assert.Multiple(() =>
        {
            // The import ends with the rates and the costs of its offers.
            Assert.That(afterImport.MonthlyCost?.RentSource, Is.EqualTo(RentSource.Estimated));
            Assert.That(run.Summary!.Counts["estimatedRents"], Is.EqualTo(2));
            // No pins, so no neighbors: the median of 20 and 30 zł/m² in the country, the voivodeship and the place, times 40 m².
            Assert.That((missing.MonthlyCost!.Total, missing.MonthlyCost.Rent, missing.MonthlyCost.RentSource), Is.EqualTo((3500m, 1000m, RentSource.Estimated)));
            var estimate = missing.MonthlyCost.Estimate!;
            Assert.That((estimate.RatePerM2, estimate.Basis, estimate.SampleSize), Is.EqualTo((25m, (RentBasis?)RentBasis.Place, (int?)2)));
            // The stated rent stays as the offer states it.
            Assert.That((typedTwice.Rent, typedTwice.MonthlyCost?.Total, typedTwice.MonthlyCost?.RentSource), Is.EqualTo(((decimal?)3200m, (decimal?)4200m, (RentSource?)RentSource.Estimated)));
            // A later import gives its new offers their costs too.
            Assert.That(newOffer.MonthlyCost?.Total, Is.EqualTo(2750m));
            // An area typed wrong would make the fees cost more than the flat.
            Assert.That(wrongArea.MonthlyCost, Is.Null);
            Assert.That(summary!.RentSources[RentSource.Estimated], Is.EqualTo(3));
            // Estimated rents sort among the stated ones (750, 800, 1 000, 1 000, 1 500); an offer without either comes last.
            Assert.That(byRent, Is.EqualTo(new[] { "Offer 5", "Offer 1", "Offer 4", "Offer 3", "Offer 2", "Offer 6" }));
        });
    }

    [Test]
    public async Task Offers_that_are_no_flat_or_have_wrong_numbers_are_left_out_of_the_statistics()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        ParsedOffer Offer(string id, string title, decimal? price, decimal? area, int rooms) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, area, rooms);
        // 40 ordinary flats of 2 rooms at 50 to 69.5 zł/m²: the usual prices of their group (the country, as they have no place).
        var ordinary = Enumerable.Range(1, 40).Select(i => Offer($"{i}", $"Flat {i}", 2000m + 20 * i, 40m, 2)).ToList();
        _source.Pages = [[
            .. ordinary,
            Offer("41", "Pokój do wynajęcia blisko centrum", 1000m, 12m, 1),
            Offer("42", "Miejsce postojowe w garażu podziemnym", 300m, 12m, 1),
            Offer("43", "Area typed as the price", 2400m, 2400m, 2),
            Offer("44", "Auctioned flat", 14000m, 40m, 2),
            // Inside the fences: housing for workers is left out by its title, at any price.
            Offer("45", "Mieszkanie dla 8 pracowników", 2400m, 40m, 2),
            Offer("46", "Price with a zero too many", 25000m, 40m, 2),
            Offer("47", "Mieszkanie 2-pokojowe z garażem", 2400m, 40m, 2),
            Offer("48", "Without an area", 2500m, null, 2),
            // Outside the fences, and only the description gives a price per person.
            Offer("50", "Duże mieszkanie blisko centrum", 500m, 80m, 2),
            // Inside the fences: the title or the text says why the price is no flat's monthly rent.
            Offer("51", "REZERWACJA | 2 pokoje z balkonem", 2400m, 40m, 2),
            Offer("52", "Mieszkanie 2 pokoje na firmę", 2400m, 40m, 2),
        ]];
        _source.Details["44"] = new ParsedOfferDetails(Description: "<p>Minimalna kwota wierzytelności do licytacji: 14 000 zł</p>");
        _source.Details["50"] = new ParsedOfferDetails(Description: "Cena 35 zł od osoby za dobę.");
        _source.Details["52"] = new ParsedOfferDetails(Description: "<p>Czynsz najmu: 2 400 zł + 23% VAT miesięcznie.</p>");

        // The import ends with the derived data: the fences of the groups, and the exclusions found with them.
        var run = await JobRuns.Run(client, Import);
        var everyReason = string.Concat(Enum.GetValues<StatisticsExclusionReason>().Select(r => $"&exclusionReason={r}"));
        var excluded = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>($"/api/housing/offers?pageSize=100{everyReason}", Json))!.Items;
        var countedOrRooms = await ListedTitles(client, "?pageSize=100&countedInStatistics=true&exclusionReason=Room");
        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);
        var facets = await Facets(client, "?countedInStatistics=true");
        var auction = await CardOf(client, "Auctioned flat");
        // The price is corrected on the portal, and a new offer comes: the next run decides both.
        _source.Pages = [[Offer("49", "New price with a zero too many", 30000m, 40m, 2), Offer("46", "Price with a zero too many", 2500m, 40m, 2)]];
        await RunImport(client);
        var corrected = await CardOf(client, "Price with a zero too many");
        var newOffer = await CardOf(client, "New price with a zero too many");

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That((run.Summary!.Counts["added"], run.Summary.Counts["excludedOffers"]), Is.EqualTo((51, 9)));
            Assert.That(excluded.Select(o => (o.Title, o.StatisticsExclusion!.Reason)), Is.EquivalentTo(new[]
            {
                ("Pokój do wynajęcia blisko centrum", StatisticsExclusionReason.Room),
                ("Miejsce postojowe w garażu podziemnym", StatisticsExclusionReason.Parking),
                ("Area typed as the price", StatisticsExclusionReason.ImplausibleArea),
                ("Auctioned flat", StatisticsExclusionReason.Auction),
                ("Mieszkanie dla 8 pracowników", StatisticsExclusionReason.PerPerson),
                ("Duże mieszkanie blisko centrum", StatisticsExclusionReason.PerPerson),
                ("Price with a zero too many", StatisticsExclusionReason.UnusualPrice),
                ("REZERWACJA | 2 pokoje z balkonem", StatisticsExclusionReason.Reserved),
                ("Mieszkanie 2 pokoje na firmę", StatisticsExclusionReason.ForCompanies),
            }));
            // A flat that names its garage and an offer without an area stay in the statistics.
            Assert.That(summary!.Count, Is.EqualTo(51));
            Assert.That(summary.Excluded.Values.Sum(), Is.EqualTo(9));
            Assert.That(summary.Excluded[StatisticsExclusionReason.Room], Is.EqualTo(1));
            Assert.That(summary.Price!.Count, Is.EqualTo(42));
            Assert.That(countedOrRooms, Has.Count.EqualTo(43).And.Contains("Pokój do wynajęcia blisko centrum"));
            Assert.That((facets.ExclusionReasons.Values.Sum(), facets.ExclusionReasons[StatisticsExclusionReason.Parking], facets.CountedInStatistics), Is.EqualTo((9, 1, 42)));
            // The usual prices of the 2-room offers with a price and an area: the 40 flats, the garage flat, the workers' flat, the
            // reserved flat, the flat for companies and the four outliers.
            Assert.That((auction.StatisticsExclusion!.Basis, auction.StatisticsExclusion.SampleSize), Is.EqualTo(((PriceFenceBasis?)PriceFenceBasis.Country, (int?)48)));
            // The fences take in every ordinary flat.
            Assert.That(auction.StatisticsExclusion.FenceLowPerM2, Is.LessThan(50m));
            Assert.That(auction.StatisticsExclusion.FenceHighPerM2, Is.GreaterThan(69.5m));
            Assert.That(corrected.StatisticsExclusion, Is.Null);
            Assert.That(newOffer.StatisticsExclusion?.Reason, Is.EqualTo(StatisticsExclusionReason.UnusualPrice));
        });
    }

    [Test]
    public async Task A_flat_one_seller_lists_twice_or_again_counts_once()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer Flat(string id, string title, decimal price) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, 45m, 2, LocationKey: WarszawaKey, Floor: 3);
        const string text = "<p>Dwa pokoje na trzecim piętrze, balkon od południa, kuchnia z oknem, blisko metra i parku.</p>";
        ParsedOfferDetails Seller(string seller, string? reference, string description) => new(
            Latitude: 52.2297m, Longitude: 21.0122m, Description: description, SellerId: seller, SellerType: OfferSellerType.Agency,
            SellerReference: reference);
        _source.Pages = [[
            Flat("1", "First listing", 3000m),
            Flat("2", "Same number, posted twice", 3000m),
            Flat("3", "Another unit of the building", 3000m),
            Flat("4", "Another agency", 3000m),
        ]];
        _source.Details["1"] = Seller("100", "A-1", text);
        _source.Details["2"] = Seller("100", "a-1", text);
        // One template text for the units of a building: listed at the same time under another number, another flat.
        _source.Details["3"] = Seller("100", "A-2", text);
        _source.Details["4"] = Seller("200", "A-1", text);
        await RunImport(client);

        // The first listing is taken off and the flat comes again under a new number, its text nearly unchanged.
        await Sql("UPDATE housing.offer SET removed_at = now() WHERE external_id = '1'");
        _source.Pages = [[Flat("5", "Listed again", 2900m)]];
        _source.Details["5"] = Seller("100", "A-9", text.Replace("</p>", " Od zaraz.</p>"));
        var run = await JobRuns.Run(client, Import);
        var again = await CardOf(client, "Listed again");
        var other = await CardOf(client, "Another unit of the building");
        var list = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!;
        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);
        // A filter the newest listing does not match still finds the flat by its older listing.
        var dearer = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?priceMin=2950", Json))!;
        var dearerFacets = await Facets(client, "?priceMin=2950");

        Assert.Multiple(() =>
        {
            Assert.That(run.Summary!.Counts["duplicateOffers"], Is.EqualTo(2));
            Assert.That(again.SellerType, Is.EqualTo(OfferSellerType.Agency));
            Assert.That(again.Listings!.Select(l => (l.Price, l.Reason, l.RemovedAt is null)), Is.EqualTo(new (decimal?, OfferDuplicateReason?, bool)[]
            {
                (3000m, null, false),
                (3000m, OfferDuplicateReason.SameReference, true),
                (2900m, OfferDuplicateReason.SimilarDescription, true),
            }));
            Assert.That(other.Listings, Is.Empty);
            // Listed now: the flat twice (2 and 5), the other unit and the other agency's offer. The flat is one offer, its
            // newest listing, which tells of the two others.
            Assert.That(list.Items.Select(o => (o.Title, o.OtherListingCount)), Is.EquivalentTo(new[]
            {
                ("Listed again", 2), ("Another unit of the building", 0), ("Another agency", 0),
            }));
            Assert.That(list.Items.Single(o => o.Title == "Listed again").FlatListedSince, Is.EqualTo(At(10)));
            Assert.That((summary!.Count, summary.Duplicates, summary.Counted, summary.Price!.Count), Is.EqualTo((3, 1, 3, 3)));
            Assert.That(dearer.Items.Select(o => o.Title), Is.EquivalentTo(new[]
            {
                "Same number, posted twice", "Another unit of the building", "Another agency",
            }));
            // The counts take the flat once too: by its older listing under the filter, by its newest one in the price
            // histogram, which leaves out the price bounds.
            Assert.That((dearerFacets.Total, dearerFacets.Price!.Counts.Sum()), Is.EqualTo((3, 3)));
        });
    }

    [Test]
    public async Task Two_offers_that_come_at_once_after_one_was_removed_join_neither()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer Flat(string id, string title) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                3000m, Currency.Pln, 45m, 2, LocationKey: WarszawaKey, Floor: 3);
        ParsedOfferDetails Unit(string reference) => new(
            Latitude: 52.2297m, Longitude: 21.0122m, SellerId: "100", SellerType: OfferSellerType.Agency, SellerReference: reference,
            Description: "<p>Nowe mieszkanie w apartamentowcu, dwa pokoje, balkon, garaż w cenie, blisko metra.</p>");
        _source.Pages = [[Flat("1", "Unit rented out")]];
        _source.Details["1"] = Unit("A-1");
        await RunImport(client);
        await Sql("UPDATE housing.offer SET removed_at = now() WHERE external_id = '1'");

        // Two units of the same building with the template text come together: either could be the first one again.
        _source.Pages = [[Flat("2", "Next unit"), Flat("3", "Another next unit")]];
        _source.Details["2"] = Unit("A-2");
        _source.Details["3"] = Unit("A-3");
        var run = await JobRuns.Run(client, Import);
        var next = await CardOf(client, "Next unit");

        Assert.Multiple(() =>
        {
            Assert.That(run.Summary!.Counts["duplicateOffers"], Is.Zero);
            Assert.That(next.Listings, Is.Empty);
        });
    }

    [Test]
    public async Task A_flat_listed_again_twice_at_once_under_one_reference_joins_its_earlier_listing()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer Flat(string id, string title) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                3000m, Currency.Pln, 45m, 2, LocationKey: WarszawaKey, Floor: 3);
        ParsedOfferDetails Listing(string reference) => new(
            Latitude: 52.2297m, Longitude: 21.0122m, SellerId: "100", SellerType: OfferSellerType.Agency, SellerReference: reference,
            Description: "<p>Nowe mieszkanie w apartamentowcu, dwa pokoje, balkon, garaż w cenie, blisko metra.</p>");
        _source.Pages = [[Flat("1", "First listing")]];
        _source.Details["1"] = Listing("A-1");
        await RunImport(client);
        await Sql("UPDATE housing.offer SET removed_at = now() WHERE external_id = '1'");

        // Listed again, and posted twice at once under the new number: one flat, not two rivals.
        _source.Pages = [[Flat("2", "Listed again"), Flat("3", "Listed again, posted twice")]];
        _source.Details["2"] = Listing("A-2");
        _source.Details["3"] = Listing("A-2");
        await JobRuns.Run(client, Import);
        var card = await CardOf(client, "Listed again, posted twice");

        Assert.That(card.Listings!.Select(l => l.Reason), Is.EqualTo(new OfferDuplicateReason?[]
        {
            null, OfferDuplicateReason.SimilarDescription, OfferDuplicateReason.SameReference,
        }));
    }

    [Test]
    public async Task A_nominal_rent_where_there_was_none_is_no_change()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        await RunImport(client);
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;

        // The parser dropped rents of 1 zł before; the same listing now shows one.
        _source.Pages = [[Small with { RentAmount = 1m, RentCurrency = Currency.Pln }]];
        await RunImport(client);
        var card = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{id}", Json);

        Assert.Multiple(() =>
        {
            Assert.That(card!.Rent, Is.EqualTo(1m));
            Assert.That(card.Changes, Is.Empty);
        });
    }

    [Test]
    public async Task An_offer_is_scored_against_what_it_is_expected_to_cost()
    {
        await using var factory = App(WithFakes);
        using var client = factory.CreateClient();
        ParsedOffer Flat(string id, string title, decimal price, decimal area = 50m, int rooms = 2) =>
            new(id, title, new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, area, rooms, RentAmount: 500m, RentCurrency: Currency.Pln);
        // Eleven similar flats a few hundred meters apart: 3 000 to 4 000 zł a month with the rent, 60 to 80 zł/m².
        var similar = Enumerable.Range(0, 11).Select(i => Flat($"{i + 1}", $"Similar {i + 1}", 2500m + i * 100)).ToList();
        _source.Pages = [[
            .. similar,
            Flat("20", "Cheap", 2000m),
            Flat("21", "Three rooms", 2500m, rooms: 3),
            Flat("22", "Much larger", 5000m, area: 100m),
            Flat("23", "Far away", 2500m),
            Flat("24", "Pokój do wynajęcia", 500m),
            Flat("25", "Alone", 2000m, area: 30m, rooms: 1),
            Flat("26", "Fees not stated", 1500m) with { RentAmount = 0m },
        ]];
        for (var i = 0; i < similar.Count; i++)
        {
            _source.Details[similar[i].ExternalId] = new ParsedOfferDetails(Latitude: 52.2000m + i * 0.001m, Longitude: 21.0000m);
        }

        foreach (var id in new[] { "20", "21", "22", "24", "25" })
        {
            _source.Details[id] = new ParsedOfferDetails(Latitude: 52.2050m, Longitude: 21.0010m);
        }

        // A field of 0 with nothing in the text: the total leaves the fees out, by an amount not known.
        _source.Details["26"] = new ParsedOfferDetails(Latitude: 52.2050m, Longitude: 21.0010m, RentAmount: 0m, RentCurrency: Currency.Pln);

        // About 33 km north.
        _source.Details["23"] = new ParsedOfferDetails(Latitude: 52.5000m, Longitude: 21.0000m);

        var run = await JobRuns.Run(client, Import);
        var cheap = await CardOf(client, "Cheap");
        var comparables = await client.GetFromJsonAsync<PagedResult<OfferListItem>>($"/api/housing/offers?comparableTo={cheap.Id}&pageSize=100", Json);
        var best = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?scoreMin=95", Json);
        var byScore = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=Score&direction=Descending&pageSize=3", Json);
        var dearest = await CardOf(client, "Similar 11");
        var others = new List<(string Title, CostComparisonItem? Comparison)>();
        var incomplete = await CardOf(client, "Fees not stated");
        foreach (var title in new[] { "Three rooms", "Much larger", "Far away", "Pokój do wynajęcia", "Alone" })
        {
            others.Add((title, (await CardOf(client, title)).CostComparison));
        }

        Assert.Multiple(() =>
        {
            // The same flat costs 3 000 to 4 000 zł a month next door; "Cheap" costs 2 500 zł, the best value of all.
            Assert.That(cheap.CostComparison!.ExpectedTotal, Is.InRange(3000m, 4000m));
            Assert.That(cheap.CostComparison.DifferencePercent, Is.LessThan(-15m));
            Assert.That(cheap.CostComparison.Score, Is.EqualTo(100));
            Assert.That((cheap.CostComparison.ComparableCount, cheap.CostComparison.CheaperComparableCount), Is.EqualTo((11, 0)));
            Assert.That(dearest.CostComparison!.Score, Is.EqualTo(0), "the dearest of the same flats");
            Assert.That(comparables!.Items.Select(o => o.Title), Is.EquivalentTo(similar.Select(o => o.Title)),
                "not the other rooms, a much larger area, a flat 33 km away or a room the statistics leave out");
            Assert.That(best!.Items.Select(o => o.Title), Is.EqualTo(new[] { "Cheap" }));
            Assert.That(byScore!.Items.Select(o => o.Title).First(), Is.EqualTo("Cheap"));
            // Too few similar offers: an approximate score, pulled toward 50 so it does not outrank "Cheap". A room the
            // statistics leave out gets none, and so does the much larger flat, whose 500 zł rent (5 zł/m²) is incomplete.
            Assert.That(others.Where(o => o.Comparison is { IsApproximate: true }).Select(o => o.Title),
                Is.EquivalentTo(new[] { "Three rooms", "Far away", "Alone" }));
            Assert.That(others.Where(o => o.Comparison is null).Select(o => o.Title), Is.EquivalentTo(new[] { "Much larger", "Pokój do wynajęcia" }));
            Assert.That(cheap.CostComparison.IsApproximate, Is.False);
            // The cheapest total of all, but an incomplete one: no score, and no comparable of the others.
            Assert.That((incomplete.MonthlyCost!.Certainty, incomplete.CostComparison), Is.EqualTo((MonthlyCostCertainty.Incomplete, (CostComparisonItem?)null)));
            Assert.That(cheap.MonthlyCost!.Certainty, Is.EqualTo(MonthlyCostCertainty.Complete));

            Assert.That(run.Summary!.Counts["comparedOffers"], Is.EqualTo(15));
        });
    }

    [Test]
    public async Task A_removed_offer_keeps_the_cost_of_its_own_time()
    {
        await using var factory = App(WithFakes, NoAreaCorrection);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer InWarszawa(string id, decimal price, decimal area, decimal? rent) =>
            new(id, $"Offer {id}", new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, area, 2, LocationKey: WarszawaKey, RentAmount: rent, RentCurrency: rent is null ? null : Currency.Pln);
        _source.Pages = [[
            InWarszawa("1", 3000m, 40m, 800m),  // 20 zł/m²
            InWarszawa("2", 4000m, 50m, 1500m), // 30 zł/m²
            InWarszawa("3", 2500m, 40m, null),
            InWarszawa("4", 2500m, 40m, null),
        ]];
        await RunImport(client);
        await JobRuns.Run(client, RecalculateDerivedData);
        var removed = await CardOf(client, "Offer 3");
        await Sql($"UPDATE housing.offer SET removed_at = now() WHERE id = {removed.Id}");

        // The market moves: a new offer at 60 zł/m² makes the median 30 zł/m².
        _source.Pages = [[InWarszawa("5", 6000m, 40m, 2400m)]];
        await RunImport(client);
        await JobRuns.Run(client, RecalculateDerivedData);
        var frozen = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{removed.Id}", Json);
        var listed = await CardOf(client, "Offer 4");

        Assert.Multiple(() =>
        {
            Assert.That(removed.MonthlyCost!.Rent, Is.EqualTo(1000m));
            Assert.That(frozen!.MonthlyCost!.Rent, Is.EqualTo(1000m));
            Assert.That(listed.MonthlyCost!.Rent, Is.EqualTo(1200m));
        });
    }

    [Test]
    public async Task Nearby_offers_weigh_in_the_estimate()
    {
        await using var factory = App(WithFakes, NoAreaCorrection);
        using var client = factory.CreateClient();
        await JobRuns.Run(client, ImportPlaces);
        ParsedOffer InWarszawa(string id, decimal price, decimal area, decimal? rent) =>
            new(id, $"Offer {id}", new Uri($"https://www.otodom.pl/pl/oferta/offer-ID{id}"), PropertyType.Apartment, Transaction.Rent, At(10),
                price, Currency.Pln, area, 2, LocationKey: WarszawaKey, RentAmount: rent, RentCurrency: rent is null ? null : Currency.Pln);
        _source.Pages = [[
            InWarszawa("1", 3000m, 40m, 800m),  // 20 zł/m², next door
            InWarszawa("2", 4000m, 50m, 1500m), // 30 zł/m², about 16 km away
            InWarszawa("3", 2500m, 40m, null),
        ]];
        _source.Details["1"] = new ParsedOfferDetails(Latitude: 52.2000m, Longitude: 21.0000m);
        _source.Details["2"] = new ParsedOfferDetails(Latitude: 52.3000m, Longitude: 21.2000m);
        _source.Details["3"] = new ParsedOfferDetails(Latitude: 52.2010m, Longitude: 21.0010m);
        await RunDetails(client);

        await JobRuns.Run(client, RecalculateDerivedData);
        var card = await CardOf(client, "Offer 3");

        Assert.Multiple(() =>
        {
            // One neighbor within 2 km (20 zł/m²) next to the place's 25 zł/m², which counts as 10 offers:
            // (1 × 20 + 10 × 25) / 11 = 24.55 zł/m², times 40 m².
            var estimate = card.MonthlyCost!.Estimate!;
            Assert.That((estimate.Neighbors, estimate.NeighborsPerM2, estimate.BasisPerM2), Is.EqualTo((1, (decimal?)20m, (decimal?)25m)));
            Assert.That(estimate.NeighborsKm, Is.InRange(0.1m, 0.2m));
            Assert.That((estimate.RatePerM2, card.MonthlyCost.Rent), Is.EqualTo((24.55m, 982m)));
        });
    }

    [Test]
    public async Task Import_refuses_to_run_without_vpn()
    {
        var noVpn = Substitute.For<IVpnCheck>();
        noVpn.EnsureTunnelAsync(default!, default)
            .ThrowsAsyncForAnyArgs(new ScrapingException(ScrapingException.VpnRequired, "no VPN in tests"));
        await using var factory = App(s => s.AddSingleton(noVpn));
        using var client = factory.CreateClient();

        var run = await JobRuns.Run(client, Import);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(run.ErrorCode, Is.EqualTo(ScrapingException.VpnRequired));
        });
    }

    [Test]
    public async Task Import_keeps_the_raw_page_and_links_offers_to_it()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];

        await RunImport(client);
        var captureId = await Scalar<int>("SELECT id FROM housing.raw_capture");
        var linkedId = await Scalar<int?>("SELECT raw_capture_id FROM housing.offer");
        var file = Directory.GetFiles(_rawPath, "*.zst", SearchOption.AllDirectories).Single();

        Assert.Multiple(() =>
        {
            Assert.That(linkedId, Is.EqualTo(captureId));
            Assert.That(Path.GetFileName(file), Is.EqualTo($"{captureId}.zst"));
        });
    }

    [Test]
    public async Task Import_stores_and_parses_the_anonymized_page()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small with { Title = "Apartment of Jan Kowalski" }]];

        await RunImport(client);
        var file = Directory.GetFiles(_rawPath, "*.zst", SearchOption.AllDirectories).Single();
        await using var zstd = new DecompressionStream(File.OpenRead(file));
        var stored = await new StreamReader(zstd).ReadToEndAsync();
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That(stored, Does.Not.Contain("Kowalski"));
            Assert.That(list!.Items.Single().Title, Is.EqualTo("Apartment of Jan ***"));
        });
    }

    [Test]
    public async Task Anonymizing_again_masks_what_older_rules_missed_and_goes_on_past_lost_and_damaged_pages()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.MaskedName = "nobody";
        _source.Pages = [[Small with { Title = "Flat of Jan Kowalski" }], [Large]];
        _source.Details["1"] = new ParsedOfferDetails(Description: "Call Jan Kowalski");
        await RunDetails(client);
        await Sql("""
            INSERT INTO housing.offer_change (offer_id, changed_at, changes)
            SELECT id, now(), '{"description": ["Call Jan Kowalski", "Call Jan"], "price": [2300, 2200]}' FROM housing.offer
            WHERE external_id = '1'
            """);
        var lostPage = await Scalar<int>($"SELECT min(id) FROM housing.raw_capture WHERE kind = {(int)CaptureKind.ListingPage}");
        var damagedPage = await Scalar<int>($"SELECT max(id) FROM housing.raw_capture WHERE kind = {(int)CaptureKind.ListingPage}");
        File.Delete(Directory.GetFiles(_rawPath, $"{lostPage}.zst", SearchOption.AllDirectories).Single());
        await File.WriteAllTextAsync(Directory.GetFiles(_rawPath, $"{damagedPage}.zst", SearchOption.AllDirectories).Single(), "not zstd");
        _source.MaskedName = "Kowalski";

        var first = await JobRuns.Run(client, AnonymizeStoredData);
        var second = await JobRuns.Run(client, AnonymizeStoredData);
        var card = await CardOf(client, "Flat of Jan ***");
        var change = await Scalar<string>("SELECT changes::text FROM housing.offer_change");
        var detailPage = await Scalar<int>($"SELECT id FROM housing.raw_capture WHERE kind = {(int)CaptureKind.DetailPage}");
        var file = Directory.GetFiles(_rawPath, $"{detailPage}.zst", SearchOption.AllDirectories).Single();
        await using var zstd = new DecompressionStream(File.OpenRead(file));
        var stored = await new StreamReader(zstd).ReadToEndAsync();
        var hash = await Scalar<string>($"SELECT sha256 FROM housing.raw_capture WHERE id = {detailPage}");

        Assert.Multiple(() =>
        {
            Assert.That(first.Summary!.Counts, Is.EquivalentTo(new Dictionary<string, long>
            {
                ["pages"] = 3, ["anonymizedPages"] = 1, ["failedPages"] = 2, ["anonymizedOffers"] = 1, ["anonymizedChanges"] = 1,
            }));
            Assert.That(second.Summary!.Counts, Is.EquivalentTo(new Dictionary<string, long>
            {
                ["pages"] = 3, ["anonymizedPages"] = 0, ["failedPages"] = 2, ["anonymizedOffers"] = 0, ["anonymizedChanges"] = 0,
            }));
            Assert.That((card.Title, card.Description), Is.EqualTo(("Flat of Jan ***", "Call Jan ***")));
            Assert.That(change, Does.Contain("[\"Call Jan ***\", \"Call Jan\"]").And.Contain("[2300, 2200]"));
            Assert.That(stored, Does.Not.Contain("Kowalski"));
            Assert.That(hash, Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stored)))));
        });
    }

    [Test]
    public async Task Page_the_parser_cannot_read_is_kept()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.ParseFailure = new Failure("housing.parseFailed", "no data in the page", FailureKind.Failed);

        var run = await JobRuns.Run(client, Import);
        var captures = await Scalar<int>("SELECT count(*)::int FROM housing.raw_capture");
        var files = Directory.GetFiles(_rawPath, "*.zst", SearchOption.AllDirectories);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(run.ErrorCode, Is.EqualTo("housing.parseFailed"));
            Assert.That(captures, Is.EqualTo(1));
            Assert.That(files, Has.Length.EqualTo(1));
        });
    }

    [Test]
    public async Task Import_reads_past_an_older_offer_mixed_into_new_ones_and_stops_after_a_page_without_new_offers()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Large]];
        await RunImport(client);

        // Large is an older offer the portal mixes in among new ones; the page after it still has a new offer.
        var newer = Medium with { ExternalId = "4", Title = "Newer apartment", Url = new Uri("https://www.otodom.pl/pl/oferta/newer-ID4") };
        _source.Pages = [[Medium, Large], [Small], [Large], [newer]];
        var result = await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            // Page 3 shows no new offer (only Large, already read on page 1), so page 4 is not read.
            Assert.That((result.Pages, result.Added, result.Unchanged), Is.EqualTo((3, 2, 1)));
            Assert.That(list!.Items.Select(o => o.Title), Is.EquivalentTo(new[] { "Medium apartment", "Large apartment", "Small apartment" }));
        });
    }

    [Test]
    public async Task Offer_pushed_onto_the_next_page_during_an_import_does_not_stop_it()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Small, Medium], [Large]];

        var result = await RunImport(client);

        Assert.That((result.Pages, result.Added), Is.EqualTo((3, 3)));
    }

    [Test]
    public async Task Offers_are_listed_by_the_portal_date_newest_first()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Medium], [Large]];

        var result = await RunImport(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That(result.Pages, Is.EqualTo(3));
            Assert.That(list!.Items.Select(o => o.Title), Is.EqualTo(new[] { "Small apartment", "Medium apartment", "Large apartment" }));
        });
    }

    [Test]
    public async Task Import_never_reads_more_pages_than_the_limit()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)))
            .WithWebHostBuilder(b => b.UseSetting("Modules:Housing:Jobs:ImportNewOffers:MaxPages", "2"));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Medium], [Large]];

        var result = await RunImport(client);

        Assert.That((result.Pages, result.Added), Is.EqualTo((2, 2)));
    }

    [Test]
    public async Task The_nightly_sync_fetches_the_details_of_offers_that_changed_deep_in_the_listing()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Large]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);
        await RunScan(client);
        _source.DetailRequests.Clear();

        // An older offer lowers its price: the import, which reads only the first page, never sees it.
        _source.Pages = [[Small], [Large with { PriceAmount = 3900m }]];
        _source.Details["2"] = new ParsedOfferDetails(Floor: 3);
        var run = await JobRuns.Run(client, Scan);
        var floor = await Scalar<int>("SELECT floor FROM housing.offer WHERE external_id = '2'");

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That((run.Summary!.Counts["updated"], run.Summary.Counts["detailsFetched"]), Is.EqualTo((1, 1)));
            Assert.That(_source.DetailRequests, Is.EqualTo(new[] { "2" }));
            Assert.That(floor, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Full_scan_reads_past_known_offers_to_the_last_page()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Large]];
        await RunImport(client);

        _source.Pages = [[Medium, Small], [Large]];
        var result = await RunScan(client);

        Assert.That((result.Pages, result.Added, result.Missed), Is.EqualTo((2, 1, 0)));
    }

    [Test]
    public async Task A_full_scan_stopped_at_the_page_limit_fails_but_keeps_the_counts_of_the_pages_read()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)),
            ("Modules:Housing:Jobs:SyncAllOffers:MaxPages", "1"));
        using var client = factory.CreateClient();
        _source.Pages = [[Small], [Large]];

        var run = await JobRuns.Run(client, Scan);

        Assert.Multiple(() =>
        {
            Assert.That((run.Status, run.ErrorCode), Is.EqualTo((JobRunStatus.Failed, (string?)ImportOffersHandler.PageLimitReached)));
            Assert.That((run.Summary?.Counts["pages"], run.Summary?.Counts["added"]), Is.EqualTo(((long?)1, (long?)1)));
        });
    }

    [Test]
    public async Task Offer_missing_from_two_complete_scans_is_removed_and_comes_back_when_it_reappears()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        await RunScan(client);

        _source.Pages = [[Small]];
        var firstMiss = await RunScan(client);
        var afterFirstMiss = await ListedTitles(client);
        var secondMiss = await RunScan(client);
        var afterSecondMiss = await ListedTitles(client);

        _source.Pages = [[Small, Large]];
        await RunImport(client);
        var afterReturn = await ListedTitles(client);

        Assert.Multiple(() =>
        {
            Assert.That((firstMiss.Missed, firstMiss.Removed), Is.EqualTo((1, 0)));
            Assert.That(afterFirstMiss, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That((secondMiss.Missed, secondMiss.Removed), Is.EqualTo((1, 1)));
            Assert.That(afterSecondMiss, Is.EqualTo(new[] { "Small apartment" }));
            Assert.That(afterReturn, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
        });
    }

    [Test]
    public async Task Scan_stopped_by_the_page_limit_fails_and_marks_nothing()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)))
            .WithWebHostBuilder(b => b.UseSetting("Modules:Housing:Jobs:SyncAllOffers:MaxPages", "1"));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        await RunScan(client);

        _source.Pages = [[Small], [Medium]];
        var first = await JobRuns.Run(client, Scan);
        await JobRuns.Run(client, Scan);
        var listed = await ListedTitles(client);
        var pagesRead = await Scalar<int>("SELECT count(*)::int FROM housing.raw_capture");

        Assert.Multiple(() =>
        {
            Assert.That(first.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(first.ErrorCode, Is.EqualTo("housing.pageLimitReached"));
            Assert.That(listed, Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
            Assert.That(pagesRead, Is.EqualTo(3));
        });
    }

    [Test]
    public async Task Reparse_rebuilds_offers_from_raw_pages()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        await RunImport(client);
        await Sql("DELETE FROM housing.offer");

        var result = await RunReparse(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That((result!.CaptureCount, result.FailedCount, result.AddedCount), Is.EqualTo((1, 0, 2)));
            Assert.That(list!.Items.Select(o => o.Title), Is.EquivalentTo(new[] { "Small apartment", "Large apartment" }));
        });
    }

    [Test]
    public async Task Reparse_keeps_the_newest_data_of_each_offer()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        await RunImport(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        await RunImport(client);

        var result = await RunReparse(client);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);

        Assert.Multiple(() =>
        {
            Assert.That((result!.CaptureCount, result.UpdatedCount, result.UnchangedCount), Is.EqualTo((2, 0, 2)));
            Assert.That(list!.Items.Single().Price, Is.EqualTo(2000m));
        });
    }

    [Test]
    public async Task Details_are_fetched_for_new_and_changed_offers_but_not_bumped_ones()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        _source.Details["1"] = new ParsedOfferDetails(RentAmount: 500m, RentCurrency: Currency.Pln, Floor: 3, Latitude: 52.2297m, Longitude: 21.0122m,
            LocationRadiusM: 0, Description: "<p>Small</p>", Features: [Feature.Balcony, Feature.Lift]);
        _source.Details["2"] = new ParsedOfferDetails(Floor: 0);

        var first = await RunDetails(client);
        var second = await RunDetails(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }, Large]];
        var changed = await RunDetails(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln, ExternalUpdatedAt = At(13) }, Large]];
        var bump = (await JobRuns.Run(client, Import)).Summary!.Counts;

        var small = await Scalar<string>("""
            SELECT concat_ws('|', rent, rent_currency, floor, latitude, location_radius_m, description)
            FROM housing.offer WHERE external_id = '1'
            """);
        var features = await Scalar<string>("SELECT string_agg(feature::text, ',' ORDER BY feature) FROM housing.offer_feature");

        Assert.Multiple(() =>
        {
            Assert.That(first, Is.EqualTo(new Fetched(2, 0)));
            Assert.That(second, Is.EqualTo(new Fetched(0, 0)));
            Assert.That(changed, Is.EqualTo(new Fetched(1, 0)));
            Assert.That((bump["updated"], bump["detailsFetched"]), Is.EqualTo((1, 0)));
            Assert.That(_source.DetailRequests, Is.EqualTo(new[] { "1", "2", "1" }));
            Assert.That(small, Is.EqualTo("500.00|1|3|52.229700|0|<p>Small</p>"));
            Assert.That(features, Is.EqualTo($"{(int)Feature.Balcony},{(int)Feature.Lift}"));
        });
    }

    [Test]
    public async Task New_details_never_clear_known_values_and_replace_features()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(RentAmount: 500m, RentCurrency: Currency.Pln, Floor: 3, Features: [Feature.Balcony]);
        await RunDetails(client);

        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 4, Features: [Feature.Lift]);
        await RunDetails(client);

        var stored = await Scalar<string>("SELECT concat_ws('|', rent, floor) FROM housing.offer");
        var features = await Scalar<string>("SELECT string_agg(feature::text, ',') FROM housing.offer_feature");

        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.EqualTo("500.00|4"));
            Assert.That(features, Is.EqualTo($"{(int)Feature.Lift}"));
        });
    }

    [Test]
    public async Task A_rejected_value_clears_the_field_and_the_history_shows_both_steps()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(BuildYear: 1950);
        await RunDetails(client);

        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(RejectedValues: new Dictionary<string, string> { ["build_year"] = "195014" });
        var rejectedRun = await RunDetails(client);
        var rejected = await Scalar<string>("SELECT concat_ws('|', build_year, rejected_values->>'build_year') FROM housing.offer");

        _source.Pages = [[Small with { PriceAmount = 2100m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(BuildYear: 1960);
        await RunDetails(client);
        var corrected = await Scalar<string>("SELECT concat_ws('|', build_year, rejected_values) FROM housing.offer");
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;
        using var card = await client.GetFromJsonAsync<JsonDocument>($"/api/housing/offers/{id}", Json);
        var yearChanges = card!.RootElement.GetProperty("changes").EnumerateArray()
            .SelectMany(o => o.GetProperty("changes").EnumerateArray())
            .Where(c => c.GetProperty("field").GetString() == "buildYear")
            .Select(c => (Before: c.GetProperty("before").ToString(), After: c.GetProperty("after").ToString()))
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(rejectedRun, Is.EqualTo(new Fetched(1, 0)));
            Assert.That(rejected, Is.EqualTo("195014"));
            Assert.That(corrected, Is.EqualTo("1960"));
            Assert.That(yearChanges, Is.EqualTo(new[] { ("", "1960"), ("1950", "") }), "newest first; the first detail page is no change");
        });
    }

    [Test]
    public async Task A_value_the_parser_does_not_know_clears_the_known_one()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.Gas, WindowFrame: OfferWindowFrame.Wooden, FloorPosition: OfferFloorPosition.Attic);
        await RunDetails(client);

        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(WindowFrame: OfferWindowFrame.Wooden,
            RejectedValues: new Dictionary<string, string> { ["heating"] = "coal", ["floor"] = "mezzanine" });
        await RunDetails(client);
        var stored = await Scalar<string>(
            "SELECT concat_ws('|', coalesce(heating::text, '-'), window_frame, coalesce(floor_position::text, '-'), rejected_values->>'heating') FROM housing.offer");

        Assert.That(stored, Is.EqualTo($"-|{(int)OfferWindowFrame.Wooden}|-|coal"));
    }

    [Test]
    public async Task The_first_detail_page_is_no_change_but_a_later_new_value_is()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.Gas, BuildYear: 1950, Features: [Feature.Lift]);
        await RunDetails(client);
        var afterFirstPage = await Scalar<long>("SELECT count(*) FROM housing.offer_change");

        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.Gas, BuildYear: 1950, Condition: Condition.ReadyToUse, Features: [Feature.Lift]);
        await RunDetails(client);
        var logged = await Scalar<string>("SELECT string_agg(key, ',' ORDER BY id, key) FROM housing.offer_change, jsonb_object_keys(changes) AS key");

        Assert.Multiple(() =>
        {
            Assert.That(afterFirstPage, Is.Zero);
            Assert.That(logged, Is.EqualTo("price,condition"));
        });
    }

    [Test]
    public async Task Listing_fields_are_kept_and_details_complete_them()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small with { RentAmount = 400m, RentCurrency = Currency.Pln, Floor = 2, Features = [Feature.Balcony] }]];
        _source.Details["1"] = new ParsedOfferDetails(DepositAmount: 3000m, DepositCurrency: Currency.Pln, Features: [Feature.Balcony, Feature.Dishwasher]);

        await RunDetails(client);

        var stored = await Scalar<string>("SELECT concat_ws('|', rent, floor, deposit) FROM housing.offer");
        var features = await Scalar<string>("SELECT string_agg(feature::text, ',' ORDER BY feature) FROM housing.offer_feature");

        Assert.Multiple(() =>
        {
            Assert.That(stored, Is.EqualTo("400.00|2|3000.00"));
            Assert.That(features, Is.EqualTo($"{(int)Feature.Balcony},{(int)Feature.Dishwasher}"));
        });
    }

    [Test]
    public async Task The_offer_card_shows_the_details()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(DepositAmount: 3000m, DepositCurrency: Currency.Pln, AvailableFrom: new DateOnly(2026, 12, 1),
            Floor: 2, BuildingType: BuildingType.Block, Heating: Heating.Gas, Description: "<p>Quiet</p>", Features: [Feature.Lift]);
        // The import fetches the detail pages of the offers it finds.
        await RunImport(client);
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;
        var card = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{id}", Json);

        Assert.Multiple(() =>
        {
            Assert.That(card!.DetailsFetchedAt, Is.Not.Null);
            Assert.That((card.Deposit, card.DepositCurrency, card.AvailableFrom, card.Floor),
                Is.EqualTo(((decimal?)3000m, (Currency?)Currency.Pln, (DateOnly?)new DateOnly(2026, 12, 1), (int?)2)));
            Assert.That((card.BuildingType, card.Heating, card.Description),
                Is.EqualTo(((BuildingType?)BuildingType.Block, (Heating?)Heating.Gas, "<p>Quiet</p>")));
            Assert.That(card.Features, Is.EqualTo(new[] { Feature.Lift }));
        });
    }

    [Test]
    public async Task A_flat_above_the_tenth_floor_counts_as_the_eleventh()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Medium]];
        _source.Details["1"] = new ParsedOfferDetails(FloorPosition: OfferFloorPosition.AboveTenth);
        _source.Details["3"] = new ParsedOfferDetails(Floor: 8);
        await RunImport(client);

        var high = await ListedTitles(client, "?floorMin=9");
        var low = await ListedTitles(client, "?floorMax=10");
        var market = await client.GetFromJsonAsync<MarketComparison>("/api/housing/market/groups?groupBy=Floor", Json);
        var groups = market!.Groups.Items.Select(g => (g.FloorMin, g.Statistics.Count)).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(high, Is.EqualTo(new[] { Small.Title }));
            Assert.That(low, Is.EqualTo(new[] { Medium.Title }));
            Assert.That(groups, Is.EqualTo(new[] { ((int?)7, 2) }), "both in the group of the 7th floor and higher");
        });
    }

    [Test]
    public async Task A_page_without_amenities_keeps_them_and_replaces_what_the_listing_offers()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Features: [Feature.Lift], ListingFeatures: [Feature.Video]);
        await RunDetails(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(ListingFeatures: [Feature.FloorPlan]);
        await RunDetails(client);
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;

        var card = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{id}", Json);

        Assert.That(card!.Features, Is.EquivalentTo(new[] { Feature.Lift, Feature.FloorPlan }));
    }

    [Test]
    public async Task An_offer_in_euro_is_filtered_and_sorted_in_pln()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)),
            ("Modules:Housing:CurrencyRates:EurToPln", "4"));
        using var client = factory.CreateClient();
        // 600 EUR is 2 400 PLN at a rate of 4, between Small (2 200) and Medium (3 000).
        var euro = Large with { PriceAmount = 600m, PriceCurrency = Currency.Eur, RentAmount = 100m, RentCurrency = Currency.Eur };
        _source.Pages = [[Small, Medium, euro]];
        await RunImport(client);

        var sorted = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?sort=Price&direction=Ascending", Json);
        var filtered = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?priceMin=2300&priceMax=2500", Json);
        var summary = await client.GetFromJsonAsync<OfferSummary>("/api/housing/offers/summary", Json);

        Assert.Multiple(() =>
        {
            Assert.That(sorted!.Items.Select(o => o.Title), Is.EqualTo(new[] { Small.Title, Large.Title, Medium.Title }));
            Assert.That(filtered!.Items.Select(o => (o.Title, o.Price, o.PriceCurrency)),
                Is.EqualTo(new[] { (Large.Title, (decimal?)600m, (Currency?)Currency.Eur) }));
            Assert.That(filtered.Items.Single().MonthlyCost is { Total: 2800m, Currency: Currency.Pln }, Is.True, "(600 + 100) × 4");
            Assert.That(filtered.Items.Single().PricePerM2Pln, Is.EqualTo(33.10m), "2 400 zł / 72.5 m²");
            Assert.That(summary!.Price is { Median: 2400m, Count: 3 }, Is.True, "the statistics count the euro price in PLN");
        });
    }

    [Test]
    public async Task A_floor_number_replaces_a_floor_without_one()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(FloorPosition: OfferFloorPosition.AboveTenth, WindowFrame: OfferWindowFrame.Wooden,
            BuildingMaterial: OfferBuildingMaterial.Brick, EnergyCertificate: OfferEnergyCertificate.C, RentToStudents: Answer.No);
        await RunDetails(client);
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;
        var before = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{id}", Json);
        _source.Pages = [[Small with { Floor = 3 }]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 3);
        await RunDetails(client);
        var after = await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{id}", Json);

        Assert.Multiple(() =>
        {
            Assert.That((before!.Floor, before.FloorPosition), Is.EqualTo(((int?)null, (OfferFloorPosition?)OfferFloorPosition.AboveTenth)));
            Assert.That((before.WindowFrame, before.BuildingMaterial, before.EnergyCertificate, before.RentToStudents),
                Is.EqualTo(((OfferWindowFrame?)OfferWindowFrame.Wooden, (OfferBuildingMaterial?)OfferBuildingMaterial.Brick,
                    (OfferEnergyCertificate?)OfferEnergyCertificate.C, (Answer?)Answer.No)));
            Assert.That((after!.Floor, after.FloorPosition), Is.EqualTo(((int?)3, (OfferFloorPosition?)null)));
            Assert.That(after.WindowFrame, Is.EqualTo(OfferWindowFrame.Wooden));
        });
    }

    [Test]
    public async Task The_offer_list_shows_the_heating()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.Gas);
        _source.Details["2"] = new ParsedOfferDetails(Heating: Heating.District);
        await RunImport(client);

        var list = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items;

        Assert.That(list.Select(o => (o.Title, o.Heating)), Is.EquivalentTo(new (string, Heating?)[]
        {
            ("Small apartment", Heating.Gas),
            ("Large apartment", Heating.District),
        }));
    }

    [Test]
    public async Task The_offer_card_shows_the_changes_newest_first_with_enum_names()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.Gas, Features: [Feature.Lift]);
        await RunDetails(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(Heating: Heating.District, Features: [Feature.Lift, Feature.Balcony]);
        await RunDetails(client);
        var id = (await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json))!.Items.Single().Id;

        using var card = await client.GetFromJsonAsync<JsonDocument>($"/api/housing/offers/{id}", Json);
        var changes = card!.RootElement.GetProperty("changes").EnumerateArray()
            .Select(o => o.GetProperty("changes").EnumerateArray()
                .Select(c => (Field: c.GetProperty("field").GetString(), Before: c.GetProperty("before").ToString(), After: c.GetProperty("after").ToString()))
                .ToList())
            .ToList();

        Assert.That(changes, Is.EqualTo(new[]
        {
            new[] { ("features", """["Lift"]""", """["Balcony","Lift"]"""), ("heating", "Gas", "District") },
            new[] { ("price", "2200.00", "2000.00") },
        }));
    }

    [Test]
    public async Task A_short_outage_is_retried_and_the_run_goes_on()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)), QuickRetry);
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);
        _source.DetailTimeouts = 2;

        var run = await JobRuns.Run(client, Import);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That(run.Summary!.Counts["detailsFetched"], Is.EqualTo(2));
            Assert.That(run.Summary.Counts["detailsRetried"], Is.EqualTo(2));
        });
    }

    [Test]
    public async Task A_retry_that_would_pass_the_time_limit_ends_the_run_as_at_its_time_limit()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)),
            QuickRetry, ("Modules:Housing:Jobs:ImportNewOffers:TimeLimit", "00:01:00"));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.DetailTimeouts = 1;

        var run = await JobRuns.Run(client, Import);
        var blamed = await Scalar<long>("SELECT count(*) FROM housing.offer_detail_fetch");
        var later = await RunDetails(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That(run.Summary!.Counts["detailsFetched"], Is.Zero);
            Assert.That(blamed, Is.Zero);
            Assert.That(later, Is.EqualTo(new Fetched(1, 0)));
        });
    }

    [Test]
    public async Task A_rate_limited_portal_is_not_retried_and_ends_only_the_detail_pages()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)), QuickRetry);
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.DetailsRateLimited = true;

        var run = await JobRuns.Run(client, Import);

        Assert.Multiple(() =>
        {
            // The listing is saved; the scraping client already slows down before its next request.
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That((run.Summary!.Counts["added"], run.Summary.Counts["detailsFetched"]), Is.EqualTo((1, 0)));
            Assert.That(_source.DetailRequests, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Detail_pages_left_after_a_rate_limit_wait_for_the_next_run()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);
        _source.DetailsBeforeRateLimit = 1;

        var run = await JobRuns.Run(client, Import);
        _source.DetailsBeforeRateLimit = int.MaxValue;
        var next = await RunDetails(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That(run.Summary?.Counts["detailsFetched"], Is.EqualTo(1));
            Assert.That(next, Is.EqualTo(new Fetched(1, 0)));
        });
    }

    [Test]
    public async Task An_unreachable_portal_fails_the_run_and_blames_no_offer()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)),
            QuickRetry, ("Modules:Housing:DetailPages:Retries", "1"));
        using var client = factory.CreateClient();
        _source.Pages = [[Small, Large]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 1);
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);
        _source.DetailsUnavailable = true;

        var failedRuns = new List<JobRun>();
        for (var run = 0; run < 3; run++)
        {
            failedRuns.Add(await JobRuns.Run(client, Import));
        }

        var attempts = await Scalar<long>("SELECT count(*) FROM housing.offer_detail_fetch");
        _source.DetailsUnavailable = false;
        var later = await RunDetails(client);

        Assert.Multiple(() =>
        {
            Assert.That(failedRuns.Select(r => (r.Status, r.ErrorCode)),
                Is.All.EqualTo((JobRunStatus.Failed, (string?)ScrapingException.VpnRequired)));
            Assert.That(attempts, Is.Zero);
            Assert.That(later, Is.EqualTo(new Fetched(2, 0)));
        });
    }

    [Test]
    public async Task A_portal_refusing_every_page_stops_the_run_and_blames_no_offer()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [Enumerable.Range(1, FetchDetailsHandler.MaxFetchFailuresInRow + 2)
            .Select(i => Small with { ExternalId = $"{i}", Url = new Uri($"https://www.otodom.pl/pl/oferta/apartment-ID{i}") })
            .ToList()];
        _source.DetailsRefused = true;

        var run = await JobRuns.Run(client, Import);
        var blamed = await Scalar<long>("SELECT count(*) FROM housing.offer_detail_fetch");

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(blamed, Is.Zero);
        });
    }

    [Test]
    public async Task A_detail_page_saying_the_offer_is_removed_removes_it_without_stopping_the_run()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        // Newer than Large, so first in the queue; more than any limit of failures in a row.
        var removed = Enumerable.Range(1, FetchDetailsHandler.MaxMissingPagesInRow + 2)
            .Select(i => Small with { ExternalId = $"removed-{i}", Url = new Uri($"https://www.otodom.pl/pl/oferta/removed-ID{i}") })
            .ToList();
        _source.Pages = [[.. removed, Large]];
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);
        _source.RemovedOffers.UnionWith(removed.Select(o => o.ExternalId));

        var run = await JobRuns.Run(client, Import);
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);
        // Still on the listing, as when the portal answers 410 before it takes the offer off: the next run asks for none of them.
        _source.DetailRequests.Clear();
        await RunDetails(client);

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
            Assert.That(run.Summary!.Counts["detailsRemoved"], Is.EqualTo(removed.Count));
            Assert.That(run.Summary.Counts["detailsFetched"], Is.EqualTo(1));
            Assert.That(list!.TotalCount, Is.EqualTo(1));
            Assert.That(_source.DetailRequests, Is.Empty);
        });
    }

    [Test]
    public async Task Missing_pages_at_the_head_of_the_queue_do_not_stop_the_run()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        // Newer than Large, so first in the queue; without detail pages they answer 404.
        var missing = Enumerable.Range(1, FetchDetailsHandler.MaxFetchFailuresInRow + 2)
            .Select(i => Small with { ExternalId = $"missing-{i}", Url = new Uri($"https://www.otodom.pl/pl/oferta/missing-ID{i}") })
            .ToList();
        _source.Pages = [[.. missing, Large]];
        _source.Details["2"] = new ParsedOfferDetails(Floor: 2);

        var fetched = await RunDetails(client);

        Assert.That(fetched, Is.EqualTo(new Fetched(1, missing.Count)));
    }

    [Test]
    public async Task A_portal_answering_404_to_every_page_stops_the_run_and_blames_no_offer()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        // No detail pages: every fetch answers 404, as after the portal changed its URLs.
        _source.Pages = [Enumerable.Range(1, FetchDetailsHandler.MaxMissingPagesInRow + 2)
            .Select(i => Small with { ExternalId = $"{i}", Url = new Uri($"https://www.otodom.pl/pl/oferta/apartment-ID{i}") })
            .ToList()];

        var run = await JobRuns.Run(client, Import);
        var blamed = await Scalar<long>("SELECT count(*) FROM housing.offer_detail_fetch");

        Assert.Multiple(() =>
        {
            Assert.That(run.Status, Is.EqualTo(JobRunStatus.Failed));
            Assert.That(blamed, Is.Zero);
        });
    }

    [Test]
    public async Task Listing_tags_do_not_come_back_after_the_details_replaced_them()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small with { Features = [Feature.Garden] }]];
        _source.Details["1"] = new ParsedOfferDetails(Features: []);
        await RunDetails(client);

        await RunImport(client);

        Assert.That(await Scalar<long>("SELECT count(*) FROM housing.offer_feature"), Is.Zero);
    }

    [Test]
    public async Task A_failing_detail_page_is_retried_until_the_limit()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];

        // Every import run tries the detail page; the first one is also the one that finds the offer.
        var runs = new List<Fetched>();
        for (var run = 0; run < 4; run++)
        {
            runs.Add(await RunDetails(client));
        }

        var lastError = await Scalar<string?>("SELECT last_error FROM housing.offer_detail_fetch");

        Assert.Multiple(() =>
        {
            Assert.That(runs.Select(f => f.Failed), Is.EqualTo(new[] { 1, 1, 1, 0 }));
            Assert.That(lastError, Is.Not.Null);
        });
    }

    [Test]
    public async Task An_offer_that_used_up_its_attempts_is_tried_again_a_day_later()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];

        await RunImport(client);
        for (var run = 0; run < 3; run++)
        {
            await RunDetails(client);
        }

        _source.Details["1"] = new ParsedOfferDetails(Floor: 2);
        var sameDay = await RunDetails(client);
        await Sql("UPDATE housing.offer_detail_fetch SET attempted_at = attempted_at - interval '25 hours'");
        var dayLater = await RunDetails(client);

        Assert.Multiple(() =>
        {
            Assert.That(sameDay, Is.EqualTo(new Fetched(0, 0)));
            Assert.That(dayLater, Is.EqualTo(new Fetched(1, 0)));
        });
    }

    [Test]
    public async Task Reparse_restores_details_from_raw_pages()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 3, Features: [Feature.Garden]);
        await RunDetails(client);
        await Sql("UPDATE housing.offer SET floor = NULL; DELETE FROM housing.offer_feature;");

        var result = await RunReparse(client);

        var floor = await Scalar<int>("SELECT floor FROM housing.offer");
        var feature = await Scalar<int>("SELECT feature FROM housing.offer_feature");

        Assert.Multiple(() =>
        {
            Assert.That((result!.CaptureCount, result.FailedCount, result.DetailCount), Is.EqualTo((2, 0, 1)));
            Assert.That((floor, feature), Is.EqualTo((3, (int)Feature.Garden)));
        });
    }

    [Test]
    public async Task Content_changes_are_recorded_but_the_first_detail_page_and_bumps_are_not()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small with { Features = [Feature.Garden] }]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 3, AvailableFrom: new DateOnly(2026, 12, 1), Features: [Feature.Balcony]);
        await RunDetails(client);

        var cheaper = Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln, RentAmount = 500m, RentCurrency = Currency.Pln };
        _source.Pages = [[cheaper]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 4, AvailableFrom: new DateOnly(2027, 1, 1), Features: [Feature.Lift, Feature.Balcony]);
        await RunDetails(client);
        _source.Pages = [[cheaper with { ExternalUpdatedAt = At(13) }]];
        await RunImport(client);
        _source.Pages = [[cheaper with { ExternalUpdatedAt = At(13), PriceAmount = null, PriceCurrency = null }]];
        await RunImport(client);

        var logged = await Scalar<string>("""
            SELECT string_agg(key, ',' ORDER BY id, key)
            FROM housing.offer_change, jsonb_object_keys(changes) AS key
            """);
        var price = await Scalar<bool>("""
            SELECT array_agg(changes -> 'price' ORDER BY id) = ARRAY['[2200, 2000]', '[2000, null]']::jsonb[]
            FROM housing.offer_change WHERE changes ? 'price'
            """);
        var availableFrom = await Scalar<bool>("""
            SELECT changes -> 'available_from' = '["2026-12-01", "2027-01-01"]'
            FROM housing.offer_change WHERE changes ? 'available_from'
            """);
        var newFeatures = string.Join(",", new[] { (int)Feature.Balcony, (int)Feature.Lift }.Order());
        var features = await Scalar<bool>($"""
            SELECT changes -> 'features' = '[[{(int)Feature.Balcony}], [{newFeatures}]]'
            FROM housing.offer_change WHERE changes ? 'features'
            """);

        Assert.Multiple(() =>
        {
            Assert.That(logged, Is.EqualTo("price,rent,rent_currency,available_from,features,floor,price,price_currency"));
            Assert.That((price, availableFrom, features), Is.EqualTo((true, true, true)));
        });
    }

    [Test]
    public async Task Reparse_records_no_changes()
    {
        await using var factory = App(s => s.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source)));
        using var client = factory.CreateClient();
        _source.Pages = [[Small]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 3);
        await RunDetails(client);
        _source.Pages = [[Small with { PriceAmount = 2000m, PriceCurrency = Currency.Pln }]];
        _source.Details["1"] = new ParsedOfferDetails(Floor: 4);
        await RunDetails(client);
        var before = await Scalar<long>("SELECT count(*) FROM housing.offer_change");

        await RunReparse(client);

        Assert.Multiple(async () =>
        {
            Assert.That(before, Is.EqualTo(2));
            Assert.That(await Scalar<long>("SELECT count(*) FROM housing.offer_change"), Is.EqualTo(before));
        });
    }

    private void WithFakes(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IOfferSource>(_source));
        services.Replace(ServiceDescriptor.Singleton(_places));
        services.Replace(ServiceDescriptor.Singleton(_pointsOfInterest));
    }

    private WebApplicationFactory<Program> App(Action<IServiceCollection> services, params (string Key, string Value)[] settings) =>
        TestApp.WithAllModules(b =>
        {
            b.UseSetting($"ConnectionStrings:{DatabaseStatusEndpoint.ConnectionStringName}", DatabaseSetup.AppConnectionString)
                .UseSetting("Modules:Housing:RawCaptures:Path", _rawPath)
                .ConfigureTestServices(services);
            foreach (var (key, value) in settings)
            {
                b.UseSetting(key, value);
            }
        });

    // The test extracts have a handful of points; a real one has hundreds of thousands.
    private static readonly (string, string) FewPointsOfInterest = ("Modules:Housing:Jobs:ImportPointsOfInterest:MinPointsOfInterest", "1");

    private static readonly (string, string) QuickRetry = ("Modules:Housing:DetailPages:FirstRetrySeconds", "1");

    private static readonly (string, string) NoAreaCorrection = ("Modules:Housing:MonthlyCosts:AreaExponent", "0");

    private static async Task Sql(string sql)
    {
        await using var connection = new NpgsqlConnection(DatabaseSetup.AppConnectionString);
        await connection.ExecuteAsync(sql);
    }

    private static async Task<T> Scalar<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(DatabaseSetup.AppConnectionString);
        return (await connection.ExecuteScalarAsync<T>(sql))!;
    }

    // The only offer's card.
    private static async Task<OfferListItem> GetCardAsync(HttpClient client)
    {
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers", Json);
        return (await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{list!.Items.Single().Id}", Json))!;
    }

    private static async Task<Imported> RunImport(HttpClient client)
    {
        var run = await JobRuns.Run(client, Import);
        Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
        var counts = run.Summary!.Counts;
        return new Imported((int)counts["pages"], (int)counts["added"], (int)counts["updated"], (int)counts["unchanged"]);
    }

    private static async Task<ReparseResult> RunReparse(HttpClient client)
    {
        var run = await JobRuns.Run(client, Reparse);
        Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
        var counts = run.Summary!.Counts;
        return new ReparseResult(
            (int)counts["pages"], (int)counts["failedPages"], (int)counts["added"], (int)counts["updated"],
            (int)counts["unchanged"], (int)counts["skipped"], (int)counts["detailPages"]);
    }

    private static async Task<Fetched> RunDetails(HttpClient client)
    {
        var run = await JobRuns.Run(client, Import);
        Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
        return new Fetched((int)run.Summary!.Counts["detailsFetched"], (int)run.Summary.Counts["detailsFailed"]);
    }

    private static async Task<Scanned> RunScan(HttpClient client)
    {
        var run = await JobRuns.Run(client, Scan);
        Assert.That(run.Status, Is.EqualTo(JobRunStatus.Succeeded), run.ErrorCode);
        var counts = run.Summary!.Counts;
        return new Scanned((int)counts["pages"], (int)counts["added"], (int)counts["missed"], (int)counts["removed"]);
    }

    private static async Task<IReadOnlyList<string>> ListedTitles(HttpClient client, string query = "")
    {
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>($"/api/housing/offers{query}", Json);
        return list!.Items.Select(o => o.Title).ToList();
    }

    private static async Task<OfferListItem> CardOf(HttpClient client, string title)
    {
        var list = await client.GetFromJsonAsync<PagedResult<OfferListItem>>("/api/housing/offers?pageSize=100", Json);
        return (await client.GetFromJsonAsync<OfferListItem>($"/api/housing/offers/{list!.Items.Single(o => o.Title == title).Id}", Json))!;
    }

    private static async Task<MarketComparison> Market(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<MarketComparison>($"/api/housing/market/groups?{query}", Json))!;

    private static async Task<OfferFacets> Facets(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<OfferFacets>($"/api/housing/offers/facets{query}", Json))!;

    private static DateTimeOffset At(int hour) => new(2026, 11, 19, hour, 0, 0, TimeSpan.Zero);

    private sealed record Imported(int Pages, int Added, int Updated, int Unchanged);

    private sealed record Scanned(int Pages, int Added, int Missed, int Removed);

    private sealed record Fetched(int Count, int Failed);

    private sealed record FakePage(IReadOnlyList<ParsedOffer> Offers, bool IsLast);

    private sealed record FakeDetailPage(string ExternalId, ParsedOfferDetails Details);

    public enum ExtractProblem
    {
        DownloadFails,
        Empty,
        BreaksOffMidway,
    }

    // An extract that gives these points; with BreaksOffAfterPoints reading then fails, as when osmium stops midway.
    private sealed class ListExtract(IReadOnlyList<ParsedPointOfInterest> points, bool BreaksOffAfterPoints = false) : IPointOfInterestExtract
    {
        public int SkippedCount => 0;

        public async IAsyncEnumerable<ParsedPointOfInterest> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var point in points)
            {
                await Task.Yield();
                yield return point;
            }

            if (BreaksOffAfterPoints)
            {
                throw new PointOfInterestReadException(
                    new Failure(OsmPointOfInterestSource.Failed, "osmium export ended with exit code 1", FailureKind.Failed));
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    // An extract that stops after its points until released, so a test can do something while an import is in the middle.
    private sealed class HeldExtract(IReadOnlyList<ParsedPointOfInterest> points) : IPointOfInterestExtract
    {
        public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int SkippedCount => 0;

        public async IAsyncEnumerable<ParsedPointOfInterest> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var point in points)
            {
                yield return point;
            }

            Held.SetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeOfferSource : IOfferSource
    {
        // Each inner list is one results page, newest offers first.
        public IReadOnlyList<IReadOnlyList<ParsedOffer>> Pages { get; set; } = [[]];

        public Failure? ParseFailure { get; set; }

        public Source Source => Source.OtoDom;

        public Task<FetchResult> FetchListingPageAsync(int number, CancellationToken cancellationToken) =>
            Task.FromResult(new FetchResult(new RawPage(
                new Uri($"https://www.otodom.pl/pl/wyniki?page={number}"),
                CaptureKind.ListingPage,
                "application/json",
                200,
                JsonSerializer.SerializeToUtf8Bytes(new FakePage(Pages[number - 1], number == Pages.Count), Json))));

        // The personal data the anonymization rules know.
        public string MaskedName { get; set; } = "Kowalski";

        public RawPage Anonymize(RawPage page) =>
            page with { Content = Encoding.UTF8.GetBytes(AnonymizeText(Encoding.UTF8.GetString(page.Content))) };

        public string AnonymizeText(string text) => text.Replace(MaskedName, "***", StringComparison.Ordinal);

        public ParseResult Parse(RawPage page)
        {
            if (ParseFailure is not null)
            {
                return ParseResult.Failed(ParseFailure);
            }

            var parsed = JsonSerializer.Deserialize<FakePage>(page.Content, Json)!;
            return new ParseResult(parsed.Offers, 0, parsed.IsLast);
        }

        public LocationHint? LocationHintOf(string locationKey) => OtoDomLocation.HintOf(locationKey);

        // Detail pages by external id; an offer without an entry, or no longer listed, returns HTTP 404.
        public Dictionary<string, ParsedOfferDetails> Details { get; } = [];

        public List<string> DetailRequests { get; } = [];

        // The portal out of reach, e.g. no VPN.
        public bool DetailsUnavailable { get; set; }

        // The next detail requests that time out, before the portal answers again.
        public int DetailTimeouts { get; set; }

        // HTTP 429 on every detail request.
        public bool DetailsRateLimited { get; set; }

        // HTTP 429 on every detail request after this many.
        public int DetailsBeforeRateLimit { get; set; } = int.MaxValue;

        // HTTP 403 on every detail request, as when the portal blocks us.
        public bool DetailsRefused { get; set; }

        // External ids whose detail page answers HTTP 410: the portal removed the offer.
        public HashSet<string> RemovedOffers { get; } = [];

        public Task<FetchResult> FetchDetailPageAsync(Uri url, CancellationToken cancellationToken)
        {
            var externalId = Pages.SelectMany(p => p).FirstOrDefault(o => o.Url == url)?.ExternalId ?? url.ToString();
            DetailRequests.Add(externalId);
            if (DetailTimeouts > 0)
            {
                DetailTimeouts--;
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.NetworkError, "Timed out.", FailureKind.Unavailable)));
            }

            if (DetailsRateLimited || DetailRequests.Count > DetailsBeforeRateLimit)
            {
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.RateLimited, "HTTP 429.", FailureKind.RateLimited)));
            }

            if (DetailsUnavailable)
            {
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.VpnRequired, "No VPN.", FailureKind.Unavailable)));
            }

            if (DetailsRefused)
            {
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.HttpError, $"{url} returned HTTP 403.", FailureKind.Failed)));
            }

            if (RemovedOffers.Contains(externalId))
            {
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.HttpError, $"{url} returned HTTP 410.", FailureKind.Removed)));
            }

            if (!Details.TryGetValue(externalId, out var details))
            {
                return Task.FromResult(FetchResult.Failed(new Failure(ScrapingException.HttpError, $"{url} returned HTTP 404.", FailureKind.Missing)));
            }

            return Task.FromResult(new FetchResult(new RawPage(
                url, CaptureKind.DetailPage, "application/json", 200,
                JsonSerializer.SerializeToUtf8Bytes(new FakeDetailPage(externalId, details), Json))));
        }

        public DetailsParseResult ParseDetails(RawPage page)
        {
            var parsed = JsonSerializer.Deserialize<FakeDetailPage>(page.Content, Json)!;
            return new DetailsParseResult(parsed.ExternalId, parsed.Details);
        }
    }
}
