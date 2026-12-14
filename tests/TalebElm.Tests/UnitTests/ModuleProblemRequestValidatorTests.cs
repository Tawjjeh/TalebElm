using FluentValidation.TestHelper;
using TalebElm.Application.DTOs;
using TalebElm.Application.Validators;
using TalebElm.Domain.Enums;

namespace TalebElm.Tests.UnitTests;

public class ModuleProblemRequestValidatorTests
{
    private readonly ModuleProblemRequestValidator _validator = new();

    private static ModuleProblemRequest ValidCodeforces()
        => new("Watermelon", ProblemKind.CodeforcesProblem, "4A", null, 1);

    private static ModuleProblemRequest ValidGitHubTask()
        => new("Build a REST API", ProblemKind.GitHubTask, "rest-api", Guid.NewGuid(), 1);

    [Fact]
    public void ValidCodeforcesRequest_HasNoErrors()
    {
        var result = _validator.TestValidate(ValidCodeforces());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void ValidGitHubTaskRequest_HasNoErrors()
    {
        var result = _validator.TestValidate(ValidGitHubTask());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Title_Empty_HasError()
    {
        var request = ValidCodeforces() with { Title = "" };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.Title)
            .WithErrorMessage("ModuleProblem.Title.Required");
    }

    [Fact]
    public void Title_TooLong_HasError()
    {
        var request = ValidCodeforces() with { Title = new string('a', 151) };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.Title)
            .WithErrorMessage("ModuleProblem.Title.TooLong");
    }

    [Fact]
    public void Title_AtLimit_HasNoError()
    {
        var request = ValidCodeforces() with { Title = new string('a', 150) };

        var result = _validator.TestValidate(request);

        result.ShouldNotHaveValidationErrorFor(x => x.Title);
    }

    [Fact]
    public void ExternalIdentifier_Empty_HasError()
    {
        var request = ValidCodeforces() with { ExternalIdentifier = "" };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.ExternalIdentifier)
            .WithErrorMessage("ModuleProblem.ExternalIdentifier.Required");
    }

    [Fact]
    public void ExternalIdentifier_TooLong_HasError()
    {
        var request = ValidCodeforces() with { ExternalIdentifier = new string('a', 101) };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.ExternalIdentifier)
            .WithErrorMessage("ModuleProblem.ExternalIdentifier.TooLong");
    }

    [Fact]
    public void ExternalIdentifier_AtLimit_HasNoError()
    {
        var request = ValidCodeforces() with { ExternalIdentifier = new string('a', 100) };

        var result = _validator.TestValidate(request);

        result.ShouldNotHaveValidationErrorFor(x => x.ExternalIdentifier);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Order_BelowOne_HasError(int order)
    {
        var request = ValidCodeforces() with { Order = order };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.Order)
            .WithErrorMessage("ModuleProblem.Order.Invalid");
    }

    [Fact]
    public void Kind_Undefined_HasError()
    {
        var request = ValidCodeforces() with { Kind = (ProblemKind)99 };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.Kind)
            .WithErrorMessage("ModuleProblem.Kind.Invalid");
    }

    [Fact]
    public void CodeforcesProblem_WithGitHubTaskId_HasError()
    {
        var request = ValidCodeforces() with { GitHubTaskId = Guid.NewGuid() };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.GitHubTaskId)
            .WithErrorMessage("ModuleProblem.GitHubTaskId.NotAllowed");
    }

    [Fact]
    public void GitHubTask_WithoutGitHubTaskId_HasError()
    {
        var request = ValidGitHubTask() with { GitHubTaskId = null };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.GitHubTaskId)
            .WithErrorMessage("ModuleProblem.GitHubTaskId.Required");
    }

    [Fact]
    public void GitHubTask_WithEmptyGuid_HasError()
    {
        var request = ValidGitHubTask() with { GitHubTaskId = Guid.Empty };

        var result = _validator.TestValidate(request);

        result.ShouldHaveValidationErrorFor(x => x.GitHubTaskId)
            .WithErrorMessage("ModuleProblem.GitHubTaskId.Required");
    }
}
