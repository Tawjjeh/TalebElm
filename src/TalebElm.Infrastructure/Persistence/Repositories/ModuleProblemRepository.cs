using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class ModuleProblemRepository(AppDbContext context) : IModuleProblemRepository
{
    public async Task<ModuleProblem?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.Set<ModuleProblem>().FirstOrDefaultAsync(problem => problem.Id == id, ct);

    public async Task<IReadOnlyList<ModuleProblem>> GetAllAsync(CancellationToken ct = default)
        => await context.Set<ModuleProblem>().AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(ModuleProblem entity, CancellationToken ct = default)
        => await context.Set<ModuleProblem>().AddAsync(entity, ct);

    public async Task<IReadOnlyList<ModuleProblem>> GetByModuleAsync(Guid moduleId, CancellationToken ct = default)
        => await context.Set<ModuleProblem>()
            .Where(problem => problem.ModuleId == moduleId)
            .OrderBy(problem => problem.Order)
            .AsNoTracking()
            .ToListAsync(ct);

    public async Task<int> CountRequiredAsync(Guid moduleId, CancellationToken ct = default)
        => await context.Set<ModuleProblem>()
            .AsNoTracking()
            .CountAsync(problem => problem.ModuleId == moduleId && problem.IsRequired, ct);

    public async Task<IReadOnlyDictionary<Guid, (int Total, int Completed)>> GetRequiredProblemCountsAsync(
        Guid userId, CancellationToken ct = default)
    {
        var totals = await context.Set<ModuleProblem>()
            .AsNoTracking()
            .Where(problem => problem.IsRequired)
            .GroupBy(problem => problem.ModuleId)
            .Select(group => new { ModuleId = group.Key, Total = group.Count() })
            .ToDictionaryAsync(row => row.ModuleId, row => row.Total, ct);

        var completed = await context.UserProblemCompletions
            .AsNoTracking()
            .Where(completion => completion.UserId == userId
                && completion.ModuleProblem.IsRequired)
            .Select(completion => new { completion.ModuleId, completion.ModuleProblemId })
            .Distinct()
            .GroupBy(row => row.ModuleId)
            .Select(group => new { ModuleId = group.Key, Completed = group.Count() })
            .ToDictionaryAsync(row => row.ModuleId, row => row.Completed, ct);

        return totals.ToDictionary(
            pair => pair.Key,
            pair => (Total: pair.Value, Completed: completed.GetValueOrDefault(pair.Key)));
    }

    public async Task<bool> OrderExistsAsync(Guid moduleId, int order, Guid? excludeProblemId = null, CancellationToken ct = default)
        => await context.Set<ModuleProblem>()
            .AsNoTracking()
            .AnyAsync(problem => problem.ModuleId == moduleId
                && problem.Order == order
                && (excludeProblemId == null || problem.Id != excludeProblemId), ct);

    public void Remove(ModuleProblem problem)
        => context.Set<ModuleProblem>().Remove(problem);
}
