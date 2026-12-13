using TalebElm.Application.DTOs;

namespace TalebElm.Application.Services.Abstraction;

public interface IGitHubTaskAdminService
{
    Task<IReadOnlyList<GitHubTaskResponse>> GetAllAsync(CancellationToken ct = default);
    Task<GitHubTaskDetailResponse> GetByIdAsync(Guid taskId, CancellationToken ct = default);
    Task<GitHubTaskResponse> CreateAsync(CreateGitHubTaskRequest request, CancellationToken ct = default);
    Task<GitHubTaskResponse> UpdateAsync(Guid taskId, UpdateGitHubTaskRequest request, CancellationToken ct = default);
    Task<TaskVersionResponse> CreateVersionAsync(Guid taskId, CreateTaskVersionRequest request, CancellationToken ct = default);
    Task<TaskVersionResponse> UpdateVersionAsync(Guid taskId, Guid versionId, UpdateTaskVersionRequest request, CancellationToken ct = default);
}
