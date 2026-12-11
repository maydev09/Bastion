using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bastion.BuildingBlocks.Jobs;
using Bastion.BuildingBlocks.Scraping;
using Bastion.Modules.Housing.Api;
using Bastion.Modules.Housing.Application;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.AnonymizeStoredData;
using Bastion.Modules.Housing.Application.CostComparisons;
using Bastion.Modules.Housing.Application.Currencies;
using Bastion.Modules.Housing.Application.DerivedData;
using Bastion.Modules.Housing.Application.FetchDetails;
using Bastion.Modules.Housing.Application.ImportOffers;
using Bastion.Modules.Housing.Application.ImportPlaces;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;
using Bastion.Modules.Housing.Application.LinkPlaces;
using Bastion.Modules.Housing.Application.ListOffers;
using Bastion.Modules.Housing.Application.ListPlaces;
using Bastion.Modules.Housing.Application.MarketStatistics;
using Bastion.Modules.Housing.Application.MonthlyCosts;
using Bastion.Modules.Housing.Application.OfferDuplicates;
using Bastion.Modules.Housing.Application.RankOffers;
using Bastion.Modules.Housing.Application.StatisticsExclusions;
using Bastion.Modules.Housing.Application.Surroundings;
using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Application.RawCaptures;
using Bastion.Modules.Housing.Application.ReparseOffers;
using Bastion.Modules.Housing.Infrastructure.Files;
using Bastion.Modules.Housing.Infrastructure.Jobs;
using Bastion.Modules.Housing.Infrastructure.Osm;
using Bastion.Modules.Housing.Infrastructure.OtoDom;
using Bastion.Modules.Housing.Infrastructure.Repositories;
using Bastion.Modules.Housing.Infrastructure.Wikidata;
using Bastion.Platform.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;

namespace Bastion.Modules.Housing;

public sealed class HousingModule : IModule
{
    private const string Schema = "housing";

    public string Name => "Housing";

    public string RoutePrefix => "housing";

