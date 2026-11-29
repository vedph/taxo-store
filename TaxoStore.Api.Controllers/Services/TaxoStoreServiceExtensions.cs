using Fusi.Api.DataServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Linq;
using TaxoStore.Core;
using TaxoStore.PgSql;

namespace TaxoStore.Api.Controllers.Services;

/// <summary>
/// Provides extension methods for registering TaxoStore services with an
/// IServiceCollection.
/// </summary>
public static class TaxoStoreServiceExtensions
{
    /// <summary>
    /// The name of the configuration section with TaxoStore options, and of
    /// the TaxoStore connection string (<c>ConnectionStrings:TaxoStore</c>).
    /// </summary>
    public const string SECTION_NAME = "TaxoStore";

    private static string? GetDefaultSeedFile(string name)
    {
        string path = Path.Combine(Directory.GetCurrentDirectory(),
            "wwwroot", "taxo", name);
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// Adds TaxoStore services to the service collection: the store
    /// (<see cref="ITaxoStore"/>, a thread-safe PostgreSQL singleton), the
    /// seeder (<see cref="TaxoStoreSeeder"/>), the status
    /// (<see cref="TaxoStoreStatus"/>), the health check (<c>taxostore</c>),
    /// the TaxoStore controllers, and, unless disabled, the background
    /// service initializing the database on startup. A missing database is
    /// created and seeded from the seed sources (by default, the CSV files
    /// in <c>wwwroot/taxo</c>, if any); an existing database with data is
    /// never reseeded. The host starts serving at once; TaxoStore endpoints
    /// return 503 until the data are ready. Calling this method more than
    /// once has no further effect.
    /// </summary>
    /// <param name="services">The service collection to which the tree services
    /// will be added.</param>
    /// <param name="configure">An optional delegate to configure the tree store
    /// service options before registration.</param>
    /// <returns>The same instance of <see cref="IServiceCollection"/> that was
    /// provided, to support method chaining.</returns>
    /// <exception cref="ArgumentNullException">services</exception>
    /// <exception cref="InvalidOperationException">invalid options</exception>
    public static IServiceCollection AddTaxoStoreServices(
        this IServiceCollection services,
        Action<TaxoStoreServiceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // configure options
        TaxoStoreServiceOptions options = new();
        configure?.Invoke(options);
        options.Validate();

        // idempotent
        if (services.Any(d => d.ServiceType == typeof(TaxoStoreStatus)))
            return services;

        // apply defaults where not provided
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            options.ConnectionString =
                TaxoStoreServiceOptions.DEFAULT_CONNECTION_STRING;
        }
        if (string.IsNullOrEmpty(options.SeedTreeSource))
            options.SeedTreeSource = GetDefaultSeedFile("trees.csv");
        if (string.IsNullOrEmpty(options.SeedNodeSource))
            options.SeedNodeSource = GetDefaultSeedFile("nodes.csv");
        if (string.IsNullOrEmpty(options.SeedMappingSource))
            options.SeedMappingSource = GetDefaultSeedFile("mappings.csv");
        if (string.IsNullOrEmpty(options.SeedFeatureSource))
            options.SeedFeatureSource = GetDefaultSeedFile("features.csv");

        TaxoStoreOptions storeOptions = options.ToTaxoStoreOptions();
        services.TryAddSingleton(options);

        // store
        services.TryAddSingleton<ITaxoStore>(sp =>
            new PgSqlTaxoStore(storeOptions,
                sp.GetRequiredService<ILogger<PgSqlTaxoStore>>()));

        // seeder, status, health check, initialization
        services.AddDataService<TaxoStoreStatus, TaxoStoreSeeder>(options,
            sp => new TaxoStoreSeeder(sp.GetRequiredService<ITaxoStore>(),
                storeOptions,
                sp.GetRequiredService<ILoggerFactory>()
                  .CreateLogger<TaxoStoreSeeder>()));

        // controllers from this assembly
        services.AddControllers()
            .AddApplicationPart(typeof(TaxoTreeController).Assembly);

        return services;
    }

    /// <summary>
    /// Adds TaxoStore services to the service collection, reading options
    /// from the <c>TaxoStore</c> configuration section, and the connection
    /// string from <c>ConnectionStrings:TaxoStore</c> when the section has no
    /// <c>ConnectionString</c>. See <see cref="AddTaxoStoreServices(
    /// IServiceCollection, Action{TaxoStoreServiceOptions})"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration root.</param>
    /// <param name="configure">Optional action to further configure options
    /// after binding them.</param>
    /// <returns>The service collection for chaining.</returns>
    /// <exception cref="ArgumentNullException">services or configuration
    /// </exception>
    public static IServiceCollection AddTaxoStoreServices(
        this IServiceCollection services,
        IConfiguration configuration,
        Action<TaxoStoreServiceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        return services.AddTaxoStoreServices(options =>
        {
            configuration.GetSection(SECTION_NAME).Bind(options);
            if (string.IsNullOrWhiteSpace(options.ConnectionString))
            {
                string? cs = configuration.GetConnectionString(SECTION_NAME);
                options.ConnectionString =
                    string.IsNullOrWhiteSpace(cs) ? null : cs;
            }
            configure?.Invoke(options);
        });
    }
}
