using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TalebElm.Api.Controllers;
using TalebElm.Api.Middlewares;
using TalebElm.Application.DTOs;
using TalebElm.Application.Services.Abstraction;
using TalebElm.Domain.Exceptions;

namespace TalebElm.Tests.IntegrationTests;

public class ExamsControllerTests
{
    private readonly Mock<IExamService> _examService = new();
    private readonly Guid _learnerId = Guid.NewGuid();
    private readonly Guid _examId = Guid.NewGuid();

    private ExamsController ControllerWithClaims(string? learnerClaim = null)
    {
        var claims = learnerClaim is null
            ? Array.Empty<Claim>()
            : new[] { new Claim(ClaimTypes.NameIdentifier, learnerClaim) };
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"))
        };
        var controller = new ExamsController(_examService.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = context }
        };
        return controller;
    }

    private ExamsController ControllerWithoutClaims() => new(_examService.Object);

    private static ExamDetailResponse Detail(Guid examId, Guid moduleId) => new(
        examId,
        "Midterm",
        70,
        moduleId,
        new List<ExamQuestionResponse>
        {
            new(Guid.NewGuid(), "First", 1, 10, new List<ExamOptionResponse>
            {
                new(Guid.NewGuid(), "A1"),
                new(Guid.NewGuid(), "A2")
            }),
            new(Guid.NewGuid(), "Second", 2, 20, new List<ExamOptionResponse>
            {
                new(Guid.NewGuid(), "B1"),
                new(Guid.NewGuid(), "B2")
            })
        });

    [Fact]
    public async Task Get_WithClaims_ReturnsOkWithLearnerSafeDetail()
    {
        var moduleId = Guid.NewGuid();
        var expected = Detail(_examId, moduleId);
        _examService.Setup(s => s.GetDetailForLearnerAsync(_learnerId, _examId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var result = await ControllerWithClaims(_learnerId.ToString()).Get(_examId);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
        _examService.Verify(s => s.GetDetailForLearnerAsync(_learnerId, _examId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Get_WithoutClaims_Returns401()
    {
        var result = await ControllerWithoutClaims().Get(_examId);

        Assert.IsType<UnauthorizedResult>(result);
        _examService.Verify(s => s.GetDetailForLearnerAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_WithNonGuidClaim_Returns401()
    {
        var result = await ControllerWithClaims("not-a-guid").Get(_examId);

        Assert.IsType<UnauthorizedResult>(result);
        _examService.Verify(s => s.GetDetailForLearnerAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Submit_WithClaims_ReturnsOkWithResult()
    {
        var request = new SubmitExamAnswersRequest(Guid.NewGuid(), new List<SubmittedAnswer>());
        var expected = new ExamResultResponse(_examId, Passed: true, Score: 100);
        _examService.Setup(s => s.SubmitAsync(_learnerId, It.IsAny<SubmitExamAnswersRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);

        var result = await ControllerWithClaims(_learnerId.ToString()).Submit(_examId, request);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
    }

    [Fact]
    public async Task Submit_UsesRouteIdOverBodyExamId()
    {
        var bodyExamId = Guid.NewGuid();
        var request = new SubmitExamAnswersRequest(bodyExamId, new List<SubmittedAnswer>());
        _examService.Setup(s => s.SubmitAsync(_learnerId, It.IsAny<SubmitExamAnswersRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamResultResponse(_examId, Passed: false, Score: 0));

        await ControllerWithClaims(_learnerId.ToString()).Submit(_examId, request);

        _examService.Verify(s => s.SubmitAsync(
            _learnerId,
            It.Is<SubmitExamAnswersRequest>(r => r.ExamId == _examId),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Submit_WithoutClaims_Returns401()
    {
        var request = new SubmitExamAnswersRequest(_examId, new List<SubmittedAnswer>());

        var result = await ControllerWithoutClaims().Submit(_examId, request);

        Assert.IsType<UnauthorizedResult>(result);
        _examService.Verify(s => s.SubmitAsync(It.IsAny<Guid>(), It.IsAny<SubmitExamAnswersRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Middleware_MapsForbiddenExceptionTo403Problem()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new ForbiddenException("Module is locked for this learner."));
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Contains("\"status\":403", body);
    }

    [Fact]
    public async Task Middleware_MapsNotFoundExceptionTo404Problem()
    {
        var middleware = new ExceptionHandlingMiddleware(
            _ => throw new NotFoundException("Exam was not found."));
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Contains("\"status\":404", body);
    }

    [Fact]
    public void Json_SerializesDetailWithoutIsCorrect()
    {
        var detail = Detail(_examId, Guid.NewGuid());

        var json = JsonSerializer.Serialize(detail);

        Assert.DoesNotContain("IsCorrect", json, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("First", json);
        Assert.Contains("A1", json);
    }

    private static ExamQuestionResponse QuestionResponse(Guid id) => new(
        id, "What is 2 + 2?", 1, 10,
        [new ExamOptionResponse(Guid.NewGuid(), "4"), new ExamOptionResponse(Guid.NewGuid(), "5")]);

    [Fact]
    public async Task Put_ReturnsOkWithExamResponse()
    {
        var examId = Guid.NewGuid();
        var request = new UpdateExamRequest("New Title", 80);
        var expected = new ExamResponse(examId, "New Title", 80, Guid.NewGuid());
        _examService.Setup(s => s.UpdateAsync(examId, request, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var controller = new ExamsController(_examService.Object);

        var result = await controller.Put(examId, request);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
        _examService.Verify(s => s.UpdateAsync(examId, request, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PutQuestion_ReturnsOkWithQuestionResponse()
    {
        var examId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var request = new UpdateExamQuestionRequest("New prompt", 2, 20);
        var expected = QuestionResponse(questionId);
        _examService.Setup(s => s.UpdateQuestionAsync(examId, questionId, request, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var controller = new ExamsController(_examService.Object);

        var result = await controller.PutQuestion(examId, questionId, request);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
        _examService.Verify(s => s.UpdateQuestionAsync(examId, questionId, request, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddOption_ReturnsOkWithQuestionResponse()
    {
        var examId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var request = new AddExamOptionRequest("6", false);
        var expected = QuestionResponse(questionId);
        _examService.Setup(s => s.AddOptionAsync(examId, questionId, request, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var controller = new ExamsController(_examService.Object);

        var result = await controller.AddOption(examId, questionId, request);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
        _examService.Verify(s => s.AddOptionAsync(examId, questionId, request, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RemoveOption_ReturnsOkWithQuestionResponse()
    {
        var examId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var optionId = Guid.NewGuid();
        var expected = QuestionResponse(questionId);
        _examService.Setup(s => s.RemoveOptionAsync(examId, questionId, optionId, It.IsAny<CancellationToken>())).ReturnsAsync(expected);

        var controller = new ExamsController(_examService.Object);

        var result = await controller.RemoveOption(examId, questionId, optionId);

        var ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(expected, ok.Value);
        _examService.Verify(s => s.RemoveOptionAsync(examId, questionId, optionId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Delete_ReturnsNoContent()
    {
        var examId = Guid.NewGuid();
        var controller = new ExamsController(_examService.Object);

        var result = await controller.Delete(examId);

        Assert.IsType<NoContentResult>(result);
        _examService.Verify(s => s.DeleteAsync(examId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(nameof(ExamsController.Put))]
    [InlineData(nameof(ExamsController.PutQuestion))]
    [InlineData(nameof(ExamsController.AddOption))]
    [InlineData(nameof(ExamsController.RemoveOption))]
    [InlineData(nameof(ExamsController.Delete))]
    public void MaintenanceEndpoints_AreGatedByAdminOnlyPolicy(string methodName)
    {
        // The 403 for a non-Admin caller is enforced by the authorization policy,
        // which direct controller invocation does not run; assert the gate is declared.
        var method = typeof(ExamsController).GetMethod(methodName)!;
        var authorize = method.GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal("AdminOnly", authorize.Policy);
    }
}
