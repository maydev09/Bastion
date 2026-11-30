using System.Globalization;
using System.Text.Json;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Infrastructure.OtoDom;

public static class OtoDomDetailParser
{
    public static (string ExternalId, ParsedOfferDetails Details) Parse(string html)
    {
        var script = OtoDomListingParser.NextDataRegex().Match(html);
        if (!script.Success)
        {
            throw new OtoDomParseException("The page has no __NEXT_DATA__ script.");
        }

        using var document = OtoDomListingParser.ParseJson(script.Groups[1].Value);
        if (!OtoDomListingParser.TryGetPath(document.RootElement, out var ad, "props", "pageProps", "ad")
            || ad.ValueKind != JsonValueKind.Object
            || !ad.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number)
        {
            throw new OtoDomParseException("__NEXT_DATA__ has no props.pageProps.ad with an id.");
        }

        // An ended offer still has its page until the next full scan marks it removed; its details are not saved.
        var status = Text(ad, "status");
        if (status is not null && status != "active"
            || ad.TryGetProperty("shouldShowExpiredAdPage", out var expired) && expired.ValueKind == JsonValueKind.True)
        {
            throw new OtoDomParseException($"The offer is not active (status {status ?? "expired"}).");
        }

        // characteristics is a list of {key, value, currency} with plain values ("830", "floor_4", "2026-11-23").
        var characteristics = new Dictionary<string, JsonElement>();
        if (ad.TryGetProperty("characteristics", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (Text(item, "key") is { } key)
                {
                    characteristics[key] = item;
                }
            }
        }

        string? Value(string key) => characteristics.TryGetValue(key, out var item) ? Text(item, "value") : null;

        // Sellers type these by hand (a build year of 195014); an implausible number is kept only in RejectedValues,
        // under its housing.offer column name.
        var rejected = new Dictionary<string, string>();
        int? NumberBetween(string column, string? value, int min, int max)
        {
            // An empty value says nothing, like a missing one: unknown, not rejected.
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (Integer(value) is { } number && number >= min && number <= max)
            {
                return number;
            }

            rejected[column] = value;
            return null;
        }

        // A value from a list that the parser does not know (one the portal added) leaves the field empty and is kept as
        // written in RejectedValues under the column name, so it shows up and can be mapped; parsing the stored pages
        // again then fills the field.
        T? Known<T>(string column, string? value, Func<string, T?> map)
            where T : struct
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            if (map(value) is { } known)
            {
                return known;
            }

            rejected[column] = value;
            return null;
        }

        // An amount in a currency the parser does not know is no money: it stays empty, and the currency goes to
        // RejectedValues like any unknown value (rent_currency, deposit_currency).
        Money? MoneyOf(string key)
        {
            if (!characteristics.TryGetValue(key, out var item) || Decimal(Text(item, "value")) is not { } amount)
            {
                return null;
            }

            return Known($"{key}_currency", Text(item, "currency"), CurrencyOf) is { } currency ? new Money(amount, currency) : null;
        }

        // Planned buildings have future years; the oldest tenements to let are a few hundred years old.
        var buildYear = NumberBetween("build_year", Value("build_year"), 1000, 2100);
        var buildingFloors = NumberBetween("building_floors", Value("building_floors_num"), 0, 100);

        // mapDetails.radius is a JSON number (meters around the point), not text like the characteristics.
        OtoDomListingParser.TryGetPath(ad, out var location, "location");
        var radius = OtoDomListingParser.TryGetPath(location, out var radiusValue, "mapDetails", "radius")
            && radiusValue.ValueKind != JsonValueKind.Null
            ? NumberBetween("location_radius_m", radiusValue.ToString(), 0, 100_000)
            : null;

        var rent = MoneyOf("rent");
        var deposit = MoneyOf("deposit");

        // The price is read from the listing, whose parser cannot report an unknown currency; the detail page shows the
        // same price, so its unknown currency is recorded here (the listing leaves the price empty).
        if (characteristics.TryGetValue("price", out var price))
        {
            Known("price_currency", Text(price, "currency"), CurrencyOf);
        }

