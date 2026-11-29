using Fusi.Api.DataServices;
using Fusi.Cli.Config;
using Fusi.Cli.Logging;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Spectre.Console;
using Spectre.Console.Cli;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TaxoStore.Core;
using TaxoStore.PgSql;

namespace TaxoStore.Cli.Core;

/// <summary>
/// The outcome of an import.
/// </summary>
public enum ImportStoreOutcome
{
    /// <summary>
    /// The database was ready, and it was left untouched.
    /// </summary>
    Skipped,

    /// <summary>
    /// The database was seeded.
    /// </summary>
    Seeded,

    /// <summary>
    /// Seeding was not possible (e.g. source files not found).
    /// </summary>
    Unavailable
}

/// <summary>
/// Creates and seeds a TaxoStore PostgreSQL database from CSV sources, using
/// the same seeder used by the TaxoStore API (<see cref="TaxoStoreSeeder"/>):
/// a missing database is created and seeded; a database whose seeding did
/// not complete is cleared and reseeded; a ready database (including one
/// created by a previous version) is left untouched, unless <c>--force</c>
/// is specified, which replaces all its data.
/// </summary>
public sealed class ImportStoreCommand : AsyncCommand<ImportStoreSettings>
{
    /// <summary>
    /// Gets the connection string template from the specified one, or from
    /// the <c>TaxoStore</c> connection string in the tool's configuration.
    /// </summary>
    /// <param name="template">The template, or null.</param>
    /// <returns>Template or null if none.</returns>
    internal static string? GetConnectionTemplate(string? template)
    {
        if (!string.IsNullOrEmpty(template)) return template;

        IConfiguration config = new ConfigurationBuilder()
            .AddCliDefaults()
            .Build();
        return config.GetConnectionString("TaxoStore");
    }

    /// <summary>
    /// Runs the import with the specified seeder.
    /// </summary>
    /// <param name="seeder">The seeder.</param>
    /// <param name="force">True to replace the data of a ready database
    /// (the seeder must have been created with
    /// <see cref="TaxoStoreSeeder.ReplaceExisting"/> true).</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancel">The cancellation token.</param>
    /// <returns>The outcome, with the final readiness when available.
    /// </returns>
    /// <exception cref="InvalidOperationException">seeded data not ready
    /// </exception>
    public static async Task<(ImportStoreOutcome Outcome,
        DataReadiness? Readiness)> RunAsync(IDataSeeder seeder, bool force,
        ILogger logger, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(seeder);
        ArgumentNullException.ThrowIfNull(logger);

        logger.LogInformation("TaxoStore import into {Target}",
            seeder.Describe());

        DataReadiness current = await seeder.CheckAsync(cancel);
        if (current.IsReady && !force)
        {
            logger.LogInformation("TaxoStore database ready ({Message}): " +
                "left untouched", current.Message);
            return (ImportStoreOutcome.Skipped, current);
        }

        string? unavailable = seeder.GetSeedingUnavailableReason();
        if (unavailable != null)
        {
            logger.LogError("TaxoStore import not possible: {Reason}",
                unavailable);
            return (ImportStoreOutcome.Unavailable, null);
        }

        if (current.IsReady)
        {
            logger.LogWarning("Replacing all the data of the ready " +
                "TaxoStore database ({Message})", current.Message);
        }

        DataReadiness seeded = await seeder.SeedAsync(cancel);
        if (!seeded.IsReady)
        {
            throw new InvalidOperationException(
                "TaxoStore import completed, but data are not ready: " +
                seeded.Message);
        }
        return (ImportStoreOutcome.Seeded, seeded);
    }

