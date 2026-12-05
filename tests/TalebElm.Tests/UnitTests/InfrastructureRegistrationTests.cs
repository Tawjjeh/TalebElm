using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TalebElm.Infrastructure;
using TalebElm.Infrastructure.Persistence;

namespace TalebElm.Tests.UnitTests;

public class InfrastructureRegistrationTests
{
    private static IConfiguration BuildConfiguration(Dictionary<string, string?> settings)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();
    }

    [Fact]
    public void MissingConnectionString_Throws()
    {
        // Arrange
        var configuration = BuildConfiguration(new Dictionary<string, string?>());
        var services = new ServiceCollection();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddInfrastructure(configuration));

        // Assert
        Assert.Contains("TalebElm", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankConnectionString_Throws(string connectionString)
    {
        // Arrange
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TalebElm"] = connectionString
        });
        var services = new ServiceCollection();

        // Act
        var exception = Assert.Throws<InvalidOperationException>(
            () => services.AddInfrastructure(configuration));

        // Assert
        Assert.Contains("TalebElm", exception.Message);
    }

    [Fact]
    public void AlternativeConnectionString_IsUsedByAppDbContext()
    {
        // Arrange
        const string connectionString = "Data Source=:memory:";
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TalebElm"] = connectionString
        });
        var services = new ServiceCollection();

        // Act
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Assert
        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", context.Database.ProviderName);
        Assert.Equal(connectionString, context.Database.GetConnectionString());
    }

    [Fact]
    public void AddInfrastructure_RegistersUnitOfWorkAndAllRepositories()
    {
        // Arrange
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TalebElm"] = "Data Source=:memory:"
        });
        var services = new ServiceCollection();

        // Act
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Assert
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.IUnitOfWork>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.ITrackRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.IModuleRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.ILessonRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.ILessonResourceRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.IExamRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.IUserRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.IUserProgressRepository>());
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Domain.Interfaces.ITrackEnrollmentRepository>());
    }

    [Fact]
    public void AddInfrastructure_RegistersCodeforcesClient()
    {
        // Arrange
        var configuration = BuildConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:TalebElm"] = "Data Source=:memory:"
        });
        var services = new ServiceCollection();

        // Act
        services.AddInfrastructure(configuration);
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Assert
        Assert.NotNull(scope.ServiceProvider.GetService<TalebElm.Application.Services.Abstraction.ICodeforcesClient>());
    }
}
