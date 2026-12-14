using FluentValidation;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Concrete;
using TalebElm.Application.Validators;
using TalebElm.Domain.Enums;
using TalebElm.Domain.Exceptions;
using TalebElm.Infrastructure.Repositories;
using TalebElm.Tests.Infrastructure;

namespace TalebElm.Tests.UnitTests;

public class GitHubTaskAdminServiceTests : SqliteTestBase
{
    private const string ValidCommitSha = "0123456789abcdef0123456789abcdef01234567";
    private const string ValidWorkflowSha = "fedcba9876543210fedcba9876543210fedcba98";
    private const string ValidTreeSha = "ABCDEF0123456789ABCDEF0123456789ABCDEF01";

    private GitHubTaskAdminService CreateService()
        => new(
            new UnitOfWork(DbContext),
            new CreateGitHubTaskRequestValidator(),
            new UpdateGitHubTaskRequestValidator(),
            new CreateTaskVersionRequestValidator(),
            new UpdateTaskVersionRequestValidator());

    [Fact]
    public async Task CreateGetAndUpdateTask_HappyPath_PersistsAndReturnsDetail()
    {
        var service = CreateService();

        var created = await service.CreateAsync(new CreateGitHubTaskRequest(
            "  Tawjjeh/task-kv-store-template  ",
            "  ci.yml  ",
            12));

        Assert.Equal("Tawjjeh/task-kv-store-template", created.TemplateRepository);
        Assert.Equal("ci.yml", created.WorkflowFileName);
        Assert.Equal(12, created.MinPassingTests);

        ClearTracker();

        var updated = await service.UpdateAsync(
            created.Id,
            new UpdateGitHubTaskRequest("Tawjjeh/task-kv-store-v2", "test.yml", null));

        Assert.Equal(created.Id, updated.Id);
        Assert.Equal("Tawjjeh/task-kv-store-v2", updated.TemplateRepository);
        Assert.Equal("test.yml", updated.WorkflowFileName);
        Assert.Null(updated.MinPassingTests);

        ClearTracker();

        var list = await service.GetAllAsync();
        Assert.Single(list);
        Assert.Equal(created.Id, list[0].Id);

        var detail = await service.GetByIdAsync(created.Id);
        Assert.Equal(created.Id, detail.Id);
        Assert.Empty(detail.Versions);
    }

