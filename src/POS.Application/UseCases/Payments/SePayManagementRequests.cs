using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Messaging;
using POS.Application.Abstractions.Payments;
using POS.Contracts.V1.Payments;
using POS.Domain.Common;
namespace POS.Application.UseCases.Payments;

public record GetSePaySettingsQuery : IQuery<SePaySettingsResponse>, IRequirePermission
{
    public string RequiredPermission => "payments:read";
}
public sealed class GetSePaySettingsQueryHandler(ISePayManagement management) : IQueryHandler<GetSePaySettingsQuery, SePaySettingsResponse>
{
    public async Task<Result<SePaySettingsResponse>> Handle(GetSePaySettingsQuery query, CancellationToken ct) => await management.GetSettingsAsync(ct);
}
public record GetSePayTransactionsQuery(Guid? StoreId, string? Status, string? Search, int Page = 1) : IQuery<SePayTransactionPage>, IRequirePermission
{
    public string RequiredPermission => "payments:read";
}
public sealed class GetSePayTransactionsQueryHandler(ISePayManagement management) : IQueryHandler<GetSePayTransactionsQuery, SePayTransactionPage>
{
    public Task<Result<SePayTransactionPage>> Handle(GetSePayTransactionsQuery q, CancellationToken ct) => management.GetTransactionsAsync(q.StoreId, q.Status, q.Search, q.Page, ct);
}
public record RetrySePayTransactionCommand(Guid Id) : ICommand<bool>, IRequirePermission
{
    public string RequiredPermission => "payments:create_own";
}
public sealed class RetrySePayTransactionCommandHandler(ISePayManagement management) : ICommandHandler<RetrySePayTransactionCommand, bool>
{
    public Task<Result<bool>> Handle(RetrySePayTransactionCommand q, CancellationToken ct) => management.RetryAsync(q.Id, ct);
}

public record RequestSePayRecoveryCommand(DateTimeOffset? From) : ICommand<bool>, IRequirePermission
{
    public string RequiredPermission => "config:manage_global";
}
public sealed class RequestSePayRecoveryCommandHandler(ISePayManagement management) : ICommandHandler<RequestSePayRecoveryCommand, bool>
{
    public Task<Result<bool>> Handle(RequestSePayRecoveryCommand q, CancellationToken ct) => management.RequestRecoveryAsync(q.From, ct);
}
