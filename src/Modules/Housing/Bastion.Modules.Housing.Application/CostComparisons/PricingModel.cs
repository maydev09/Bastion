using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.CostComparisons;

// What a flat's monthly cost is expected to be from what it is (a hedonic model, as price indices of flats are made):
// ln(monthly cost) = the effects of its attributes (area, rooms, build year, floor, building, condition, furnished,
// seller, amenities, heating, an incomplete cost) + the effect of where it lies (voivodeship, place, district,
// neighborhood). The attributes are a median regression (iteratively reweighted least squares), so a few absurd prices
// do not pull it; a location's effect is the median of what the attributes and the wider locations leave, pulled toward
// its parent by LocationPull offers, so a district of three offers keeps nearly the effect of its place. Heating and
// an incomplete cost (MonthlyCostCertainty) stand for what the monthly cost leaves out: a flat that heats itself, or
// whose rent is 0 or too low to hold the building's bills, pays them on top, so its cost is lower for the same flat.
// Without them such flats scored as bargains (2026-12-08, average score: own gas heating 57, electric 61,
// "bezczynszowe" 76, district 49; with them 46 to 51; the model learned about -8%, -9% and -18%; median error out of
// sample 9.9% -> 9.7%). An incomplete cost for any reason, not only "bezczynszowe" in the text (2026-12-09): error
// 9.73% -> 9.60%, for the incomplete costs themselves 17.9% -> 14.5%. Measured before that on the stored offers (2026-12-07, 24 367 counted, each flat priced by a
// model fit without it, 10 folds): the expected cost misses the offer's own by 9.2% (median), the 20 nearest
// comparables alone by 10.5%. The scores use one fit on all flats, the scored one included: its own price then counts
// in its locations' medians (a neighborhood of 2 offers moves a fifth of the way toward them), so in small locations
// the expected cost leans a little toward the offer's own and the score toward 50; with the comparables it then misses
// by 8.5% instead of 8.9%. These are asking prices, not rents paid.
public sealed class PricingModel
{
    // A location's own offers count against this many offers at its parent's level; values from 3 to 20 changed nothing.
    private const double LocationPull = 8;

    // Keeps an attribute few offers have from a large effect (ridge penalty on the attribute columns).
    private const double AttributePull = 1;

    private const int Rounds = 12;
    private const int ReweightSteps = 3;

    // A residual below this weighs as this much, so an offer exactly on the line does not take all the weight.
    private const double MinResidual = 0.02;

    private static readonly Feature[] WeighedFeatures =
    [
        Feature.Balcony, Feature.Terrace, Feature.Garden, Feature.Lift, Feature.Basement, Feature.Parking,
        Feature.AirConditioning, Feature.Dishwasher, Feature.WashingMachine, Feature.SeparateKitchen, Feature.ClosedArea,
        Feature.Monitoring, Feature.AntiBurglaryDoor, Feature.TwoStorey,
    ];

    // The location levels from the widest; each one's effect is measured on what the wider ones leave.
    private static readonly Func<ComparisonInput, int?>[] Locations =
    [
        o => (int?)o.Voivodeship,
        o => o.PlaceId,
        o => o.DistrictId,
        o => o.NeighborhoodId,
    ];

    private readonly double _meanLogArea;
    private readonly double[] _coefficients;
    private readonly Dictionary<int, double>[] _locationEffects;

    private PricingModel(double meanLogArea, double[] coefficients, Dictionary<int, double>[] locationEffects)
    {
        _meanLogArea = meanLogArea;
        _coefficients = coefficients;
        _locationEffects = locationEffects;
    }

    private enum FloorRange
    {
        NotKnown,
        Ground,
        Low,
        Middle,
        High,
        Top,
        Attic,
    }

