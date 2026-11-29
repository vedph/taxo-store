using Fusi.Api.DataServices;
using Fusi.DbManager.PgSql;
using Npgsql;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using TaxoStore.Core;

namespace TaxoStore.PgSql.Test;

[Collection(nameof(NonParallelResourceCollection))]
public sealed class PgSqlTaxoStoreSeedingTest : IDisposable
{
    private const string CS_TEMPLATE =
        "User ID=postgres;Password=postgres;Host=localhost;Port=5432;Database={0}";
    private const string DB_NAME = "taxo-store-test-seed";

    private const string TREES_CSV = "id,name,note\n" +
        "languages,Programming Languages,\n" +
        "fruits,Common Fruits,\n";

    private const string NODES_CSV = "tree_n,parent_key,key,label,filtered_label\n" +
        "1,,prog,Programming,programming\n" +
        "1,prog,oop,Object-Oriented,object oriented\n" +
        "1,oop,csharp,C#,c\n" +
        "2,,fruit,Fruits,fruits\n" +
        "2,fruit,citrus,Citrus,citrus\n";

    private readonly PgSqlDbManager _dbManager = new(CS_TEMPLATE);

    public PgSqlTaxoStoreSeedingTest()
    {
        RemoveDatabase();
    }

    public void Dispose()
    {
        RemoveDatabase();
    }

    private static string ConnectionString => string.Format(CS_TEMPLATE, DB_NAME);

    private void RemoveDatabase()
    {
        NpgsqlConnection.ClearAllPools();
        if (_dbManager.Exists(DB_NAME)) _dbManager.RemoveDatabase(DB_NAME);
    }

    private static TaxoStoreOptions CreateOptions(bool sources = true) => new()
    {
        Source = ConnectionString,
        SeedSourceAsText = sources,
        SeedTreeSource = sources ? TREES_CSV : null,
        SeedNodeSource = sources ? NODES_CSV : null
    };

    private static PgSqlTaxoStore CreateStore(bool sources = true) =>
        new(CreateOptions(sources));

    private static async Task ExecuteSqlAsync(string sql)
    {
        await using NpgsqlConnection connection = new(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand cmd = new(sql, connection);
        await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private static TaxoNode CreateUserNode() => new()
    {
        TreeId = "fruits",
        Key = "user-edit",
        Label = "Added by a user"
    };

    #region Store
    [Fact]
    public async Task GetInfo_NoDatabase_MissingWithoutCreatingIt()
    {
        using PgSqlTaxoStore store = CreateStore();

        TaxoStoreDatabaseInfo info = await store.GetInfoAsync(
            TestContext.Current.CancellationToken);

        Assert.Equal(TaxoStoreDatabaseState.Missing, info.State);
        Assert.False(_dbManager.Exists(DB_NAME));
    }

    [Fact]
    public async Task Initialize_MissingWithSources_SeededWithMetadata()
    {
        using PgSqlTaxoStore store = CreateStore();

        await store.InitializeAsync();

        TaxoStoreDatabaseInfo info = await store.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Ready, info.State);
        Assert.Equal(2, info.TreeCount);
        Assert.Equal(5, info.NodeCount);
        Assert.Equal("5", info.Metadata[TaxoStoreDatabaseInfo.META_NODES]);
        Assert.Equal("CSV text", info.Metadata[TaxoStoreDatabaseInfo.META_SOURCE]);
        Assert.True(info.Metadata.ContainsKey(
            TaxoStoreDatabaseInfo.META_SEED_STARTED));
        Assert.True(info.Metadata.ContainsKey(
            TaxoStoreDatabaseInfo.META_SEED_COMPLETED));
        Assert.False(string.IsNullOrEmpty(
            info.Metadata[TaxoStoreDatabaseInfo.META_VERSION]));
    }

    [Fact]
    public async Task Initialize_MissingWithoutSources_ReadyEmpty()
    {
        using PgSqlTaxoStore store = CreateStore(false);

        await store.InitializeAsync();

        TaxoStoreDatabaseInfo info = await store.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Ready, info.State);
        Assert.Equal(0, info.NodeCount);
        Assert.Equal("none", info.Metadata[TaxoStoreDatabaseInfo.META_SOURCE]);
    }

    [Fact]
    public async Task Initialize_ReadyWithEdits_NeverReseeded()
    {
        using (PgSqlTaxoStore store = CreateStore())
        {
            await store.InitializeAsync();
            await store.AddNodeAsync(CreateUserNode());
            await store.DeleteTreeAsync("languages");
        }
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore();
        await store2.InitializeAsync();

        Assert.Null(await store2.GetTreeAsync("languages"));
        Assert.NotNull(await store2.GetNodeFromKeyAsync("fruits", "user-edit"));
    }