    /// <summary>
    /// Executes the import.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="settings">The command settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public override async Task<int> ExecuteAsync(CommandContext context,
        ImportStoreSettings settings, CancellationToken cancellationToken)
    {
        // resolve the connection string template, either from the command
        // line or from the tool's configuration (appsettings.json /
        // appsettings.local.json / environment variables)
        string? template = GetConnectionTemplate(settings.ConnectionTemplate);
        if (string.IsNullOrEmpty(template))
        {
            AnsiConsole.MarkupLine("[red]No connection string template " +
                "found. Specify one with -c/--connection, or configure a " +
                "'TaxoStore' connection string in appsettings.json.[/]");
            return 1;
        }

        TaxoStoreOptions options = new()
        {
            Source = string.Format(template, settings.Database),
            SeedSourceAsText = false,
            SeedTreeSource = settings.TreesPath,
            SeedNodeSource = settings.NodesPath,
            SeedMappingSource = settings.MappingsPath,
            SeedFeatureSource = settings.FeaturesPath
        };

        AnsiConsole.MarkupLine("Importing TaxoStore database [cyan]{0}[/]:",
            settings.Database.EscapeMarkup());
        AnsiConsole.MarkupLine("  trees:  [grey]{0}[/]",
            settings.TreesPath.EscapeMarkup());
        AnsiConsole.MarkupLine("  nodes:  [grey]{0}[/]",
            settings.NodesPath.EscapeMarkup());
        if (!string.IsNullOrEmpty(settings.MappingsPath))
        {
            AnsiConsole.MarkupLine("  mappings:  [grey]{0}[/]",
                settings.MappingsPath.EscapeMarkup());
        }
        if (!string.IsNullOrEmpty(settings.FeaturesPath))
        {
            AnsiConsole.MarkupLine("  features:  [grey]{0}[/]",
                settings.FeaturesPath.EscapeMarkup());
        }
        if (settings.Force)
        {
            AnsiConsole.MarkupLine("  [yellow]--force: the data of an " +
                "existing database will be replaced[/]");
        }

        try
        {
            using PgSqlTaxoStore store = new(options,
                LogService.CreateLogger<PgSqlTaxoStore>());
            TaxoStoreSeeder seeder = new(store, options,
                LogService.CreateLogger<TaxoStoreSeeder>())
            {
                ReplaceExisting = settings.Force
            };

            (ImportStoreOutcome outcome, DataReadiness? readiness) =
                await RunAsync(seeder, settings.Force,
                    LogService.CreateLogger<ImportStoreCommand>(),
                    cancellationToken);

            switch (outcome)
            {
                case ImportStoreOutcome.Skipped:
                    AnsiConsole.MarkupLine("[yellow]The database exists and " +
                        "is ready: it was left untouched. Use --force to " +
                        "replace its data.[/]");
                    return 0;
                case ImportStoreOutcome.Unavailable:
                    AnsiConsole.MarkupLine("[red]Import not possible: see " +
                        "the log.[/]");
                    return 1;
                default:
                    string nodes = "?";
                    readiness?.Metadata?.TryGetValue(
                        TaxoStoreDatabaseInfo.META_NODES, out nodes!);
                    AnsiConsole.MarkupLine("[green]Import completed: {0} " +
                        "nodes.[/]", (nodes ?? "?").EscapeMarkup());
                    return 0;
            }
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine("[red]Import failed: {0}[/]",
                ex.Message.EscapeMarkup());
            return 2;
        }
    }
}

/// <summary>
/// Settings for <see cref="InfoStoreCommand"/>.
/// </summary>
public sealed class InfoStoreSettings : CommandSettings
{
    /// <summary>
    /// The database name.
    /// </summary>
    [CommandOption("-d|--database <NAME>")]
    [System.ComponentModel.Description("The name of the database.")]
    public string Database { get; set; } = "";

    /// <summary>
    /// The connection string template, or null to use the configured one.
    /// </summary>
    [CommandOption("-c|--connection <TEMPLATE>")]
    [System.ComponentModel.Description("The PostgreSQL connection string " +
        "template, with {0} as a placeholder for the database name.")]
    public string? ConnectionTemplate { get; set; }

    /// <summary>
    /// Validates the settings.
    /// </summary>
    /// <returns>Result.</returns>
    public override ValidationResult Validate() =>
        string.IsNullOrWhiteSpace(Database)
            ? ValidationResult.Error(
                "A database name is required (-d/--database).")
            : ValidationResult.Success();
}

/// <summary>
/// Shows information about a TaxoStore database (state, counts, seed
/// metadata), without changing it.
/// </summary>
public sealed class InfoStoreCommand : AsyncCommand<InfoStoreSettings>
{
    /// <summary>
    /// Executes the command.
    /// </summary>
    /// <param name="context">The command context.</param>
    /// <param name="settings">The command settings.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>0 if ready, 3 if not ready, 1 on error.</returns>
    public override async Task<int> ExecuteAsync(CommandContext context,
        InfoStoreSettings settings, CancellationToken cancellationToken)
    {
        string? template = ImportStoreCommand.GetConnectionTemplate(
            settings.ConnectionTemplate);
        if (string.IsNullOrEmpty(template))
        {
            AnsiConsole.MarkupLine("[red]No connection string template " +
                "found.[/]");
            return 1;
        }

        string cs = string.Format(template, settings.Database);
        using PgSqlTaxoStore store = new(new TaxoStoreOptions { Source = cs });

        AnsiConsole.MarkupLine("[red]TAXOSTORE DATABASE INFO[/]");
        AnsiConsole.MarkupLine("Store: [cyan]{0}[/]",
            ConnectionStringRedactor.Redact(cs).EscapeMarkup());

        TaxoStoreDatabaseInfo info = await store.GetInfoAsync(
            cancellationToken);
        string color = info.IsReady ? "green" : "yellow";
        AnsiConsole.MarkupLine($"State: [{color}]{info.State}[/]");
        if (info.Message != null)
            AnsiConsole.MarkupLine("Message: {0}", info.Message.EscapeMarkup());

        if (info.Metadata.Count > 0)
        {
            Table table = new();
            table.AddColumn("name");
            table.AddColumn("value");
            foreach (KeyValuePair<string, string> p in info.Metadata)
                table.AddRow(p.Key.EscapeMarkup(), p.Value.EscapeMarkup());
            AnsiConsole.Write(table);
        }

        return info.IsReady ? 0 : 3;
    }
}
