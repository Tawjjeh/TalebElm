using TalebElm.Application.DTOs;

namespace TalebElm.Tests.UnitTests;

public class ProgressDtoTests
{
    [Fact]
    public void ProgressResponse_StoresAllValues()
    {
        var moduleId = Guid.NewGuid();
        var response = new ProgressResponse(
            moduleId,
            IsUnlocked: true,
            PassedExam: false,
            Score: 80,
            RequiredProblemsTotal: 5,
            RequiredProblemsCompleted: 3);

        Assert.Equal(moduleId, response.ModuleId);
        Assert.True(response.IsUnlocked);
        Assert.False(response.PassedExam);
        Assert.Equal(80, response.Score);
        Assert.Equal(5, response.RequiredProblemsTotal);
        Assert.Equal(3, response.RequiredProblemsCompleted);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 3)]
    [InlineData(5, 5)]
    public void ProgressResponse_StoresRequiredProblemCounts(int total, int completed)
    {
        var response = new ProgressResponse(
            Guid.NewGuid(),
            IsUnlocked: true,
            PassedExam: true,
            Score: 100,
            RequiredProblemsTotal: total,
            RequiredProblemsCompleted: completed);

        Assert.Equal(total, response.RequiredProblemsTotal);
        Assert.Equal(completed, response.RequiredProblemsCompleted);
    }

    [Fact]
    public void ProgressResponse_CountsDoNotAffectIsUnlocked()
    {
        var full = new ProgressResponse(Guid.NewGuid(), false, false, 0, 5, 5);
        var partial = new ProgressResponse(Guid.NewGuid(), true, false, 0, 5, 2);

        Assert.False(full.IsUnlocked);
        Assert.True(partial.IsUnlocked);
    }
}