    [Fact]
    public async Task GetInfo_NoMetadata_LegacyAndKept()
    {
        using (PgSqlTaxoStore store = CreateStore())
        {
            await store.InitializeAsync();
            await store.AddNodeAsync(CreateUserNode());
        }
        // simulate a database created before 3.1.0
        await ExecuteSqlAsync("DROP TABLE meta");
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore();
        TaxoStoreDatabaseInfo info = await store2.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Legacy, info.State);
        Assert.True(info.IsReady);

        // initialization upgrades the schema (adding an empty meta table),
        // and keeps the data; the database stays legacy
        await store2.InitializeAsync();
        Assert.NotNull(await store2.GetNodeFromKeyAsync("fruits", "user-edit"));
        Assert.Equal(TaxoStoreDatabaseState.Legacy, (await store2.GetInfoAsync(
            TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task Initialize_LegacyEmpty_NotReseeded()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        // a legacy database emptied by its users is a valid state
        await ExecuteSqlAsync("DROP TABLE meta; " +
            "TRUNCATE TABLE node_feature, node_mapping, node, tree");
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore();
        await store2.InitializeAsync();

        TaxoStoreDatabaseInfo info = await store2.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Legacy, info.State);
        Assert.Equal(0, info.TreeCount);
    }

    [Fact]
    public async Task Initialize_InterruptedWithSources_ClearedAndReseeded()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        // simulate an interrupted seeding
        await ExecuteSqlAsync("DELETE FROM meta WHERE name='seed_completed'; " +
            "DELETE FROM node WHERE key='csharp'");
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore();
        TaxoStoreDatabaseInfo info = await store2.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Incomplete, info.State);
        Assert.True(info.IsSeedingInterrupted);

        await store2.InitializeAsync();