    // From offers with an area and a monthly cost above zero, each flat once.
    public static PricingModel Fit(IReadOnlyList<ComparisonInput> offers)
    {
        var meanLogArea = offers.Average(o => Math.Log((double)o.AreaM2));
        var attributes = offers.Select(o => DescribeAttributes(o, meanLogArea)).ToArray();
        var logCosts = offers.Select(o => Math.Log((double)o.Total)).ToArray();
        var coefficients = new double[attributes[0].Length];
        var locationEffects = Locations.Select(_ => new Dictionary<int, double>()).ToArray();
        var location = new double[offers.Count];

        for (var round = 0; round < Rounds; round++)
        {
            var withoutLocation = logCosts.Select((cost, i) => cost - location[i]).ToArray();
            coefficients = FitMedianRegression(attributes, withoutLocation, coefficients, firstFit: round == 0);

            Array.Clear(location);
            for (var level = 0; level < Locations.Length; level++)
            {
                var left = logCosts.Select((cost, i) => cost - Multiply(attributes[i], coefficients) - location[i]).ToArray();
                locationEffects[level] = MeasureLocationEffects(offers, Locations[level], left);
                for (var i = 0; i < offers.Count; i++)
                {
                    location[i] += LookUp(locationEffects[level], Locations[level](offers[i]));
                }
            }
        }

        return new PricingModel(meanLogArea, coefficients, locationEffects);
    }

    // False when the fit gave no usable numbers (an equation system it could not solve on this sample).
    public bool IsSolved() =>
        _coefficients.All(double.IsFinite) && _locationEffects.All(level => level.Values.All(double.IsFinite));

    // ln of the expected monthly cost in PLN; a location the model has not seen adds nothing (its parent's effect stands).
    public double PredictLogCost(ComparisonInput offer)
    {
        var prediction = Multiply(DescribeAttributes(offer, _meanLogArea), _coefficients);
        for (var level = 0; level < Locations.Length; level++)
        {
            prediction += LookUp(_locationEffects[level], Locations[level](offer));
        }

        return prediction;
    }

    // The attribute columns: a constant, ln(area) around its mean and its square (the cost per m² falls faster for big flats),
    // then 1 or 0 for each value of a category against a usual one (2 rooms, build year not known, floors 1 to 3, a block of
    // flats, ready to use, furnished, an agency, district heating), for each weighed amenity, and for an incomplete cost.
    private static double[] DescribeAttributes(ComparisonInput o, double meanLogArea)
    {
        var area = Math.Log((double)o.AreaM2) - meanLogArea;
        var year = o.BuildYear;
        var floor = DescribeFloor(o);
        return
        [
            1, area, area * area,
            Flag(o.Rooms == 1), Flag(o.Rooms == 3), Flag(o.Rooms == 4), Flag(o.Rooms >= 5),
            Flag(year <= 1945), Flag(year is > 1945 and <= 1970), Flag(year is > 1970 and <= 1990),
            Flag(year is > 1990 and <= 2005), Flag(year is > 2005 and <= 2015), Flag(year > 2015),
            Flag(floor == FloorRange.Ground), Flag(floor == FloorRange.Middle), Flag(floor == FloorRange.High),
            Flag(floor == FloorRange.Top), Flag(floor == FloorRange.Attic), Flag(floor == FloorRange.NotKnown),
            Flag(o.BuildingType == BuildingType.Tenement), Flag(o.BuildingType == BuildingType.Apartment),
            Flag(o.BuildingType == BuildingType.House), Flag(o.BuildingType == BuildingType.Loft),
            Flag(o.BuildingType == BuildingType.Terraced), Flag(o.BuildingType == BuildingType.Infill),
            Flag(o.BuildingType == BuildingType.Other), Flag(o.BuildingType is null),
            Flag(o.Condition == Condition.ToRenovate), Flag(o.Condition == Condition.ToFinish), Flag(o.Condition is null),
            Flag(o.Furnished == Answer.No), Flag(o.Furnished is null or Answer.NotStated),
            Flag(o.SellerType == OfferSellerType.Private), Flag(o.SellerType == OfferSellerType.Developer), Flag(o.SellerType is null),
            .. WeighedFeatures.Select(feature => Flag(o.Features.Contains(feature))),
            Flag(o.Heating == Heating.Gas), Flag(o.Heating == Heating.Electric), Flag(o.Heating == Heating.BoilerRoom),
            Flag(o.Heating is Heating.TiledStove or Heating.Other), Flag(o.Heating is null),
            Flag(o.Certainty == MonthlyCostCertainty.Incomplete),
        ];
    }