        // ad.owner is the seller's account: a numeric id and a type, also of a private person (OtoDomAnonymizer masks only
        // the name, photo and address). referenceId is the seller's own number of the offer, "" when not given.
        OtoDomListingParser.TryGetPath(ad, out var owner, "owner");
        var sellerId = owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty("id", out var ownerId) && ownerId.ValueKind == JsonValueKind.Number
            ? ownerId.GetRawText()
            : null;
        var reference = Text(ad, "referenceId")?.Trim();

        // floor_no gives either a floor number or, without one, where the flat lies.
        var floorValue = Value("floor_no");
        var floor = Floor(floorValue);
        var floorPosition = FloorPositionOf(floorValue);
        if (!string.IsNullOrWhiteSpace(floorValue) && floor is null && floorPosition is null)
        {
            rejected["floor"] = floorValue;
        }

        var buildingType = Known("building_type", Value("building_type"), BuildingTypeOf);
        var heating = Known("heating", Value("heating"), HeatingOf);
        var condition = Known("condition", Value("construction_status"), ConditionOf);
        var sellerType = Known("seller_type", Text(owner, "type"), SellerTypeOf);
        var windowFrame = Known("window_frame", Value("windows_type"), WindowFrameOf);
        var buildingMaterial = Known("building_material", Value("building_material"), BuildingMaterialOf);
        var energyCertificate = Known("energy_certificate", Value("energy_certificate"), EnergyCertificateOf);
        OtoDomListingParser.TryGetPath(ad, out var students, "attributes", "rent_to_students");
        var rentToStudents = Known("rent_to_students", students.ValueKind == JsonValueKind.String ? students.GetString() : null, RentToStudentsOf);
        var features = Features(ad, rejected);

        var details = new ParsedOfferDetails(
            rent?.Amount,
            rent?.Currency,
            deposit?.Amount,
            deposit?.Currency,
            DateOnly.TryParseExact(Value("free_from"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from) ? from : null,
            floor,
            buildingFloors,
            buildYear,
            buildingType,
            heating,
            condition,
            Coordinate(location, "latitude"),
            Coordinate(location, "longitude"),
            radius,
            Text(ad, "description"),
            features,
            Furnished(ad),
            rejected.Count > 0 ? rejected : null,
            sellerId,
            sellerType,
            string.IsNullOrEmpty(reference) ? null : reference,
            floorPosition,
            windowFrame,
            buildingMaterial,
            energyCertificate,
            rentToStudents,
            ListingFeatures(ad, Value("remote_services")));
        return (id.GetRawText(), details);
    }

    // "ground_floor", "floor_1" … "floor_10", "floor_higher_10" (no exact floor), "cellar", "garret".
    private static int? Floor(string? value) => value switch
    {
        "cellar" => -1,
        "ground_floor" => 0,
        _ when value?.StartsWith("floor_", StringComparison.Ordinal) == true => Integer(value["floor_".Length..]),
        _ => null,
    };

    private static OfferFloorPosition? FloorPositionOf(string? value) => value switch
    {
        "floor_higher_10" => OfferFloorPosition.AboveTenth,
        "garret" => OfferFloorPosition.Attic,
        _ => null,
    };

    private static OfferWindowFrame? WindowFrameOf(string? value) => value switch
    {
        "plastic" => OfferWindowFrame.Plastic,
        "wooden" => OfferWindowFrame.Wooden,
        "aluminium" => OfferWindowFrame.Aluminum,
        _ => null,
    };

    private static OfferBuildingMaterial? BuildingMaterialOf(string? value) => value switch
    {
        "brick" => OfferBuildingMaterial.Brick,
        "breezeblock" => OfferBuildingMaterial.HollowBlock,
        "concrete_plate" => OfferBuildingMaterial.LargePanel,
        "concrete" => OfferBuildingMaterial.Concrete,
        "silikat" => OfferBuildingMaterial.SandLimeBrick,
        "reinforced_concrete" => OfferBuildingMaterial.ReinforcedConcrete,
        "cellular_concrete" => OfferBuildingMaterial.AeratedConcrete,
        "hydroton" => OfferBuildingMaterial.ExpandedClay,
        "wood" => OfferBuildingMaterial.Wood,
        "other" => OfferBuildingMaterial.Other,
        _ => null,
    };

