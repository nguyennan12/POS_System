using POS.Domain.Common;
using POS.Domain.Products;

namespace POS.Domain.AI.Orders;

public enum AiOrderProposalStatus { Pending, NeedsSelection, Committed, Rejected, Expired }
public enum AiOrderResolution { Resolved, Ambiguous, NotFound, Inactive, InsufficientStock }

public sealed class AiOrderProposal : BaseEntity
{
    private AiOrderProposal() { }
    public AiOrderProposal(Guid employeeId, Guid storeId, Guid shiftId, Guid? customerId, string? note, DateTime expiresAt)
    {
        EmployeeId = employeeId; StoreId = storeId; ShiftId = shiftId;
        CustomerId = customerId; Note = note; ExpiresAt = expiresAt;
    }
    public Guid EmployeeId { get; private set; }
    public Guid StoreId { get; private set; }
    public Guid ShiftId { get; private set; }
    public Guid? CustomerId { get; private set; }
    public string? Note { get; private set; }
    public AiOrderProposalStatus Status { get; private set; } = AiOrderProposalStatus.NeedsSelection;
    public int Revision { get; private set; } = 1;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public Guid? CommittedOrderId { get; private set; }
    public decimal PreviewSubtotal { get; private set; }
    public decimal PreviewDiscount { get; private set; }
    public decimal PreviewTax { get; private set; }
    public decimal PreviewTotal { get; private set; }
    public ICollection<AiOrderProposalItem> Items { get; private set; } = new List<AiOrderProposalItem>();
    public bool Editable => Status is AiOrderProposalStatus.Pending or AiOrderProposalStatus.NeedsSelection;
    public void Refresh(decimal subtotal, decimal discount, decimal tax, decimal total)
    {
        if (!Editable) throw new InvalidOperationException("Đề xuất không còn sửa được.");
        PreviewSubtotal = subtotal; PreviewDiscount = discount; PreviewTax = tax; PreviewTotal = total;
        Status = Items.Count > 0 && Items.All(i => i.Resolution == AiOrderResolution.Resolved)
            ? AiOrderProposalStatus.Pending : AiOrderProposalStatus.NeedsSelection;
        Revision++;
    }
    public bool Expire(DateTime now)
    {
        if (!Editable || now < ExpiresAt) return false;
        Status = AiOrderProposalStatus.Expired; Revision++; return true;
    }
    public void Reject()
    {
        if (!Editable) throw new InvalidOperationException("Đề xuất không còn sửa được.");
        Status = AiOrderProposalStatus.Rejected; Revision++;
    }
    public void Commit(Guid orderId, DateTime now)
    {
        if (Status != AiOrderProposalStatus.Pending || now >= ExpiresAt)
            throw new InvalidOperationException("Đề xuất chưa sẵn sàng hoặc đã hết hạn.");
        CommittedOrderId = orderId; ConfirmedAt = now; Status = AiOrderProposalStatus.Committed; Revision++;
    }
}

public sealed class AiOrderProposalItem : BaseEntity
{
    private AiOrderProposalItem() { }
    public AiOrderProposalItem(Guid proposalId, string query, decimal quantity)
    { ProposalId = proposalId; OriginalQuery = query; RequestedQty = quantity; }
    public Guid ProposalId { get; private set; }
    public string OriginalQuery { get; private set; } = "";
    public decimal RequestedQty { get; private set; }
    public Guid? ResolvedSkuId { get; private set; }
    public AiOrderResolution Resolution { get; private set; }
    public string? ProductNameSnapshot { get; private set; }
    public string? SkuCodeSnapshot { get; private set; }
    public decimal? UnitPriceSnapshot { get; private set; }
    public decimal? QtyOnHandSnapshot { get; private set; }
    public bool SelectedByUser { get; private set; }
    public void Resolve(Sku? sku, decimal stock, AiOrderResolution resolution, bool selected = false)
    {
        ResolvedSkuId = sku?.Id; ProductNameSnapshot = sku?.Product?.Name;
        SkuCodeSnapshot = sku?.SkuCode; UnitPriceSnapshot = sku?.SellPrice;
        QtyOnHandSnapshot = stock; Resolution = resolution; SelectedByUser |= selected;
    }
}
