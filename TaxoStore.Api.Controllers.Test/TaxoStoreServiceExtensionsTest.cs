using Fusi.Api.DataServices;
using Fusi.Api.DataServices.Mvc;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using TaxoStore.Api.Controllers.Services;
using TaxoStore.Core;
using TaxoStore.PgSql;

namespace TaxoStore.Api.Controllers.Test;

public sealed class TaxoStoreServiceExtensionsTest
{
    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    private static ServiceCollection CreateServices()
    {
        ServiceCollection services = new();
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddSingleton<IHostApplicationLifetime, FakeLifetime>();
        return services;
    }

    private static int CountInitServices(IServiceProvider provider) =>
        provider.GetServices<IHostedService>().Count(s =>
            s is DataInitializationService<TaxoStoreStatus, TaxoStoreSeeder>);

    private static IConfiguration BuildConfiguration(
        Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    [Fact]
    public void AddTaxoStoreServices_Defaults_RegistersAll()
    {
        ServiceCollection services = CreateServices();

        services.AddTaxoStoreServices();

        using ServiceProvider provider = services.BuildServiceProvider();
        TaxoStoreServiceOptions options =
            provider.GetRequiredService<TaxoStoreServiceOptions>();
        Assert.Equal(TaxoStoreServiceOptions.DEFAULT_CONNECTION_STRING,
            options.ConnectionString);
        Assert.IsType<PgSqlTaxoStore>(provider.GetRequiredService<ITaxoStore>());
        TaxoStoreStatus status = provider.GetRequiredService<TaxoStoreStatus>();
        Assert.Equal(DataServiceState.Initializing, status.State);
        Assert.Same(status, provider.GetRequiredService<DataServiceStatus>());
        Assert.Equal(1, CountInitServices(provider));

        string description =
            provider.GetRequiredService<TaxoStoreSeeder>().Describe();
        Assert.DoesNotContain("Password=postgres", description);

        HealthCheckRegistration health = Assert.Single(provider
            .GetRequiredService<IOptions<HealthCheckServiceOptions>>()
            .Value.Registrations);
        Assert.Equal("taxostore", health.Name);
    }

    [Fact]
    public void AddTaxoStoreServices_InvalidInitializationOptions_Throws()
    {
        Assert.Throws<InvalidOperationException>(() =>
            CreateServices().AddTaxoStoreServices(
                o => o.InitializationRetryDelaySeconds = -1));
    }

    [Fact]
    public void AddTaxoStoreServices_AutoInitDisabled_Ready()
    {
        ServiceCollection services = CreateServices();

        services.AddTaxoStoreServices(o => o.EnableAutoInitialization = false);

        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.Equal(0, CountInitServices(provider));
        Assert.True(provider.GetRequiredService<TaxoStoreStatus>().IsReady);
    }

    [Fact]
    public void AddTaxoStoreServices_Twice_RegistersOnce()
    {
        ServiceCollection services = CreateServices();

        services.AddTaxoStoreServices();
        services.AddTaxoStoreServices();

        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.Equal(1, CountInitServices(provider));
        Assert.Single(provider.GetServices<ITaxoStore>());
    }

    [Fact]
    public void AddTaxoStoreServices_Configuration_Bound()
    {
        ServiceCollection services = CreateServices();
        IConfiguration config = BuildConfiguration(new()
        {
            ["ConnectionStrings:TaxoStore"] =
                "Host=h;Username=u;Password=p;Database=taxo1",
            ["TaxoStore:EnableAutoInitialization"] = "true",
            ["TaxoStore:InitializationDelaySeconds"] = "3",
            ["TaxoStore:InitializationRetryCount"] = "7",
            ["TaxoStore:StopOnInitializationFailure"] = "false",
            ["TaxoStore:SeedTreeSource"] = "t.csv",
            ["TaxoStore:SeedNodeSource"] = "n.csv"
        });

        services.AddTaxoStoreServices(config);

        using ServiceProvider provider = services.BuildServiceProvider();
        TaxoStoreServiceOptions options =
            provider.GetRequiredService<TaxoStoreServiceOptions>();
        Assert.Equal("Host=h;Username=u;Password=p;Database=taxo1",
            options.ConnectionString);
        Assert.Equal(3, options.InitializationDelaySeconds);
        Assert.Equal(7, options.InitializationRetryCount);
        Assert.False(options.StopOnInitializationFailure);
        Assert.Equal("t.csv", options.SeedTreeSource);
        Assert.Equal("n.csv", options.SeedNodeSource);
    }

    [Fact]
    public void AddTaxoStoreServices_Configuration_FurtherConfiguration()
    {
        ServiceCollection services = CreateServices();

        services.AddTaxoStoreServices(BuildConfiguration([]),
            o => o.EnableAutoInitialization = false);

        using ServiceProvider provider = services.BuildServiceProvider();
        Assert.True(provider.GetRequiredService<TaxoStoreStatus>().IsReady);
    }

    [Theory]
    [InlineData(typeof(TaxoTreeController))]
    [InlineData(typeof(TaxoNodeController))]
    public void Controllers_RequireDataReady(Type type)
    {
        Assert.NotNull(type.GetCustomAttribute<
            RequireDataReadyAttribute<TaxoStoreStatus>>());
    }

    [Fact]
    public void StatusController_ReturnsSnapshot()
    {
        TaxoStoreStatus status = new();
        status.Set(DataServiceState.Seeding, "seeding");
        TaxoStoreStatusController controller = new(status);

        OkObjectResult ok = Assert.IsType<OkObjectResult>(
            controller.GetStatus().Result);

        DataServiceStatusModel model =
            Assert.IsType<DataServiceStatusModel>(ok.Value);
        Assert.Equal("TaxoStore", model.Name);
        Assert.Equal(DataServiceState.Seeding, model.State);
        Assert.NotNull(typeof(TaxoStoreStatusController)
            .GetMethod(nameof(TaxoStoreStatusController.GetStatus))!
            .GetCustomAttribute<AllowWhenDataNotReadyAttribute>());
    }
}
