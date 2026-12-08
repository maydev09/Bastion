using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public interface ICostComparisonRepository
{
    // Every listed offer (not removed) the statistics count, with rooms, an area, a point and a monthly cost in PLN.
    Task<IReadOnlyList<ComparisonInput>> ListInputsAsync(CancellationToken cancellationToken);

    // The comparisons of the listed offers become these: a listed offer without one loses its row, a removed offer keeps its
    // last one, and a row whose values do not change keeps its calculated_at.
    Task ReplaceAsync(IReadOnlyList<CostComparison> comparisons, CancellationToken cancellationToken);
}
