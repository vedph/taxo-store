using Fusi.Api.DataServices;

namespace TaxoStore.Api.Controllers;

/// <summary>
/// The status of the TaxoStore data service, shared by its initialization
/// service, its controllers and its health check (named <c>taxostore</c>).
/// </summary>
public sealed class TaxoStoreStatus : DataServiceStatus
{
    /// <summary>
    /// The data service name.
    /// </summary>
    public const string NAME = "TaxoStore";

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxoStoreStatus"/> class.
    /// </summary>
    public TaxoStoreStatus() : base(NAME)
    {
    }
}
