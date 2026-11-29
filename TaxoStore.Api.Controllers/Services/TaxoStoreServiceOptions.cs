using Fusi.Api.DataServices;
using TaxoStore.Core;

namespace TaxoStore.Api.Controllers.Services;

/// <summary>
/// Options for configuring the TaxoStore service. The initialization options
/// (<c>EnableAutoInitialization</c>, <c>InitializationDelaySeconds</c>,
/// <c>InitializationRetryCount</c>, <c>InitializationRetryDelaySeconds</c>,
/// <c>StopOnInitializationFailure</c>) are inherited from
/// <see cref="DataInitializationOptions"/>.
/// </summary>
public class TaxoStoreServiceOptions : DataInitializationOptions
{
    /// <summary>
    /// The default connection string, used when none is configured.
    /// </summary>
    public const string DEFAULT_CONNECTION_STRING =
        "Server=localhost;Database=taxo;User Id=postgres;" +
        "Password=postgres;Include Error Detail=True";

    /// <summary>
    /// Gets or sets the PostgreSQL connection string, including the database
    /// name. For example: "Server=localhost;Database=trees;User Id=postgres;
    /// Password=pwd". If null, defaults to <see cref="DEFAULT_CONNECTION_STRING"/>.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the CSV file with the trees used to seed a new database.
    /// If null, <c>wwwroot/taxo/trees.csv</c> is used when it exists.
    /// </summary>
    public string? SeedTreeSource { get; set; }

    /// <summary>
    /// Gets or sets the CSV file with the nodes used to seed a new database.
    /// If null, <c>wwwroot/taxo/nodes.csv</c> is used when it exists.
    /// </summary>
    public string? SeedNodeSource { get; set; }

    /// <summary>
    /// Gets or sets the optional CSV file with the node mappings used to
    /// seed a new database. If null, <c>wwwroot/taxo/mappings.csv</c> is used
    /// when it exists.
    /// </summary>
    public string? SeedMappingSource { get; set; }

    /// <summary>
    /// Gets or sets the optional CSV file with the node features used to
    /// seed a new database. If null, <c>wwwroot/taxo/features.csv</c> is used
    /// when it exists.
    /// </summary>
    public string? SeedFeatureSource { get; set; }

    /// <summary>
    /// Creates a new instance of the TaxoStoreOptions class using the current
    /// configuration values.
    /// </summary>
    /// <returns>A TaxoStoreOptions object initialized with the current
    /// connection string, seed tree source, seed node source, seed
    /// mapping source, and seed feature source.</returns>
    public TaxoStoreOptions ToTaxoStoreOptions()
    {
        return new TaxoStoreOptions
        {
            Source = ConnectionString ?? "",
            SeedTreeSource = SeedTreeSource,
            SeedNodeSource = SeedNodeSource,
            SeedMappingSource = SeedMappingSource,
            SeedFeatureSource = SeedFeatureSource
        };
    }
}