    public void AddServices(IServiceCollection services, IConfiguration moduleSection)
    {
        services.AddScraping();
        services.AddOptions<OtoDomOptions>()
            .Bind(moduleSection.GetSection(OtoDomOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ImportNewOffersOptions>()
            .Bind(moduleSection.GetSection(ImportNewOffersOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<SyncAllOffersOptions>()
            .Bind(moduleSection.GetSection(SyncAllOffersOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<DetailPageOptions>()
            .Bind(moduleSection.GetSection(DetailPageOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RawCaptureOptions>()
            .Bind(moduleSection.GetSection(RawCaptureOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<RawCaptureRetentionOptions>()
            .Bind(moduleSection.GetSection(RawCaptureRetentionOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<WikidataOptions>()
            .Bind(moduleSection.GetSection(WikidataOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<PlaceOptions>()
            .Bind(moduleSection.GetSection(PlaceOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<PlaceSizeOptions>()
            .Bind(moduleSection.GetSection(PlaceSizeOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<CurrencyRateOptions>()
            .Bind(moduleSection.GetSection(CurrencyRateOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<MonthlyCostOptions>()
            .Bind(moduleSection.GetSection(MonthlyCostOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<StatisticsExclusionOptions>()
            .Bind(moduleSection.GetSection(StatisticsExclusionOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<OfferDuplicateOptions>()
            .Bind(moduleSection.GetSection(OfferDuplicateOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<CostComparisonOptions>()
            .Bind(moduleSection.GetSection(CostComparisonOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<ImportPointsOfInterestOptions>()
            .Bind(moduleSection.GetSection(ImportPointsOfInterestOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<SurroundingsOptions>()
            .Bind(moduleSection.GetSection(SurroundingsOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<MarketStatisticsOptions>()
            .Bind(moduleSection.GetSection(MarketStatisticsOptions.Section))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddSingleton<IOfferSource, OtoDomSource>();
        services.AddSingleton<OfferSources>();

        services.AddHttpClient<WikidataClient>((provider, http) =>
        {
            var wikidata = provider.GetRequiredService<IOptions<WikidataOptions>>().Value;
            http.BaseAddress = wikidata.QueryUrl;
            http.Timeout = TimeSpan.FromSeconds(wikidata.TimeoutSeconds);
            http.DefaultRequestHeaders.UserAgent.ParseAdd(wikidata.UserAgent);
        }).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All });
        services.AddTransient<IPlaceSource, WikidataPlaceSource>();
        // The download has its own time limit (DownloadTimeoutMinutes), longer than any HttpClient default.
        services.AddHttpClient<IPointOfInterestSource, OsmPointOfInterestSource>(http =>
        {
            http.Timeout = Timeout.InfiniteTimeSpan;
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Bastion/1.0");
        });

        services.AddSingleton<IOfferRepository, OfferRepository>();
        services.AddSingleton<IPlaceRepository, PlaceRepository>();
        services.AddSingleton<IRawCaptureRepository, RawCaptureRepository>();
        services.AddSingleton<IMonthlyCostRepository, MonthlyCostRepository>();
        services.AddSingleton<IStatisticsExclusionRepository, StatisticsExclusionRepository>();
        services.AddSingleton<IOfferDuplicateRepository, OfferDuplicateRepository>();
        services.AddSingleton<ICostComparisonRepository, CostComparisonRepository>();
        services.AddSingleton<IPointOfInterestRepository, PointOfInterestRepository>();
        services.AddSingleton<IOfferTextRepository, OfferTextRepository>();
        services.AddSingleton<IRawCaptureFileStorage, RawCaptureFileStorage>();
        services.AddSingleton<RawCaptureService>();
        // Singletons: DerivedDataService holds the lock that lets one calculation run at a time.
        services.AddSingleton<MonthlyCostService>();
        services.AddSingleton<StatisticsExclusionService>();
        services.AddSingleton<OfferDuplicateService>();
        services.AddSingleton<CostComparisonService>();
        services.AddSingleton<SurroundingsService>();
        services.AddSingleton<DerivedDataService>();
        services.AddTransient<ImportOffersHandler>();
        services.AddTransient<FetchDetailsHandler>();
        services.AddTransient<ReparseOffersHandler>();
        services.AddTransient<AnonymizeStoredDataHandler>();
        services.AddTransient<ImportPlacesHandler>();
        services.AddTransient<LinkPlacesHandler>();
        services.AddTransient<ImportPointsOfInterestHandler>();
        services.AddTransient<ListOffersHandler>();
        services.AddTransient<RankOffersHandler>();
        services.AddTransient<MarketStatisticsHandler>();
        services.AddTransient<ListPlacesHandler>();

        // Enum values as names, as in the HTTP API. Shorter for an LLM than the HTTP API: no null keys (the tool descriptions
        // say a missing key is not known), letters as they are instead of \u escapes (the result is never put in HTML).
        var toolJson = new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
        {
            Converters = { new JsonStringEnumConverter() },
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        // The tools link to the offer cards on the address the client used (HousingTools).
        services.AddHttpContextAccessor();
        services.AddMcpServer(options => options.ServerInstructions += " " + HousingTools.Instructions).WithTools<HousingTools>(toolJson);

        services.AddJobs(Schema, moduleSection)
            .Add<ImportNewOffersJob>(ImportNewOffersJob.Name)
            .Add<SyncAllOffersJob>(SyncAllOffersJob.Name)
            .Add<ReparseOffersJob>(ReparseOffersJob.Name)
            .Add<AnonymizeStoredDataJob>(AnonymizeStoredDataJob.Name)
            .Add<RawCaptureRetentionJob>(RawCaptureRetentionJob.Name)
            .Add<ImportPlacesJob>(ImportPlacesJob.Name)
            .Add<LinkPlacesJob>(LinkPlacesJob.Name)
            .Add<ImportPointsOfInterestJob>(ImportPointsOfInterestJob.Name)
            .Add<RecalculateDerivedDataJob>(RecalculateDerivedDataJob.Name);
    }

    public void MapEndpoints(IEndpointRouteBuilder moduleGroup)
    {
        OfferEndpoints.Map(moduleGroup);
        MarketEndpoints.Map(moduleGroup);
        moduleGroup.MapJobs(Schema);
    }
}
