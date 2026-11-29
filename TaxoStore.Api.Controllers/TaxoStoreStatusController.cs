using Fusi.Api.DataServices;
using Fusi.Api.DataServices.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;

namespace TaxoStore.Api.Controllers;

/// <summary>
/// TaxoStore data status. Unlike the other TaxoStore endpoints, this does
/// not require authentication, and it is available also while the data are
/// not ready.
/// </summary>
/// <param name="status">The TaxoStore data status.</param>
[ApiController]
[Route("api/taxostore")]
public sealed class TaxoStoreStatusController(TaxoStoreStatus status)
    : ControllerBase
{
    private readonly TaxoStoreStatus _status = status
        ?? throw new ArgumentNullException(nameof(status));

    /// <summary>
    /// Gets the status of the TaxoStore data.
    /// </summary>
    /// <returns>Status.</returns>
    [HttpGet("status")]
    [AllowWhenDataNotReady]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<DataServiceStatusModel> GetStatus() =>
        Ok(_status.GetSnapshot());
}