    private static OfferEnergyCertificate? EnergyCertificateOf(string? value) => value switch
    {
        "aplus" => OfferEnergyCertificate.APlus,
        "a" => OfferEnergyCertificate.A,
        "b" => OfferEnergyCertificate.B,
        "bminus" => OfferEnergyCertificate.BMinus,
        "c" => OfferEnergyCertificate.C,
        "d" => OfferEnergyCertificate.D,
        "e" => OfferEnergyCertificate.E,
        "f" => OfferEnergyCertificate.F,
        "g" => OfferEnergyCertificate.G,
        "exempt" => OfferEnergyCertificate.Exempt,
        _ => null,
    };

    // ad.attributes.rent_to_students is "1" or "0". About 1 page in 100 of those with the field has "y", which the page
    // shows as "no" although the seller probably meant yes, so it stays unknown.
    private static Answer? RentToStudentsOf(string? value) => value switch
    {
        "1" => Answer.Yes,
        "0" => Answer.No,
        _ => null,
    };

    private static BuildingType? BuildingTypeOf(string? value) => value switch
    {
        "block" => BuildingType.Block,
        "tenement" => BuildingType.Tenement,
        "apartment" => BuildingType.Apartment,
        "house" => BuildingType.House,
        "loft" => BuildingType.Loft,
        "ribbon" => BuildingType.Terraced,
        "infill" => BuildingType.Infill,
        "other" => BuildingType.Other,
        _ => null,
    };

    private static OfferSellerType? SellerTypeOf(string? value) => value switch
    {
        "agency" => OfferSellerType.Agency,
        "private" => OfferSellerType.Private,
        "developer" => OfferSellerType.Developer,
        _ => null,
    };

    private static Heating? HeatingOf(string? value) => value switch
    {
        "urban" => Heating.District,
        "gas" => Heating.Gas,
        "electrical" => Heating.Electric,
        "boiler_room" => Heating.BoilerRoom,
        "tiled_stove" => Heating.TiledStove,
        "other" => Heating.Other,
        _ => null,
    };

    private static Condition? ConditionOf(string? value) => value switch
    {
        "ready_to_use" => Condition.ReadyToUse,
        "to_renovation" => Condition.ToRenovate,
        "to_completion" => Condition.ToFinish,
        _ => null,
    };

    // additionalInformation is a list of {label, values}; values look like "extras_types::balcony" or
    // "security_types-102::monitoring". Air conditioning comes as "extras_types::air_conditioning" inside
    // equipment_types, so only the part after "::" counts.
    private static readonly string[] FeatureGroups = ["extras_types", "equipment_types", "media_types", "security_types"];

    // Null when the page has none of the groups: unknown, so the stored amenities are kept. Amenities the parser does not
    // know go to rejected under "features", joined by commas; furniture is no amenity but the furnished field.
    private static List<Feature>? Features(JsonElement ad, Dictionary<string, string> rejected)
    {
        if (ReadGroups(ad) is not { } groups)
        {
            return null;
        }

        var features = new List<Feature>();
        var unknown = new List<string>();
        foreach (var value in groups.Where(g => FeatureGroups.Contains(g.Key)).SelectMany(g => g.Value))
        {
            if (FeatureOf(value) is { } feature)
            {
                if (!features.Contains(feature))
                {
                    features.Add(feature);
                }
            }
            else if (value != "furniture" && !unknown.Contains(value))
            {
                unknown.Add(value);
            }
        }

        if (unknown.Count > 0)
        {
            rejected["features"] = string.Join(',', unknown);
        }

        return groups.Keys.Any(FeatureGroups.Contains) ? features : null;
    }

