using Spectre.Console.Cli;
using System.ComponentModel;
using System.IO;
using ValidationResult = Spectre.Console.ValidationResult;

namespace TaxoStore.Cli.Core;

/// <summary>
/// Settings for <see cref="ImportStoreCommand"/>.
/// </summary>
public sealed class ImportStoreSettings : CommandSettings
{
    /// <summary>
    /// Path to the CSV file with tree definitions.
    /// </summary>
    [CommandArgument(0, "<TREES_CSV>")]
    [Description("Path to the CSV file with tree definitions.")]
    public string TreesPath { get; set; } = "";

    /// <summary>
    /// Path to the CSV file with node definitions.
    /// </summary>
    [CommandArgument(1, "<NODES_CSV>")]
    [Description("Path to the CSV file with node definitions.")]
    public string NodesPath { get; set; } = "";

    /// <summary>
    /// The name of the target database to create and seed.
    /// </summary>
    [CommandOption("-d|--database <NAME>")]
    [Description("The name of the target database to create and seed.")]
    public string Database { get; set; } = "";

    /// <summary>
    /// The PostgreSQL connection string template, with <c>{0}</c> as a
    /// placeholder for the database name. When not specified, it is read
    /// from the "Default" connection string in the tool's configuration
    /// (appsettings.json/appsettings.local.json/environment variables).
    /// </summary>
    [CommandOption("-c|--connection <TEMPLATE>")]
    [Description("The PostgreSQL connection string template, with {0} as a " +
        "placeholder for the database name. When not specified, it is read " +
        "from the 'Default' connection string in the tool's configuration.")]
    public string? ConnectionTemplate { get; set; }

    /// <summary>
    /// Path to the optional CSV file with node mappings.
    /// </summary>
    [CommandOption("-m|--mappings <MAPPINGS_CSV>")]
    [Description("Path to the optional CSV file with node mappings.")]
    public string? MappingsPath { get; set; }

    /// <summary>
    /// Path to the optional CSV file with node features.
    /// </summary>
    [CommandOption("-f|--features <FEATURES_CSV>")]
    [Description("Path to the optional CSV file with node features.")]
    public string? FeaturesPath { get; set; }

    /// <summary>
    /// True to replace the data of a ready database. This removes all its
    /// data, including any edits.
    /// </summary>
    [CommandOption("--force")]
    [Description("Replace the data of an existing database (all its data, " +
        "including any edits, are removed). Without this option, an " +
        "existing database is left untouched.")]
    [DefaultValue(false)]
    public bool Force { get; set; }

    /// <summary>
    /// Validates the settings.
    /// </summary>
    public override ValidationResult Validate()
    {
        if (string.IsNullOrWhiteSpace(Database))
        {
            return ValidationResult.Error(
                "A target database name is required (-d/--database).");
        }

        if (!File.Exists(TreesPath))
        {
            return ValidationResult.Error(
                $"Trees CSV file not found: {TreesPath}");
        }

        if (!File.Exists(NodesPath))
        {
            return ValidationResult.Error(
                $"Nodes CSV file not found: {NodesPath}");
        }

        if (!string.IsNullOrEmpty(MappingsPath) && !File.Exists(MappingsPath))
        {
            return ValidationResult.Error(
                $"Mappings CSV file not found: {MappingsPath}");
        }

        if (!string.IsNullOrEmpty(FeaturesPath) && !File.Exists(FeaturesPath))
        {
            return ValidationResult.Error(
                $"Features CSV file not found: {FeaturesPath}");
        }

        return ValidationResult.Success();
    }
}
