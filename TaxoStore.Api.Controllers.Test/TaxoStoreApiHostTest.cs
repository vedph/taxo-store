using Fusi.DbManager.PgSql;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using TaxoStore.Api.Controllers.Services;

namespace TaxoStore.Api.Controllers.Test;

/// <summary>
/// End-to-end tests running a real host with TaxoStore services.
/// </summary>
[Collection(nameof(HostTestCollection))]
public sealed class TaxoStoreApiHostTest : IDisposable
{
    private const string CS_TEMPLATE =
        "User ID=postgres;Password=postgres;Host=localhost;Port=5432;Database={0}";
    private const string DB_NAME = "taxo-store-test-host";

    private readonly PgSqlDbManager _dbManager = new(CS_TEMPLATE);
    private readonly string _dir;

    public TaxoStoreApiHostTest()
    {
        RemoveDatabase();
        _dir = Path.Combine(Path.GetTempPath(), "taxo-api-test-" +
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        RemoveDatabase();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private void RemoveDatabase()
    {
        NpgsqlConnection.ClearAllPools();
        if (_dbManager.Exists(DB_NAME)) _dbManager.RemoveDatabase(DB_NAME);
    }

    private static async Task<WebApplication> StartAsync(
        Action<TaxoStoreServiceOptions> configure)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddTaxoStoreServices(configure);

        WebApplication app = builder.Build();
        app.MapControllers();
        app.MapHealthChecks("/health");
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static HttpClient CreateClient(WebApplication app) =>
        new() { BaseAddress = new Uri(app.Urls.First()) };

    private static async Task<string?> GetStateAsync(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync(
            "api/taxostore/status", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using JsonDocument doc = JsonDocument.Parse(
            await response.Content.ReadAsStringAsync(
                TestContext.Current.CancellationToken));
        return doc.RootElement.GetProperty("state").GetString();
    }

    [Fact]
    public async Task MissingSeedFiles_Unavailable()
    {
        await using WebApplication app = await StartAsync(o =>
        {
            o.ConnectionString = string.Format(CS_TEMPLATE, DB_NAME);
            o.SeedTreeSource = Path.Combine(_dir, "missing-trees.csv");
            o.SeedNodeSource = Path.Combine(_dir, "missing-nodes.csv");
        });
        await app.Services.GetRequiredService<TaxoStoreStatus>()
            .WaitForSettledAsync(TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30),
                TestContext.Current.CancellationToken);
        using HttpClient client = CreateClient(app);

        Assert.Equal("Unavailable", await GetStateAsync(client));
        HttpResponseMessage health = await client.GetAsync("health",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        // the database was not created
        Assert.False(_dbManager.Exists(DB_NAME));

        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task SeedFiles_SeededAndHealthy()
    {
        string trees = Path.Combine(_dir, "trees.csv");
        File.WriteAllText(trees, "id,name,note\nfruits,Common Fruits,\n");
        string nodes = Path.Combine(_dir, "nodes.csv");
        File.WriteAllText(nodes, "tree_n,parent_key,key,label,filtered_label\n" +
            "1,,fruit,Fruits,fruits\n1,fruit,citrus,Citrus,citrus\n");

        await using WebApplication app = await StartAsync(o =>
        {
            o.ConnectionString = string.Format(CS_TEMPLATE, DB_NAME);
            o.SeedTreeSource = trees;
            o.SeedNodeSource = nodes;
        });
        TaxoStoreStatus status = app.Services.GetRequiredService<TaxoStoreStatus>();
        Assert.True(await status.WaitUntilReadyAsync(
            TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(30),
                TestContext.Current.CancellationToken));
        Assert.Equal("2", status.Metadata!["nodes"]);
        using HttpClient client = CreateClient(app);

        Assert.Equal("Ready", await GetStateAsync(client));
        HttpResponseMessage health = await client.GetAsync("health",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}

[CollectionDefinition(nameof(HostTestCollection), DisableParallelization = true)]
public sealed class HostTestCollection { }
