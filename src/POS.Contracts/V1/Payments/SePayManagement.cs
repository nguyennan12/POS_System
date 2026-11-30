namespace POS.Contracts.V1.Payments;

public record SePaySettingsResponse(bool Enabled, bool Configured, string Mode, string BankCode,
    string AccountNo, string AccountName, string Gateway, bool ReconciliationEnabled, DateTime? ReconciledThrough);
public record SePayTransactionResponse(Guid Id, Guid? StoreId, Guid? PaymentId, string BankReference,
    string? PaymentCode, decimal Amount, bool Incoming, DateTime OccurredAt, string Status, string? Reason, int Attempts);
public record SePayTransactionPage(IReadOnlyList<SePayTransactionResponse> Items, int Page, bool HasMore);
