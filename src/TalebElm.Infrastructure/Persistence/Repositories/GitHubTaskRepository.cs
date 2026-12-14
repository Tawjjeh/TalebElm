using Microsoft.EntityFrameworkCore;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Infrastructure.Persistence.Repositories;

public class GitHubTaskRepository(AppDbContext context) : IGitHubTaskRepository
{
    public async Task<GitHubTask?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await context.Set<GitHubTask>().FirstOrDefaultAsync(task => task.Id == id, ct);

    public async Task<IReadOnlyList<GitHubTask>> GetAllAsync(CancellationToken ct = default)
        => await context.Set<GitHubTask>().AsNoTracking().ToListAsync(ct);

    public async Task AddAsync(GitHubTask entity, CancellationToken ct = default)
        => await context.Set<GitHubTask>().AddAsync(entity, ct);
}
