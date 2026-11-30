using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using POS.Application.Abstractions.Auth;
using POS.Application.Abstractions.Payments;
using POS.Application.Abstractions.Persistence;
using POS.Application.UseCases.Payments.Errors;
using POS.Contracts.V1.Payments;
using POS.Domain.Auditing;
using POS.Domain.Common;
using POS.Domain.Employees;
using POS.Domain.Rbac.Constants;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Payments;

public sealed class SePayManagement(AppDbContext db, IOptions<SePayOptions> options,
    ICurrentUser currentUser, IEmployeeRepository employees, IStoreAccessPolicy access) : ISePayManagement
{
    public async Task<SePaySettingsResponse> GetSettingsAsync(CancellationToken ct)
    {
        var o = options.Value;
        var checkpoint = await db.Set<SePayReconciliationCheckpoint>().AsNoTracking().FirstOrDefaultAsync(x => x.Mode == o.Mode, ct);
        return new(o.Enabled, o.IsConfigured, o.Mode, o.BankCode, o.AccountNo, o.AccountName,
            o.ExpectedGateway, o.ReconciliationEnabled, checkpoint?.Through);
    }

    private async Task<Employee?> ManagerAsync(CancellationToken ct)
    {
        if (currentUser.EmployeeId is not { } id) return null;
        var employee = await employees.GetByIdAsync(id, ct);
        return employee is { IsActive: true } && !employee.IsLocked(DateTime.UtcNow)
            && (employee.IsChainOwner || (employee.Role is { IsSystemRole: true, StoreId: null } role
                && role.Name is RoleNames.Owner or RoleNames.StoreManager)) ? employee : null;
    }

    public async Task<Result<SePayTransactionPage>> GetTransactionsAsync(Guid? storeId, string? status, string? search, int page, CancellationToken ct)
    {
        var employee = await ManagerAsync(ct);
        if (employee is null) return PaymentErrors.InvalidStore;
        if (storeId.HasValue && !access.CanAccessStore(storeId)) return PaymentErrors.InvalidStore;
        var rows = db.Set<SePayBankTransaction>().AsNoTracking().Where(x => x.Mode == options.Value.Mode);
        if (!employee.IsChainOwner) rows = rows.Where(x => x.StoreId == employee.StoreId && x.StoreId != null);
        if (storeId.HasValue) rows = rows.Where(x => x.StoreId == storeId);
        if (!string.IsNullOrEmpty(status)) rows = rows.Where(x => x.Status == status);
        if (!string.IsNullOrEmpty(search)) rows = rows.Where(x => x.BankReference.Contains(search) || (x.PaymentCode != null && x.PaymentCode.Contains(search)));
        page = Math.Clamp(page, 1, 10000);
        var result = await rows.OrderByDescending(x => x.ReceivedAt).ThenBy(x => x.Id).Skip((page - 1) * 50).Take(51)
            .Select(x => new SePayTransactionResponse(x.Id, x.StoreId, x.PaymentId, x.BankReference, x.PaymentCode,
                x.Amount, x.Incoming, x.OccurredAt, x.Status, x.Reason, x.Attempts)).ToListAsync(ct);
        return new SePayTransactionPage(result.Take(50).ToList(), page, result.Count > 50);
    }

    public async Task<Result<bool>> RetryAsync(Guid id, CancellationToken ct)
    {
        var employee = await ManagerAsync(ct);
        if (employee is null) return PaymentErrors.InvalidStore;
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var row = await db.Set<SePayBankTransaction>().FirstOrDefaultAsync(x => x.Id == id && x.Mode == options.Value.Mode, ct);
        if (row is null) return PaymentErrors.PaymentNotFound;
        if (!employee.IsChainOwner && (!row.StoreId.HasValue || !access.CanAccessStore(row.StoreId))) return PaymentErrors.InvalidStore;
        if (row.Status == "Processed") return true;
        row.Status = "Received";
        row.RetryAt = DateTime.UtcNow;
        row.Reason = null;
        if (row.PaymentId is { } paymentId && row.StoreId is { } storeId)
            db.AuditLogs.Add(AuditLog.PaymentOperation(paymentId, storeId, employee.Id, "SePayRetryRequested"));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<Result<bool>> RequestRecoveryAsync(DateTimeOffset? from, CancellationToken ct)
    {
        var owner = await access.GetAuthenticatedOwnerAsync(ct);
        if (owner.IsFailure) return owner.Error;
        if (!options.Value.IsConfigured || !options.Value.ReconciliationEnabled || string.IsNullOrWhiteSpace(options.Value.ApiToken))
            return PaymentErrors.GatewayUnavailable;
        var requested = from?.UtcDateTime ?? DateTime.UtcNow.AddDays(-options.Value.RecoveryLookbackDays);
        if (requested > DateTime.UtcNow || requested < DateTime.UtcNow.AddDays(-365)) return PaymentErrors.InvalidAmount;
        var row = await db.Set<SePayReconciliationCheckpoint>().FindAsync([options.Value.Mode], ct);
        if (row is null)
        {
            row = new SePayReconciliationCheckpoint { Mode = options.Value.Mode, Through = requested };
            db.Add(row);
        }
        row.RequestedFrom = row.RequestedFrom.HasValue && row.RequestedFrom.Value < requested ? row.RequestedFrom : requested;
        row.RecoveryRequestId = Guid.NewGuid();
        db.AuditLogs.Add(AuditLog.PaymentOperation(row.RecoveryRequestId.Value, owner.Value!.StoreId,
            owner.Value.Id, "SePayRecoveryRequested"));
        await db.SaveChangesAsync(ct);
        return true;
    }
}
