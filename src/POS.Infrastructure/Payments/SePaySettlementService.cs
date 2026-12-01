using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using POS.Application.Abstractions.Notifications;
using POS.Application.UseCases.Payments.DTOs;
using POS.Domain.Auditing;
using POS.Domain.Employees.Enums;
using POS.Domain.Orders.Enums;
using POS.Domain.Orders.Events;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Payments;

public sealed class SePaySettlementService(AppDbContext db, IPublisher events,
    IRealtimeEventPublisher realtime, IOptions<SePayOptions> options, TimeProvider clock)
{
    private Guid? processingId;
    private int attempts;
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        try { return await ProcessCoreAsync(ct); }
        catch (Exception e) when (!ct.IsCancellationRequested && processingId.HasValue)
        {
            db.ChangeTracker.Clear();
            var next = clock.GetUtcNow().UtcDateTime.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(attempts + 1, 8))));
            var state = attempts >= 7 ? "RequiresReconciliation" : "Retry";
            await db.Set<SePayBankTransaction>().Where(x => x.Id == processingId && (x.Status == "Received" || x.Status == "Retry"))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.Status, state).SetProperty(x => x.Reason, e.GetType().Name)
                    .SetProperty(x => x.Attempts, x => x.Attempts + 1).SetProperty(x => x.RetryAt, next), ct);
            return true;
        }
    }

    private async Task<bool> ProcessCoreAsync(CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        // SKIP LOCKED permits several API instances without an in-memory/distributed mutex.
        var receipt = await db.Set<SePayBankTransaction>().FromSqlInterpolated($"""
            SELECT * FROM sepay_bank_transactions
            WHERE status IN ('Received', 'Retry') AND retry_at <= {now} AND mode = {options.Value.Mode}
            ORDER BY received_at LIMIT 1 FOR UPDATE SKIP LOCKED
            """).FirstOrDefaultAsync(ct);
        if (receipt is null) return false;
        processingId = receipt.Id;
        attempts = receipt.Attempts;
        PaymentRealtimeDto? notification = null;
        var payment = string.IsNullOrWhiteSpace(receipt.PaymentCode) ? null : await db.Payments.Include(x => x.Order).ThenInclude(x => x.Payments)
            .FirstOrDefaultAsync(x => x.Method == PaymentMethod.BankTransfer && x.MerchantReference == receipt.PaymentCode, ct);
        var session = payment is null ? null : QrSessionDto.Read(payment);
        var reason = !receipt.Incoming ? "Outgoing" : payment is null ? "UnknownPaymentCode" : null;
        if (payment is not null)
        {
            receipt.StoreId = payment.Order.StoreId;
            receipt.PaymentId = payment.Id;
            var shift = await db.Shifts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == payment.Order.ShiftId, ct);
            reason ??= string.IsNullOrEmpty(receipt.BankReference) ? "MissingBankReference"
                : session is null || session.Mode != receipt.Mode ? "SessionModeMismatch"
                : (session.WebhookAccountNo ?? session.AccountNo) != receipt.AccountNo || (!string.IsNullOrWhiteSpace(session.Gateway) && session.Gateway != receipt.Gateway)
                    || (!string.IsNullOrWhiteSpace(session.SubAccount) && session.SubAccount != receipt.SubAccount) ? "BeneficiaryMismatch"
                : !string.IsNullOrEmpty(session.TransferContent) && !receipt.Content.Contains(session.TransferContent, StringComparison.OrdinalIgnoreCase) ? "MemoMismatch"
                : receipt.Amount != payment.Amount ? "AmountMismatch"
                : payment.Status != PaymentStatus.Pending ? "PaymentAlreadyFinal"
                : payment.Order.Status != OrderStatus.Confirmed ? "OrderNotConfirmed"
                : session.ExpiresAt.UtcDateTime <= now || receipt.OccurredAt >= session.ExpiresAt.UtcDateTime ? "Expired"
                : shift?.Status != ShiftStatus.Open ? "ShiftClosed"
                : payment.Order.GetPaymentTotals().TotalApplied + payment.Amount != payment.Order.GrandTotal ? "SettlementMismatch" : null;
            if (reason is null)
            {
                // Protect inventory when customers pay after another terminal consumed stock.
                await db.Entry(payment.Order).Collection(x => x.Items).LoadAsync(ct);
                foreach (var item in payment.Order.Items)
                {
                    var stock = await db.StockEntries.FirstOrDefaultAsync(x => x.StoreId == payment.Order.StoreId && x.SkuId == item.SkuId, ct);
                    if (stock is null || stock.QtyOnHand < item.Qty) { reason = "InsufficientStock"; break; }
                }
            }
            if (reason is null)
            {
                var reference = receipt.Id.ToString("N");
                var completed = payment.CompleteQr(reference, true, receipt.OccurredAt);
                if (completed.IsFailure) throw new InvalidOperationException("Invalid bank payment transition.");
                payment.Order.AggregatePaymentStatus();
                await events.Publish(new OrderPaidDomainEvent(payment.OrderId), ct);
                notification = new(payment.Order.StoreId, PaymentStatusDto.From(payment));
            }
            await db.AuditLogs.AddAsync(AuditLog.SystemPayment(payment.Id, payment.Order.StoreId,
                reason is null ? "SePayPaymentSuccess" : "SePayRequiresReconciliation"), ct);
        }
        receipt.Status = reason is null ? "Processed" : "RequiresReconciliation";
        receipt.Reason = reason;
        receipt.Attempts++;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        if (notification is not null)
        {
            try { await realtime.PublishPaymentAsync(notification, ct); }
            catch (Exception) when (!ct.IsCancellationRequested) { /* Snapshot/poll recovers a missed event after commit. */ }
        }
        return true;
    }
}
