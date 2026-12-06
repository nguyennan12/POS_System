using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using POS.Domain.AI.Orders;
using POS.Domain.Orders;
namespace POS.Infrastructure.Persistence.Configurations;
public sealed class AiOrderProposalConfiguration : IEntityTypeConfiguration<AiOrderProposal>
{
    public void Configure(EntityTypeBuilder<AiOrderProposal> b)
    {
        b.ToTable("ai_order_proposals"); b.HasKey(p => p.Id); b.Ignore(p => p.Editable);
        b.Property(p => p.Revision).IsConcurrencyToken();
        b.Property(p => p.Note).HasMaxLength(500);
        b.Property(p => p.Status).HasConversion<string>().HasMaxLength(30);
        b.Property(p => p.PreviewSubtotal).HasPrecision(18, 2);
        b.Property(p => p.PreviewDiscount).HasPrecision(18, 2);
        b.Property(p => p.PreviewTax).HasPrecision(18, 2);
        b.Property(p => p.PreviewTotal).HasPrecision(18, 2);
        b.HasIndex(p => new { p.EmployeeId, p.Status, p.CreatedAt });
        b.HasIndex(p => new { p.StoreId, p.Status, p.ExpiresAt });
        b.HasIndex(p => p.CommittedOrderId).IsUnique().HasFilter("committed_order_id IS NOT NULL");
        b.HasOne<Order>().WithMany().HasForeignKey(p => p.CommittedOrderId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(p => p.Items).WithOne().HasForeignKey(i => i.ProposalId).OnDelete(DeleteBehavior.Cascade);
    }
}
public sealed class AiOrderProposalItemConfiguration : IEntityTypeConfiguration<AiOrderProposalItem>
{
    public void Configure(EntityTypeBuilder<AiOrderProposalItem> b)
    {
        b.ToTable("ai_order_proposal_items"); b.HasKey(i => i.Id);
        b.Property(i => i.OriginalQuery).HasMaxLength(100);
        b.Property(i => i.ProductNameSnapshot).HasMaxLength(500);
        b.Property(i => i.SkuCodeSnapshot).HasMaxLength(100);
        b.Property(i => i.Resolution).HasConversion<string>().HasMaxLength(30);
        b.Property(i => i.RequestedQty).HasPrecision(18, 3);
        b.Property(i => i.UnitPriceSnapshot).HasPrecision(18, 2);
        b.Property(i => i.QtyOnHandSnapshot).HasPrecision(18, 3);
        b.HasIndex(i => new { i.ProposalId, i.ResolvedSkuId });
    }
}
