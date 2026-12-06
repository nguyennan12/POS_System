using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.UseCases.Orders.DTOs;
using POS.Contracts.V1.AI;
using POS.Domain.Common;

namespace POS.Application.UseCases.AI.Orders;

public sealed record AiOrderOutcome(AiOrderProposalResponse Proposal, OrderDetailDto? Order = null,
    string? ErrorCode = null, string? Message = null);
public sealed record PrepareAiOrderProposalCommand(PrepareAiOrderRequest Request) : ICommand<AiOrderOutcome>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed record GetAiOrderProposalQuery(Guid Id) : IQuery<AiOrderOutcome>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed record SearchAiOrderCandidatesQuery(Guid Id, string Search) : IQuery<IReadOnlyList<AiOrderCandidate>>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed record SelectAiOrderProposalItemCommand(Guid Id, Guid ItemId, Guid SkuId, int ExpectedRevision) : ICommand<AiOrderOutcome>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed record RejectAiOrderProposalCommand(Guid Id, int ExpectedRevision) : ICommand<AiOrderOutcome>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }
public sealed record ConfirmAiOrderProposalCommand(Guid Id, int ExpectedRevision) : ICommand<AiOrderOutcome>, IRequirePermission
{ public string RequiredPermission => "orders:create_own"; }

public sealed class AiOrderCommandHandlers(AiOrderProposalService service) :
    ICommandHandler<PrepareAiOrderProposalCommand, AiOrderOutcome>, IQueryHandler<GetAiOrderProposalQuery, AiOrderOutcome>,
    ICommandHandler<SelectAiOrderProposalItemCommand, AiOrderOutcome>, ICommandHandler<RejectAiOrderProposalCommand, AiOrderOutcome>,
    ICommandHandler<ConfirmAiOrderProposalCommand, AiOrderOutcome>, IQueryHandler<SearchAiOrderCandidatesQuery, IReadOnlyList<AiOrderCandidate>>
{
    public Task<Result<AiOrderOutcome>> Handle(PrepareAiOrderProposalCommand r, CancellationToken ct) => service.PrepareAsync(r.Request, ct);
    public Task<Result<AiOrderOutcome>> Handle(GetAiOrderProposalQuery r, CancellationToken ct) => service.ExecuteAsync(r.Id, null, "get", null, null, ct);
    public Task<Result<AiOrderOutcome>> Handle(SelectAiOrderProposalItemCommand r, CancellationToken ct) => service.ExecuteAsync(r.Id, r.ExpectedRevision, "select", r.ItemId, r.SkuId, ct);
    public Task<Result<AiOrderOutcome>> Handle(RejectAiOrderProposalCommand r, CancellationToken ct) => service.ExecuteAsync(r.Id, r.ExpectedRevision, "reject", null, null, ct);
    public Task<Result<AiOrderOutcome>> Handle(ConfirmAiOrderProposalCommand r, CancellationToken ct) => service.ExecuteAsync(r.Id, r.ExpectedRevision, "confirm", null, null, ct);
    public Task<Result<IReadOnlyList<AiOrderCandidate>>> Handle(SearchAiOrderCandidatesQuery r, CancellationToken ct) => service.SearchAsync(r.Id, r.Search, ct);
}