    // What the listing itself offers, known on every detail page: ad.floorPlans (image links), ad.links.videoUrl and
    // walkaroundUrl ("" when none), and the characteristic remote_services ("1").
    private static List<Feature> ListingFeatures(JsonElement ad, string? remoteServices)
    {
        var features = new List<Feature>();
        if (ad.TryGetProperty("floorPlans", out var plans) && plans.ValueKind == JsonValueKind.Array && plans.GetArrayLength() > 0)
        {
            features.Add(Feature.FloorPlan);
        }

        OtoDomListingParser.TryGetPath(ad, out var links, "links");
        if (!string.IsNullOrEmpty(Text(links, "videoUrl")))
        {
            features.Add(Feature.Video);
        }

        if (!string.IsNullOrEmpty(Text(links, "walkaroundUrl")))
        {
            features.Add(Feature.VirtualTour);
        }

        if (remoteServices == "1")
        {
            features.Add(Feature.RemoteService);
        }

        return features;
    }

    // OtoDom has no furnished field, only "furniture" among the equipment the advertiser ticked: other equipment
    // without it means an unfurnished apartment, no equipment at all means not stated.
    private static Answer? Furnished(JsonElement ad)
    {
        if (ReadGroups(ad) is not { } groups)
        {
            return null;
        }

        var values = groups.Where(g => FeatureGroups.Contains(g.Key)).SelectMany(g => g.Value).ToList();
        var equipment = groups.GetValueOrDefault("equipment_types") ?? [];
        return values.Contains("furniture") ? Answer.Yes
            : equipment.Count > 0 ? Answer.No
            : Answer.NotStated;
    }

    // Each group's values without their "group::" prefix; null without additionalInformation.
    private static Dictionary<string, List<string>>? ReadGroups(JsonElement ad)
    {
        if (!ad.TryGetProperty("additionalInformation", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var groups = new Dictionary<string, List<string>>();
        foreach (var group in list.EnumerateArray())
        {
            if (Text(group, "label") is not { } label
                || !group.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            groups[label] = values.EnumerateArray()
                .Select(v => v.ValueKind == JsonValueKind.String ? v.GetString()! : "")
                .Where(v => v.Contains("::", StringComparison.Ordinal))
                .Select(v => v[(v.IndexOf("::", StringComparison.Ordinal) + 2)..])
                .ToList();
        }

        return groups;
    }

    private static Feature? FeatureOf(string value) => value switch
    {
        "balcony" => Feature.Balcony,
        "terrace" => Feature.Terrace,
        "garden" => Feature.Garden,
        "lift" => Feature.Lift,
        "basement" => Feature.Basement,
        "garage" => Feature.Parking,
        "air_conditioning" => Feature.AirConditioning,
        "dishwasher" => Feature.Dishwasher,
        "tv" => Feature.Television,
        "washing_machine" => Feature.WashingMachine,
        "fridge" => Feature.Fridge,
        "stove" => Feature.Stove,
        "oven" => Feature.Oven,
        "separate_kitchen" => Feature.SeparateKitchen,
        "usable_room" => Feature.UsableRoom,
        "two_storey" => Feature.TwoStorey,
        "internet" => Feature.Internet,
        "cable-television" => Feature.CableTelevision,
        "phone" => Feature.Phone,
        "entryphone" => Feature.Entryphone,
        "monitoring" => Feature.Monitoring,
        "closed_area" => Feature.ClosedArea,
        "anti_burglary_door" => Feature.AntiBurglaryDoor,
        "alarm" => Feature.Alarm,
        "roller_shutters" => Feature.RollerShutters,
        "non_smokers_only" => Feature.NonSmokersOnly,
        _ => null,
    };

    private static Currency? CurrencyOf(string? value) => value switch
    {
        "PLN" => Currency.Pln,
        "EUR" => Currency.Eur,
        _ => null,
    };

    private static decimal? Coordinate(JsonElement location, string name) =>
        OtoDomListingParser.TryGetPath(location, out var number, "coordinates", name) && number.ValueKind == JsonValueKind.Number
            ? number.GetDecimal()
            : null;

    private static decimal? Decimal(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static int? Integer(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var text) && text.ValueKind == JsonValueKind.String
            ? text.GetString()
            : null;
}
