using Fusi.Api.DataServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using TaxoStore.Core;

namespace TaxoStore.PgSql;

/// <summary>
/// The TaxoStore data seeder, shared by the API (for its startup
/// initialization) and by the CLI tool. As TaxoStore data can be edited, a
/// ready database (including one created by a previous version) is never
/// reseeded, unless <see cref="ReplaceExisting"/> is true: seeding happens
/// only when the database is missing, or when a previous seeding did not
/// complete.
/// </summary>
public sealed class TaxoStoreSeeder : IDataSeeder
{
    private readonly ITaxoStore _store;
    private readonly TaxoStoreOptions _options;
    private readonly string _target;
    private readonly ILogger _logger;
    private TaxoStoreDatabaseInfo? _lastInfo;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxoStoreSeeder"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="options">The options the store was created with, used to
    /// describe the store and to check the seed sources.</param>
    /// <param name="logger">The optional logger.</param>
    /// <exception cref="ArgumentNullException">store or options</exception>
    public TaxoStoreSeeder(ITaxoStore store, TaxoStoreOptions options,
        ILogger? logger = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _target = "PostgreSQL " + ConnectionStringRedactor.Redact(options.Source);
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// True to replace the data of a ready database when seeding (e.g. for
    /// the CLI <c>--force</c> option). This removes all its data, including
    /// any edits. Default is false.
    /// </summary>
    public bool ReplaceExisting { get; init; }

    /// <summary>
    /// Describes the target store and the seed sources.
    /// </summary>
    /// <returns>Description.</returns>
    public string Describe() =>
        $"{_target}; source: {PgSqlTaxoStore.DescribeSeedSources(_options)}";

    /// <summary>
    /// Checks whether the data are ready. When they are, the schema of the
    /// existing database is upgraded if needed (via
    /// <see cref="ITaxoStore.InitializeAsync"/>), as at startup in previous
    /// versions; data are never changed.
    /// </summary>
    /// <param name="cancel">The cancellation token.</param>
    /// <returns>Result.</returns>
    public async Task<DataReadiness> CheckAsync(
        CancellationToken cancel = default)
    {
        TaxoStoreDatabaseInfo info = await _store.GetInfoAsync(cancel)
            .ConfigureAwait(false);
        _lastInfo = info;
        _logger.LogDebug("TaxoStore database info: {Info}", info);

        if (!info.IsReady)
            return DataReadiness.NotReady(info.Message ?? info.State.ToString());

        // upgrade the schema of an existing database, if needed
        await _store.InitializeAsync().ConfigureAwait(false);
        return DataReadiness.Ready(info.Message, info.Metadata);
    }

    /// <summary>
    /// Gets the reason why seeding is not possible: configured seed files
    /// not found, or an interrupted seeding which cannot be repeated because
    /// no seed sources are configured. A missing database can always be
    /// created, even without seed sources (it is then empty).
    /// </summary>
    /// <returns>Reason or null.</returns>
    public string? GetSeedingUnavailableReason()
    {
        if (!_options.SeedSourceAsText)
        {
            List<string> missing = [];
            foreach (string? path in new[]
            {
                _options.SeedTreeSource,
                _options.SeedNodeSource,
                _options.SeedMappingSource,
                _options.SeedFeatureSource
            })
            {
                if (!string.IsNullOrEmpty(path) && !File.Exists(path))
                    missing.Add(path);
            }
            if (missing.Count > 0)
            {
                return "seed source file(s) not found: " +
                    string.Join(", ", missing);
            }
        }

        bool hasSources = !string.IsNullOrEmpty(_options.SeedTreeSource) &&
            !string.IsNullOrEmpty(_options.SeedNodeSource);
        if (_lastInfo?.IsSeedingInterrupted == true && !hasSources)
        {
            return "a previous seeding did not complete, and no seed " +
                "sources (trees and nodes CSV) are configured to repeat it. " +
                "Configure them and restart, or reimport with taxo-tool " +
                "import-store --force";
        }
        return null;
    }

    /// <summary>
    /// Seeds the database (see <see cref="ITaxoStore.SeedAsync"/>).
    /// </summary>
    /// <param name="cancel">The cancellation token.</param>
    /// <returns>The readiness of the data after seeding.</returns>
    public async Task<DataReadiness> SeedAsync(
        CancellationToken cancel = default)
    {
        int count = await _store.SeedAsync(ReplaceExisting, cancel)
            .ConfigureAwait(false);
        _logger.LogInformation("TaxoStore: seeded {Count} nodes", count);
        return await CheckAsync(cancel).ConfigureAwait(false);
    }
}
