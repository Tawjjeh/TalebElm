using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class TaskVersionRepository(AppDbContext context) : ITaskVersionRepository
{
    public async Task<TaskVersion?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.Set<TaskVersion>().FirstOrDefaultAsync(version => version.Id == id, ct);

    public async Task<IReadOnlyList<TaskVersion>> GetAllAsync(CancellationToken ct = default)
        => await context.Set<TaskVersion>().AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(TaskVersion entity, CancellationToken ct = default)
        => await context.Set<TaskVersion>().AddAsync(entity, ct);

    public async Task<IReadOnlyList<TaskVersion>> GetByTaskIdAsync(Guid taskId, CancellationToken ct = default)
    {
        var versions = await context.Set<TaskVersion>()
            .AsNoTracking()
            .Where(version => version.GitHubTaskId == taskId)
            .ToListAsync(ct);

        return versions
            .OrderBy(version => version.CreatedAt)
            .ThenBy(version => version.VersionTag, StringComparer.Ordinal)
            .ThenBy(version => version.Id)
            .ToList();
    }

    public async Task<TaskVersion?> GetByIdForTaskAsync(Guid taskId, Guid versionId, CancellationToken ct = default)
        => await context.Set<TaskVersion>()
            .FirstOrDefaultAsync(version => version.GitHubTaskId == taskId && version.Id == versionId, ct);

    public async Task<bool> ExistsActiveForTaskAsync(
        Guid taskId,
        Guid? excludeVersionId = null,
        CancellationToken ct = default)
    {
        var query = context.Set<TaskVersion>()
            .AsNoTracking()
            .Where(version => version.GitHubTaskId == taskId && version.Status == TaskVersionStatus.Active);

        if (excludeVersionId.HasValue)
            query = query.Where(version => version.Id != excludeVersionId.Value);

        return await query.AnyAsync(ct);
    }

    public async Task<bool> ExistsVersionTagAsync(
        Guid taskId,
        string versionTag,
        Guid? excludeVersionId = null,
        CancellationToken ct = default)
    {
        var query = context.Set<TaskVersion>()
            .AsNoTracking()
            .Where(version => version.GitHubTaskId == taskId && version.VersionTag == versionTag);

        if (excludeVersionId.HasValue)
            query = query.Where(version => version.Id != excludeVersionId.Value);

        return await query.AnyAsync(ct);
    }
}