    private static FloorRange DescribeFloor(ComparisonInput o) => o switch
    {
        { FloorPosition: OfferFloorPosition.Attic } => FloorRange.Attic,
        { FloorPosition: OfferFloorPosition.AboveTenth } => FloorRange.High,
        { Floor: null } => FloorRange.NotKnown,
        { Floor: <= 0 } => FloorRange.Ground,
        { Floor: { } floor, BuildingFloors: int top and > 1 } when floor >= top => FloorRange.Top,
        { Floor: <= 3 } => FloorRange.Low,
        { Floor: <= 10 } => FloorRange.Middle,
        _ => FloorRange.High,
    };

    private static double Flag(bool value) => value ? 1 : 0;

    // Median regression by reweighted least squares: each offer weighs 1 / |its residual|, so the squares become absolute
    // values. The first fit starts from plain least squares (equal weights).
    private static double[] FitMedianRegression(double[][] attributes, double[] values, double[] start, bool firstFit)
    {
        var coefficients = start;
        var columns = coefficients.Length;
        for (var step = 0; step < ReweightSteps; step++)
        {
            var matrix = new double[columns, columns];
            var vector = new double[columns];
            for (var i = 0; i < attributes.Length; i++)
            {
                var row = attributes[i];
                var weight = firstFit && step == 0 ? 1 : 1 / Math.Max(Math.Abs(values[i] - Multiply(row, coefficients)), MinResidual);
                for (var a = 0; a < columns; a++)
                {
                    if (row[a] == 0)
                    {
                        continue;
                    }

                    var weighted = weight * row[a];
                    vector[a] += weighted * values[i];
                    for (var b = 0; b <= a; b++)
                    {
                        matrix[a, b] += weighted * row[b];
                    }
                }
            }

            // The constant and the area stay free; the area columns get a token penalty only so a sample of one area solves.
            matrix[1, 1] += 1e-6;
            matrix[2, 2] += 1e-6;
            for (var a = 3; a < columns; a++)
            {
                matrix[a, a] += AttributePull;
            }

            coefficients = SolveSymmetric(matrix, vector);
        }

        return coefficients;
    }

    // Solves matrix × x = vector for a symmetric positive definite matrix given by its lower triangle (Cholesky).
    private static double[] SolveSymmetric(double[,] matrix, double[] vector)
    {
        var n = vector.Length;
        var lower = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j <= i; j++)
            {
                var sum = matrix[i, j];
                for (var k = 0; k < j; k++)
                {
                    sum -= lower[i, k] * lower[j, k];
                }

                lower[i, j] = i == j ? Math.Sqrt(sum) : sum / lower[j, j];
            }
        }

        var forward = new double[n];
        for (var i = 0; i < n; i++)
        {
            var sum = vector[i];
            for (var k = 0; k < i; k++)
            {
                sum -= lower[i, k] * forward[k];
            }

            forward[i] = sum / lower[i, i];
        }

        var solution = new double[n];
        for (var i = n - 1; i >= 0; i--)
        {
            var sum = forward[i];
            for (var k = i + 1; k < n; k++)
            {
                sum -= lower[k, i] * solution[k];
            }

            solution[i] = sum / lower[i, i];
        }

        return solution;
    }

    // The median residual of each location's offers, times n / (n + LocationPull).
    private static Dictionary<int, double> MeasureLocationEffects(
        IReadOnlyList<ComparisonInput> offers, Func<ComparisonInput, int?> location, double[] residuals)
    {
        var byLocation = new Dictionary<int, List<double>>();
        for (var i = 0; i < offers.Count; i++)
        {
            if (location(offers[i]) is not { } key)
            {
                continue;
            }

            if (!byLocation.TryGetValue(key, out var values))
            {
                values = [];
                byLocation[key] = values;
            }

            values.Add(residuals[i]);
        }

        return byLocation.ToDictionary(g => g.Key, g => CalculateMedian(g.Value) * g.Value.Count / (g.Value.Count + LocationPull));
    }

    private static double LookUp(Dictionary<int, double> effects, int? key) =>
        key is { } k && effects.TryGetValue(k, out var effect) ? effect : 0;

    private static double Multiply(double[] row, double[] coefficients)
    {
        var sum = 0.0;
        for (var i = 0; i < row.Length; i++)
        {
            sum += row[i] * coefficients[i];
        }

        return sum;
    }

    private static double CalculateMedian(List<double> values)
    {
        values.Sort();
        var middle = values.Count / 2;
        return values.Count % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
    }
}
