using Fusi.Api.DataServices;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TaxoStore.Cli.Core.Test;

public sealed class ImportStoreCommandTest
{
    private sealed class FakeSeeder : IDataSeeder
    {
        public bool Ready { get; set; }
        public bool SeedResultReady { get; set; } = true;
        public string? Unavailable { get; set; }
        public int SeedCount { get; private set; }

        public string Describe() => "fake";

        public Task<DataReadiness> CheckAsync(CancellationToken cancel = default)
            => Task.FromResult(Ready
                ? DataReadiness.Ready("ok")
                : DataReadiness.NotReady("missing"));

        public string? GetSeedingUnavailableReason() => Unavailable;

        public Task<DataReadiness> SeedAsync(CancellationToken cancel = default)
        {
            SeedCount++;
            return Task.FromResult(SeedResultReady
                ? DataReadiness.Ready("seeded")
                : DataReadiness.NotReady("empty"));
        }
    }

    [Fact]
    public async Task RunAsync_NotReady_Seeds()
    {
        FakeSeeder seeder = new();

        (ImportStoreOutcome outcome, _) = await ImportStoreCommand.RunAsync(
            seeder, false, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        Assert.Equal(ImportStoreOutcome.Seeded, outcome);
        Assert.Equal(1, seeder.SeedCount);
    }

    [Fact]
    public async Task RunAsync_Ready_LeftUntouched()
    {
        FakeSeeder seeder = new() { Ready = true };

        (ImportStoreOutcome outcome, _) = await ImportStoreCommand.RunAsync(
            seeder, false, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        Assert.Equal(ImportStoreOutcome.Skipped, outcome);
        Assert.Equal(0, seeder.SeedCount);
    }

    [Fact]
    public async Task RunAsync_ReadyForced_Seeds()
    {
        FakeSeeder seeder = new() { Ready = true };

        (ImportStoreOutcome outcome, _) = await ImportStoreCommand.RunAsync(
            seeder, true, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        Assert.Equal(ImportStoreOutcome.Seeded, outcome);
        Assert.Equal(1, seeder.SeedCount);
    }

    [Fact]
    public async Task RunAsync_ReadyWithUnavailableSources_Skipped()
    {
        // a ready database is left untouched even if sources are missing
        FakeSeeder seeder = new() { Ready = true, Unavailable = "no files" };

        (ImportStoreOutcome outcome, _) = await ImportStoreCommand.RunAsync(
            seeder, false, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        Assert.Equal(ImportStoreOutcome.Skipped, outcome);
    }

    [Fact]
    public async Task RunAsync_Unavailable_NotSeeded()
    {
        FakeSeeder seeder = new() { Unavailable = "no files" };

        (ImportStoreOutcome outcome, _) = await ImportStoreCommand.RunAsync(
            seeder, false, NullLogger.Instance,
            TestContext.Current.CancellationToken);

        Assert.Equal(ImportStoreOutcome.Unavailable, outcome);
        Assert.Equal(0, seeder.SeedCount);
    }

    [Fact]
    public async Task RunAsync_SeededNotReady_Throws()
    {
        FakeSeeder seeder = new() { SeedResultReady = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ImportStoreCommand.RunAsync(seeder, false, NullLogger.Instance,
                TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ImportSettings_MissingFiles_Invalid()
    {
        ImportStoreSettings settings = new()
        {
            Database = "taxo",
            TreesPath = Path.Combine(Path.GetTempPath(),
                Guid.NewGuid().ToString("N") + ".csv"),
            NodesPath = "x.csv"
        };

        Assert.False(settings.Validate().Successful);
    }

    [Fact]
    public void ImportSettings_NoDatabase_Invalid()
    {
        Assert.False(new ImportStoreSettings().Validate().Successful);
    }

    [Fact]
    public void ImportSettings_Force_DefaultFalse()
    {
        Assert.False(new ImportStoreSettings().Force);
    }

    [Fact]
    public void InfoSettings_NoDatabase_Invalid()
    {
        Assert.False(new InfoStoreSettings().Validate().Successful);
        Assert.True(new InfoStoreSettings { Database = "taxo" }
            .Validate().Successful);
    }

    [Fact]
    public void GetConnectionTemplate_Explicit_Wins()
    {
        Assert.Equal("Host=x;Database={0}",
            ImportStoreCommand.GetConnectionTemplate("Host=x;Database={0}"));
    }
}
