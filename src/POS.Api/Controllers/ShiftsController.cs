using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Api.Mappings;
using POS.Application.UseCases.Shifts.Commands.CloseShift;
using POS.Application.UseCases.Shifts.Commands.OpenShift;
using POS.Application.UseCases.Shifts.Queries.GetCurrentShift;
using POS.Application.UseCases.Shifts.Queries.GetShiftById;
using POS.Application.UseCases.Shifts.Queries.GetShifts;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Shifts;

namespace POS.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/shifts")]
public class ShiftsController(ISender mediator) : ControllerBase
{

  /// <summary>
  /// Get shifts by store and date range.
  /// </summary>
  [HttpGet]
  public async Task<ActionResult<ApiResponse<List<ShiftResponse>>>> GetList(
      [FromQuery] Guid? storeId = null,
      [FromQuery] DateTimeOffset? from = null,
      [FromQuery] DateTimeOffset? to = null,
      [FromQuery] int limit = 200,
      CancellationToken cancellationToken = default)
  {
    var result = await mediator.Send(
        new GetShiftsQuery(storeId, from, to, limit),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<List<ShiftResponse>>.Ok(result.Value!.Select(s => s.ToResponse()).ToList()));
  }

  /// Open a new shift for a store and register.
  /// </summary>
  [HttpPost("open")]
  public async Task<ActionResult<ApiResponse<ShiftResponse>>> Open(
      [FromBody] OpenShiftRequest request,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new OpenShiftCommand(request.StoreId, request.RegisterId, request.OpeningCash, request.Note),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return CreatedAtAction(nameof(GetById),
        new { id = result.Value!.Id },
        ApiResponse<ShiftResponse>.Ok(result.Value!.ToResponse()));
  }


  /// Close an open shift with actual cash count.
  /// </summary>
  [HttpPost("{id:guid}/close")]
  public async Task<ActionResult<ApiResponse<ShiftSummaryResponse>>> Close(
      Guid id,
      [FromBody] CloseShiftRequest request,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new CloseShiftCommand(id, request.ActualCash, request.Note),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<ShiftSummaryResponse>.Ok(result.Value!.ToResponse()));
  }


  /// Get a shift by ID.
  /// </summary>
  [HttpGet("{id:guid}")]
  public async Task<ActionResult<ApiResponse<ShiftResponse>>> GetById(
      Guid id,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new GetShiftByIdQuery(id),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<ShiftResponse>.Ok(result.Value!.ToResponse()));
  }


  /// Get the current open shift for a store or specific register (with live sales summary).
  /// </summary>
  [HttpGet("current")]
  public async Task<ActionResult<ApiResponse<ShiftSummaryResponse>>> GetCurrent(
      [FromQuery] Guid storeId,
      [FromQuery] Guid? registerId,
      CancellationToken cancellationToken)
  {
    var result = await mediator.Send(
        new GetCurrentShiftQuery(storeId, registerId),
        cancellationToken);

    if (result.IsFailure) return this.ToActionResult(result);
    return Ok(ApiResponse<ShiftSummaryResponse>.Ok(result.Value!.ToResponse()));
  }
}
