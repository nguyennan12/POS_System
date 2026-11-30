using POS.Contracts.V1.Payments;
using POS.Domain.Common;
namespace POS.Application.Abstractions.Payments;
public interface ISePayManagement
{
    Task<SePaySettingsResponse> GetSettingsAsync(CancellationToken ct);
    Task<Result<SePayTransactionPage>> GetTransactionsAsync(Guid? storeId, string? status, string? search, int page, CancellationToken ct);
    Task<Result<bool>> RetryAsync(Guid id, CancellationToken ct);
    Task<Result<bool>> RequestRecoveryAsync(DateTimeOffset? from, CancellationToken ct);
}
