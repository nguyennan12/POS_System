using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Npgsql;
using POS.Application.Abstractions.Payments;
using POS.Application.UseCases.Payments.DTOs;
using POS.Application.UseCases.Payments.Errors;
using POS.Domain.Common;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Payments;

public sealed class SePayInbox(AppDbContext db, SePayAdapter adapter, IOptions<SePayOptions> options,
    ILogger<SePayInbox>? logger = null) : ISePayInbox
{
    public async Task<Result<WebhookAckDto>> ReceiveAsync(WebhookEnvelopeDto envelope, CancellationToken ct)
    {
        var result = adapter.VerifyWebhook(envelope);
        if (result.IsFailure) return PaymentErrors.InvalidWebhook;
        var p = envelope.SePay!;
        var m = result.Value!;
        if (p.Content?.Length > 4000 || p.AccountNumber.Length > 100 || p.Gateway.Length > 100
            || p.ReferenceCode?.Length > 100 || p.SubAccount?.Length > 100) return PaymentErrors.InvalidWebhook;
        // Dashboard connectivity probes use a mock zero ID. Only acknowledge
        // after full signature/payload verification, and never queue settlement.
        if (p.Id == 0)
        {
            logger?.LogInformation("SePay webhook test probe accepted; no transaction persisted");
            return new WebhookAckDto();
        }
        await StoreAsync(new SePayBankTransaction {
            Mode = options.Value.Mode, DeliveryId = "webhook:" + p.Id,
            BankReference = p.ReferenceCode ?? "", Gateway = p.Gateway, AccountNo = p.AccountNumber,
            SubAccount = p.SubAccount, Content = p.Content ?? "", PaymentCode = m.MerchantReference,
            Amount = m.Amount, Incoming = m.Success, OccurredAt = m.OccurredAt.UtcDateTime
        }, ct);
        return new WebhookAckDto();
    }

    public async Task StoreAsync(SePayBankTransaction transaction, CancellationToken ct)
    {
        // Unique provider delivery and canonical bank reference guard webhook/API races.
        db.Set<SePayBankTransaction>().Add(transaction);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(transaction).State = EntityState.Detached;
            var existing = await db.Set<SePayBankTransaction>().AsNoTracking().FirstOrDefaultAsync(x =>
                x.Mode == transaction.Mode && (x.DeliveryId == transaction.DeliveryId ||
                    (transaction.BankReference != "" && x.BankReference == transaction.BankReference
                     && x.Gateway == transaction.Gateway && x.AccountNo == transaction.AccountNo)), ct);
            if (existing is null || existing.Amount != transaction.Amount || existing.Incoming != transaction.Incoming
                || existing.AccountNo != transaction.AccountNo || existing.Gateway != transaction.Gateway
                || existing.PaymentCode != transaction.PaymentCode)
                throw new InvalidOperationException("Conflicting SePay duplicate delivery.");
        }
    }
}