    [Theory]
    [InlineData("", "test.yml", null)]
    [InlineData("   ", "test.yml", null)]
    [InlineData("Tawjjeh/task-a", "", null)]
    [InlineData("Tawjjeh/task-a", "   ", null)]
    [InlineData("Tawjjeh/task-a", "test.yml", 0)]
    [InlineData("Tawjjeh/task-a", "test.yml", -5)]
    public async Task CreateAsync_InvalidInput_ThrowsValidationException(
        string templateRepository,
        string workflowFileName,
        int? minPassingTests)
    {
        var service = CreateService();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.CreateAsync(new CreateGitHubTaskRequest(templateRepository, workflowFileName, minPassingTests)));
    }

    [Fact]
    public async Task CreateAsync_ExceedingMaxLengths_ThrowsValidationException()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.CreateAsync(new CreateGitHubTaskRequest(new string('a', 201), "test.yml")));

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-a", new string('b', 201))));
    }

    [Fact]
    public async Task GetByIdAndUpdate_WhenTaskMissing_ThrowsNotFoundException()
    {
        var service = CreateService();
        var missingId = Guid.NewGuid();

        await Assert.ThrowsAsync<NotFoundException>(() => service.GetByIdAsync(missingId));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            service.UpdateAsync(missingId, new UpdateGitHubTaskRequest("Tawjjeh/task-a", "test.yml", 1)));
    }

    [Fact]
    public async Task CreateAndUpdateVersion_NormalizesShasAndEnforcesSingleActiveAndUniqueTag()
    {
        var service = CreateService();
        var task = await service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-kv-store"));

        var v1 = await service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest("  v1.0.0  ", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active));

        Assert.Equal("v1.0.0", v1.VersionTag);
        Assert.Equal(ValidTreeSha.ToLowerInvariant(), v1.TestTreeSha);
        Assert.Equal(TaskVersionStatus.Active, v1.Status);

        ClearTracker();

        // Second Active version must conflict.
        await Assert.ThrowsAsync<ConflictException>(() => service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest("v1.1.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active)));

        // Duplicate VersionTag even with non-Active status must conflict.
        await Assert.ThrowsAsync<ConflictException>(() => service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Deprecated)));

        // Adding a Deprecated version succeeds while v1 is Active.
        var v2 = await service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest("v2.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Deprecated));
        Assert.Equal(TaskVersionStatus.Deprecated, v2.Status);

        ClearTracker();

        // Updating v1 while keeping it Active must not self-conflict.
        var v1Updated = await service.UpdateVersionAsync(
            task.Id,
            v1.Id,
            new UpdateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active));
        Assert.Equal(TaskVersionStatus.Active, v1Updated.Status);

        ClearTracker();

        // Promoting v2 to Active while v1 is still Active must conflict.
        await Assert.ThrowsAsync<ConflictException>(() => service.UpdateVersionAsync(
            task.Id,
            v2.Id,
            new UpdateTaskVersionRequest("v2.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active)));

        // Deprecate v1, then promote v2 to Active.
        var v1Deprecated = await service.UpdateVersionAsync(
            task.Id,
            v1.Id,
            new UpdateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Deprecated));
        Assert.Equal(TaskVersionStatus.Deprecated, v1Deprecated.Status);

        ClearTracker();

        var v2Active = await service.UpdateVersionAsync(
            task.Id,
            v2.Id,
            new UpdateTaskVersionRequest("v2.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active));
        Assert.Equal(TaskVersionStatus.Active, v2Active.Status);

        ClearTracker();

        var detail = await service.GetByIdAsync(task.Id);
        Assert.Equal(2, detail.Versions.Count);
    }

    [Theory]
    [InlineData("", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active)]
    [InlineData("   ", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active)]
    [InlineData("v1", "not-a-sha", ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Active)]
    [InlineData("v1", ValidCommitSha, "zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz", ValidTreeSha, TaskVersionStatus.Active)]
    [InlineData("v1", ValidCommitSha, ValidWorkflowSha, "0123456789abcdef0123456789abcdef0123456", TaskVersionStatus.Active)]
    [InlineData("v1", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, (TaskVersionStatus)99)]
    public async Task CreateVersionAsync_InvalidInput_ThrowsValidationException(
        string versionTag,
        string commitSha,
        string workflowSha,
        string treeSha,
        TaskVersionStatus status)
    {
        var service = CreateService();
        var task = await service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-a"));

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() => service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest(versionTag, commitSha, workflowSha, treeSha, status)));
    }

    [Fact]
    public async Task CreateVersionAsync_TagOver50Chars_ThrowsValidationException()
    {
        var service = CreateService();
        var task = await service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-a"));

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() => service.CreateVersionAsync(
            task.Id,
            new CreateTaskVersionRequest(new string('v', 51), ValidCommitSha, ValidWorkflowSha, ValidTreeSha)));
    }

    [Fact]
    public async Task VersionOperations_WhenTaskOrVersionMissingOrMismatched_ThrowsNotFoundException()
    {
        var service = CreateService();
        var taskA = await service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-a"));
        var taskB = await service.CreateAsync(new CreateGitHubTaskRequest("Tawjjeh/task-b"));
        var versionOnA = await service.CreateVersionAsync(
            taskA.Id,
            new CreateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha));

        await Assert.ThrowsAsync<NotFoundException>(() => service.CreateVersionAsync(
            Guid.NewGuid(),
            new CreateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha)));

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateVersionAsync(
            Guid.NewGuid(),
            versionOnA.Id,
            new UpdateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Retired)));

        await Assert.ThrowsAsync<NotFoundException>(() => service.UpdateVersionAsync(
            taskB.Id,
            versionOnA.Id,
            new UpdateTaskVersionRequest("v1.0.0", ValidCommitSha, ValidWorkflowSha, ValidTreeSha, TaskVersionStatus.Retired)));
    }
}
