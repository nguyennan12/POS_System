using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Application.UseCases.Payments;
using POS.Contracts.V1.Common;
namespace POS.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/payments/sepay")]
public sealed class SePayController(ISender sender) : ControllerBase
{
    [HttpPost("reconcile")]
    public async Task<IActionResult> Reconcile([FromQuery] DateTimeOffset? from, CancellationToken ct)
    {
        var result = await sender.Send(new RequestSePayRecoveryCommand(from), ct);
        return result.IsFailure ? this.ToActionResult(result) : Ok(ApiResponse<bool>.Ok(result.Value));
    }
    [HttpGet("settings")]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        var result = await sender.Send(new GetSePaySettingsQuery(), ct);
        return result.IsFailure ? this.ToActionResult(result) : Ok(ApiResponse<POS.Contracts.V1.Payments.SePaySettingsResponse>.Ok(result.Value!));
    }
    [HttpGet("transactions")]
    public async Task<IActionResult> Transactions(Guid? storeId, string? status, string? search, int page = 1, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetSePayTransactionsQuery(storeId, status, search, page), ct);
        return result.IsFailure ? this.ToActionResult(result) : Ok(ApiResponse<POS.Contracts.V1.Payments.SePayTransactionPage>.Ok(result.Value!));
    }
    [HttpPost("transactions/{id:guid}/retry")]
    public async Task<IActionResult> Retry(Guid id, CancellationToken ct)
    {
        var result = await sender.Send(new RetrySePayTransactionCommand(id), ct);
        return result.IsFailure ? this.ToActionResult(result) : Ok(ApiResponse<bool>.Ok(result.Value));
    }
}
