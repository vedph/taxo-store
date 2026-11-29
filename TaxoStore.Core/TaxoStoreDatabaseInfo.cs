using System.Collections.Generic;

namespace TaxoStore.Core;

/// <summary>
/// The state of a TaxoStore database.
/// </summary>
public enum TaxoStoreDatabaseState
{
    /// <summary>
    /// The database does not exist.
    /// </summary>
    Missing = 0,

    /// <summary>
    /// The database exists, but its seeding started and did not complete
    /// (e.g. it was interrupted), or its tables were not created. Its data
    /// come only from the failed seeding, so they can be replaced.
    /// </summary>
    Incomplete,

    /// <summary>
    /// The database exists, without seed metadata, because it was created
    /// by a version before 3.1.0. It is ready, whatever its content.
    /// </summary>
    Legacy,

    /// <summary>
    /// The database was created (and seeded, if seed sources were
    /// configured), and it is ready.
    /// </summary>
    Ready
}

/// <summary>
/// Information about a TaxoStore database.
/// </summary>
public sealed class TaxoStoreDatabaseInfo
{
    /// <summary>
    /// The metadata key for the time seeding started (ISO 8601, UTC).
    /// </summary>
    public const string META_SEED_STARTED = "seed_started";

    /// <summary>
    /// The metadata key for the time seeding completed (ISO 8601, UTC).
    /// This is written as the last seeding step, so that its presence means
    /// that seeding completed.
    /// </summary>
    public const string META_SEED_COMPLETED = "seed_completed";

    /// <summary>
    /// The metadata key for the seed source description (<c>none</c> when
    /// the database was created empty).
    /// </summary>
    public const string META_SOURCE = "source";

    /// <summary>
    /// The metadata key for the version of the software which seeded the
    /// database.
    /// </summary>
    public const string META_VERSION = "version";

    /// <summary>
    /// The metadata key for the count of trees, added to metadata by
    /// <see cref="ITaxoStore.GetInfoAsync"/>.
    /// </summary>
    public const string META_TREES = "trees";

    /// <summary>
    /// The metadata key for the count of nodes, added to metadata by
    /// <see cref="ITaxoStore.GetInfoAsync"/>.
    /// </summary>
    public const string META_NODES = "nodes";

    /// <summary>
    /// The database state.
    /// </summary>
    public TaxoStoreDatabaseState State { get; init; }

    /// <summary>
    /// A message describing the state.
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// The count of trees.
    /// </summary>
    public int TreeCount { get; init; }

    /// <summary>
    /// The count of nodes.
    /// </summary>
    public int NodeCount { get; init; }

    /// <summary>
    /// True if the database is incomplete because a seeding started and did
    /// not complete (rather than because its tables are missing).
    /// </summary>
    public bool IsSeedingInterrupted { get; init; }

    /// <summary>
    /// The database metadata (seeding times, source, version, counts).
    /// </summary>
    public IReadOnlyDictionary<string, string> Metadata { get; init; } =
        new Dictionary<string, string>();

    /// <summary>
    /// True if the database is ready (<see cref="TaxoStoreDatabaseState.Ready"/>
    /// or <see cref="TaxoStoreDatabaseState.Legacy"/>).
    /// </summary>
    public bool IsReady => State is TaxoStoreDatabaseState.Ready
        or TaxoStoreDatabaseState.Legacy;

    /// <summary>
    /// Returns a string that represents this instance.
    /// </summary>
    public override string ToString() =>
        $"{State}: {TreeCount} trees, {NodeCount} nodes" +
        (Message != null ? $" ({Message})" : "");
}
