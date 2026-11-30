namespace POS.Infrastructure.Payments;

// Durable receipt, independent of order/payment state. No signatures, secrets or raw bodies.
public sealed class SePayBankTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Mode { get; set; } = "";
    public string DeliveryId { get; set; } = "";
    public string BankReference { get; set; } = "";
    public string Gateway { get; set; } = "";
    public string AccountNo { get; set; } = "";
    public string? SubAccount { get; set; }
    public string Content { get; set; } = "";
    public string? PaymentCode { get; set; }
    public decimal Amount { get; set; }
    public bool Incoming { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;
    public DateTime RetryAt { get; set; } = DateTime.UtcNow;
    public int Attempts { get; set; }
    public string Status { get; set; } = "Received";
    public string? Reason { get; set; }
    public Guid? StoreId { get; set; }
    public Guid? PaymentId { get; set; }
}

public sealed class SePayReconciliationCheckpoint
{
    public string Mode { get; set; } = "";
    public DateTime Through { get; set; }
    public DateTime? RequestedFrom { get; set; }
    public Guid? RecoveryRequestId { get; set; }
}