        info = await store2.GetInfoAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Ready, info.State);
        Assert.Equal(5, info.NodeCount);
        Assert.NotNull(await store2.GetNodeFromKeyAsync("languages", "csharp"));
    }

    [Fact]
    public async Task Initialize_InterruptedWithoutSources_LeftAsIs()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        await ExecuteSqlAsync("DELETE FROM meta WHERE name='seed_completed'");
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore(false);
        await store2.InitializeAsync();

        TaxoStoreDatabaseInfo info = await store2.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Incomplete, info.State);
        Assert.Equal(5, info.NodeCount);
    }

    [Fact]
    public async Task Initialize_EmptyDatabaseWithoutTables_SchemaCreated()
    {
        // simulate a failed creation
        _dbManager.CreateDatabase(DB_NAME, "SELECT 1;", null);

        using PgSqlTaxoStore store = CreateStore();
        TaxoStoreDatabaseInfo info = await store.GetInfoAsync(
            TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Incomplete, info.State);
        Assert.False(info.IsSeedingInterrupted);

        await store.InitializeAsync();

        info = await store.GetInfoAsync(TestContext.Current.CancellationToken);
        Assert.Equal(TaxoStoreDatabaseState.Ready, info.State);
        Assert.Equal(5, info.NodeCount);
    }

    [Fact]
    public async Task Initialize_ForeignDatabase_NeverChanged()
    {
        // a database with other tables is not a TaxoStore database
        _dbManager.CreateDatabase(DB_NAME,
            "CREATE TABLE other (a INT); INSERT INTO other VALUES (1);", null);

        using PgSqlTaxoStore store = CreateStore();
        Assert.Contains("not a TaxoStore database", (await store.GetInfoAsync(
            TestContext.Current.CancellationToken)).Message);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.InitializeAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SeedAsync(true, TestContext.Current.CancellationToken));

        await using NpgsqlConnection connection = new(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand cmd = new("SELECT COUNT(*) FROM other",
            connection);
        Assert.Equal(1L, await cmd.ExecuteScalarAsync(
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task SeedAsync_ReadyWithoutReplace_ThrowsAndKeepsData()
    {
        using PgSqlTaxoStore store = CreateStore();
        await store.InitializeAsync();
        await store.AddNodeAsync(CreateUserNode());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SeedAsync(false, TestContext.Current.CancellationToken));

        Assert.NotNull(await store.GetNodeFromKeyAsync("fruits", "user-edit"));
    }

    [Fact]
    public async Task SeedAsync_Replace_ReplacesData()
    {
        using PgSqlTaxoStore store = CreateStore();
        await store.InitializeAsync();
        await store.AddNodeAsync(CreateUserNode());

        int count = await store.SeedAsync(true,
            TestContext.Current.CancellationToken);

        Assert.Equal(5, count);
        Assert.Null(await store.GetNodeFromKeyAsync("fruits", "user-edit"));
        Assert.Equal(TaxoStoreDatabaseState.Ready, (await store.GetInfoAsync(
            TestContext.Current.CancellationToken)).State);
    }

    [Fact]
    public async Task SeedAsync_ExistingWithoutSources_Throws()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        NpgsqlConnection.ClearAllPools();

        using PgSqlTaxoStore store2 = CreateStore(false);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => store2.SeedAsync(true, TestContext.Current.CancellationToken));
        Assert.Equal(5, (await store2.GetInfoAsync(
            TestContext.Current.CancellationToken)).NodeCount);
    }

    [Fact]
    public async Task SeedAsync_Missing_CreatesAndSeeds()
    {
        using PgSqlTaxoStore store = CreateStore();

        int count = await store.SeedAsync(false,
            TestContext.Current.CancellationToken);

        Assert.Equal(5, count);
        Assert.NotNull(await store.GetTreeAsync("fruits"));
    }

    [Fact]
    public async Task FirstAccess_Concurrent_SeedsOnce()
    {
        using PgSqlTaxoStore store = CreateStore();

        TaxoTree?[] trees = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => Task.Run(() => store.GetTreeAsync("fruits"),
                TestContext.Current.CancellationToken)));

        Assert.All(trees, Assert.NotNull);
        Assert.Equal(5, (await store.GetInfoAsync(
            TestContext.Current.CancellationToken)).NodeCount);
    }
    #endregion

    #region Seeder
    [Fact]
    public async Task Seeder_Missing_SeedsAndReady()
    {
        TaxoStoreOptions options = CreateOptions();
        using PgSqlTaxoStore store = new(options);
        TaxoStoreSeeder seeder = new(store, options);

        Assert.Contains("CSV text", seeder.Describe());
        Assert.DoesNotContain("Password=postgres", seeder.Describe());
        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);
        Assert.Null(seeder.GetSeedingUnavailableReason());

        DataReadiness seeded = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(seeded.IsReady);
        Assert.Equal("5", seeded.Metadata![TaxoStoreDatabaseInfo.META_NODES]);
    }

    [Fact]
    public async Task Seeder_CheckReadyLegacy_UpgradesSchema()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        await ExecuteSqlAsync("DROP TABLE meta; DROP TABLE node_feature");
        NpgsqlConnection.ClearAllPools();

        TaxoStoreOptions options = CreateOptions(false);
        using PgSqlTaxoStore store2 = new(options);
        TaxoStoreSeeder seeder = new(store2, options);

        Assert.True((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);

        // the schema was upgraded: features work again
        await using NpgsqlConnection connection = new(ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using NpgsqlCommand cmd = new(
            "SELECT to_regclass('public.node_feature') IS NOT NULL", connection);
        Assert.Equal(true, await cmd.ExecuteScalarAsync(
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Seeder_InterruptedWithoutSources_Unavailable()
    {
        using (PgSqlTaxoStore store = CreateStore())
            await store.InitializeAsync();
        await ExecuteSqlAsync("DELETE FROM meta WHERE name='seed_completed'");
        NpgsqlConnection.ClearAllPools();

        TaxoStoreOptions options = CreateOptions(false);
        using PgSqlTaxoStore store2 = new(options);
        TaxoStoreSeeder seeder = new(store2, options);

        Assert.False((await seeder.CheckAsync(
            TestContext.Current.CancellationToken)).IsReady);
        Assert.Contains("did not complete", seeder.GetSeedingUnavailableReason());
    }

    [Fact]
    public void Seeder_MissingFiles_Unavailable()
    {
        string missing = Path.Combine(Path.GetTempPath(),
            Guid.NewGuid().ToString("N") + ".csv");
        TaxoStoreOptions options = new()
        {
            Source = ConnectionString,
            SeedTreeSource = missing,
            SeedNodeSource = missing
        };
        using PgSqlTaxoStore store = new(options);
        TaxoStoreSeeder seeder = new(store, options);

        Assert.Contains(missing, seeder.GetSeedingUnavailableReason());
    }

    [Fact]
    public async Task Seeder_ReplaceExisting_Replaces()
    {
        TaxoStoreOptions options = CreateOptions();
        using PgSqlTaxoStore store = new(options);
        await store.InitializeAsync();
        await store.AddNodeAsync(CreateUserNode());
        TaxoStoreSeeder seeder = new(store, options) { ReplaceExisting = true };

        DataReadiness seeded = await seeder.SeedAsync(
            TestContext.Current.CancellationToken);

        Assert.True(seeded.IsReady);
        Assert.Null(await store.GetNodeFromKeyAsync("fruits", "user-edit"));
    }
    #endregion
}
