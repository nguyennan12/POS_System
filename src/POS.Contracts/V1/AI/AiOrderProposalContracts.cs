namespace POS.Contracts.V1.AI;
public sealed record AiOrderInput(string Query, decimal Quantity);
public sealed record PrepareAiOrderRequest(IReadOnlyList<AiOrderInput> Items, Guid? CustomerId = null, string? Note = null);
public sealed record AiOrderRevisionRequest(int ExpectedRevision);
public sealed record SelectAiOrderItemRequest(Guid SelectedSkuId, int ExpectedRevision);
public sealed record AiOrderCandidate(Guid SkuId, string Name, string SkuCode, string Barcode, decimal Price);
public sealed record AiOrderProposalItemResponse(Guid Id, string Query, decimal Quantity, Guid? SkuId,
    string? Name, string? SkuCode, string Resolution, decimal? Price, decimal? Stock,
    IReadOnlyList<AiOrderCandidate> Candidates, string? Location = null);
public sealed record AiOrderProposalResponse(Guid Id, string Status, int Revision, DateTime ExpiresAt,
    IReadOnlyList<AiOrderProposalItemResponse> Items, decimal Subtotal, decimal Discount, decimal Tax, decimal Total,
    Guid? CommittedOrderId, bool RequiresConfirmation = true);
