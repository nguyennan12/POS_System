using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using POS.Api.Extensions;
using POS.Api.Mappings;
using POS.Application.UseCases.AI.Orders;
using POS.Contracts.V1.AI;
using POS.Contracts.V1.Common;
using POS.Domain.Common;
namespace POS.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/ai/order-proposals")]
public sealed class AiOrderProposalsController(ISender sender) : ControllerBase
{
    [HttpGet("{id:guid}/candidates")]
    public async Task<ActionResult> Candidates(Guid id, [FromQuery] string search, CancellationToken ct) =>
        this.ToActionResult(await sender.Send(new SearchAiOrderCandidatesQuery(id, search), ct));
    [HttpPost]
    public async Task<ActionResult> Prepare(PrepareAiOrderRequest request, CancellationToken ct) =>
        Respond(await sender.Send(new PrepareAiOrderProposalCommand(request), ct));
    [HttpGet("{id:guid}")]
    public async Task<ActionResult> Get(Guid id, CancellationToken ct) =>
        Respond(await sender.Send(new GetAiOrderProposalQuery(id), ct));
    [HttpPut("{id:guid}/items/{itemId:guid}/selection")]
    public async Task<ActionResult> Select(Guid id, Guid itemId, SelectAiOrderItemRequest request, CancellationToken ct) =>
        Respond(await sender.Send(new SelectAiOrderProposalItemCommand(id, itemId, request.SelectedSkuId, request.ExpectedRevision), ct));
    [HttpPost("{id:guid}/reject")]
    public async Task<ActionResult> Reject(Guid id, AiOrderRevisionRequest request, CancellationToken ct) =>
        Respond(await sender.Send(new RejectAiOrderProposalCommand(id, request.ExpectedRevision), ct));
    // Deliberately no AI tool for this endpoint: only the authenticated UI can confirm.
    [HttpPost("{id:guid}/confirm")]
    public async Task<ActionResult> Confirm(Guid id, AiOrderRevisionRequest request, CancellationToken ct) =>
        Respond(await sender.Send(new ConfirmAiOrderProposalCommand(id, request.ExpectedRevision), ct));
    private ActionResult Respond(Result<AiOrderOutcome> result)
    {
        if (result.IsFailure)
        {
            if (result.Error.Code == "Persistence.ConcurrentModification")
                return Conflict(ApiResponse<object>.Fail(new ApiError { Code = "AI_ORDER_REVISION_CONFLICT", Message = "Có thao tác đồng thời. Tải lại đề xuất rồi thử lại." }));
            return this.ToActionResult(result);
        }
        var value = result.Value!;
        if (value.ErrorCode is not null)
            return Conflict(ApiResponse<AiOrderProposalResponse>.Fail(new ApiError
            {
                Code = value.ErrorCode, Message = value.Message!, Type = ErrorType.Invalid,
                ProposalId = value.Proposal.Id, CurrentRevision = value.Proposal.Revision, UpdatedProposal = value.Proposal
            }));
        if (value.Order is not null) return Ok(ApiResponse<POS.Contracts.V1.Orders.OrderDetailResponse>.Ok(value.Order.ToResponse()));
        return Ok(ApiResponse<AiOrderProposalResponse>.Ok(value.Proposal));
    }
}
