using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Entities;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Domain.Interfaces;

namespace TalebElm.Application.Services.Concrete;

public class GitHubTaskAdminService(
    IUnitOfWork unitOfWork,
    IValidator<CreateGitHubTaskRequest> createTaskValidator,
    IValidator<UpdateGitHubTaskRequest> updateTaskValidator,
    IValidator<CreateTaskVersionRequest> createVersionValidator,
    IValidator<UpdateTaskVersionRequest> updateVersionValidator) : IGitHubTaskAdminService
{
    public async Task<IReadOnlyList<GitHubTaskResponse>> GetAllAsync(CancellationToken ct = default)
    {
        var tasks = await unitOfWork.GitHubTasks.GetAllAsync(ct);

        return tasks
            .OrderBy(task => task.CreatedAt)
            .ThenBy(task => task.Id)
            .Select(ToResponse)
            .ToList();
    }

    public async Task<GitHubTaskDetailResponse> GetByIdAsync(Guid taskId, CancellationToken ct = default)
    {
        var task = await unitOfWork.GitHubTasks.GetByIdAsync(taskId, ct)
            ?? throw new NotFoundException($"GitHubTask with id '{taskId}' was not found.");

        var versions = await unitOfWork.TaskVersions.GetByTaskIdAsync(taskId, ct);

        return new GitHubTaskDetailResponse(
            task.Id,
            task.TemplateRepository,
            task.WorkflowFileName,
            task.MinPassingTests,
            task.CreatedAt,
            versions.Select(ToVersionResponse).ToList());
    }

    public async Task<GitHubTaskResponse> CreateAsync(CreateGitHubTaskRequest request, CancellationToken ct = default)
    {
        await createTaskValidator.ValidateAndThrowAsync(request, ct);

        var task = new GitHubTask
        {
            TemplateRepository = request.TemplateRepository.Trim(),
            WorkflowFileName = request.WorkflowFileName.Trim(),
            MinPassingTests = request.MinPassingTests
        };

        await unitOfWork.GitHubTasks.AddAsync(task, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(task);
    }

    public async Task<GitHubTaskResponse> UpdateAsync(
        Guid taskId,
        UpdateGitHubTaskRequest request,
        CancellationToken ct = default)
    {
        await updateTaskValidator.ValidateAndThrowAsync(request, ct);

        var task = await unitOfWork.GitHubTasks.GetByIdAsync(taskId, ct)
            ?? throw new NotFoundException($"GitHubTask with id '{taskId}' was not found.");

        task.TemplateRepository = request.TemplateRepository.Trim();
        task.WorkflowFileName = request.WorkflowFileName.Trim();
        task.MinPassingTests = request.MinPassingTests;

        await unitOfWork.SaveChangesAsync(ct);

        return ToResponse(task);
    }

    public async Task<TaskVersionResponse> CreateVersionAsync(
        Guid taskId,
        CreateTaskVersionRequest request,
        CancellationToken ct = default)
    {
        await createVersionValidator.ValidateAndThrowAsync(request, ct);

        var task = await unitOfWork.GitHubTasks.GetByIdAsync(taskId, ct)
            ?? throw new NotFoundException($"GitHubTask with id '{taskId}' was not found.");

        var trimmedTag = request.VersionTag.Trim();

        if (await unitOfWork.TaskVersions.ExistsVersionTagAsync(task.Id, trimmedTag, ct: ct))
            throw new ConflictException($"Task '{task.Id}' already has a version tagged '{trimmedTag}'.");

        if (request.Status == TaskVersionStatus.Active
            && await unitOfWork.TaskVersions.ExistsActiveForTaskAsync(task.Id, ct: ct))
            throw new ConflictException($"Task '{task.Id}' already has an Active version.");

        var version = new TaskVersion
        {
            GitHubTaskId = task.Id,
            VersionTag = trimmedTag,
            CommitSha = request.CommitSha.ToLowerInvariant(),
            WorkflowFileSha = request.WorkflowFileSha.ToLowerInvariant(),
            TestTreeSha = request.TestTreeSha.ToLowerInvariant(),
            Status = request.Status
        };

        await unitOfWork.TaskVersions.AddAsync(version, ct);
        await unitOfWork.SaveChangesAsync(ct);

        return ToVersionResponse(version);
    }

    public async Task<TaskVersionResponse> UpdateVersionAsync(
        Guid taskId,
        Guid versionId,
        UpdateTaskVersionRequest request,
        CancellationToken ct = default)
    {
        await updateVersionValidator.ValidateAndThrowAsync(request, ct);

        var task = await unitOfWork.GitHubTasks.GetByIdAsync(taskId, ct)
            ?? throw new NotFoundException($"GitHubTask with id '{taskId}' was not found.");

        var version = await unitOfWork.TaskVersions.GetByIdForTaskAsync(task.Id, versionId, ct)
            ?? throw new NotFoundException($"TaskVersion with id '{versionId}' was not found for task '{task.Id}'.");

        var trimmedTag = request.VersionTag.Trim();

        if (await unitOfWork.TaskVersions.ExistsVersionTagAsync(task.Id, trimmedTag, excludeVersionId: version.Id, ct: ct))
            throw new ConflictException($"Task '{task.Id}' already has a version tagged '{trimmedTag}'.");

        if (request.Status == TaskVersionStatus.Active
            && await unitOfWork.TaskVersions.ExistsActiveForTaskAsync(task.Id, excludeVersionId: version.Id, ct: ct))
            throw new ConflictException($"Task '{task.Id}' already has an Active version.");

        version.VersionTag = trimmedTag;
        version.CommitSha = request.CommitSha.ToLowerInvariant();
        version.WorkflowFileSha = request.WorkflowFileSha.ToLowerInvariant();
        version.TestTreeSha = request.TestTreeSha.ToLowerInvariant();
        version.Status = request.Status;

        await unitOfWork.SaveChangesAsync(ct);

        return ToVersionResponse(version);
    }

    private static GitHubTaskResponse ToResponse(GitHubTask task)
        => new(
            task.Id,
            task.TemplateRepository,
            task.WorkflowFileName,
            task.MinPassingTests,
            task.CreatedAt);

    private static TaskVersionResponse ToVersionResponse(TaskVersion version)
        => new(
            version.Id,
            version.GitHubTaskId,
            version.VersionTag,
            version.CommitSha,
            version.WorkflowFileSha,
            version.TestTreeSha,
            version.Status,
            version.CreatedAt);
}
