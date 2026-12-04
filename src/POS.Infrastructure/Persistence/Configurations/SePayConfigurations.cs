using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using POS.Infrastructure.Payments;
namespace POS.Infrastructure.Persistence.Configurations;
public sealed class SePayBankTransactionConfiguration : IEntityTypeConfiguration<SePayBankTransaction>
{
    public void Configure(EntityTypeBuilder<SePayBankTransaction> b)
    {
        b.ToTable("sepay_bank_transactions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Mode).HasMaxLength(20);
        b.Property(x => x.DeliveryId).HasMaxLength(100);
        b.Property(x => x.BankReference).HasMaxLength(100);
        b.Property(x => x.Gateway).HasMaxLength(100);
        b.Property(x => x.AccountNo).HasMaxLength(100);
        b.Property(x => x.SubAccount).HasMaxLength(100);
        b.Property(x => x.PaymentCode).HasMaxLength(25);
        b.Property(x => x.Content).HasMaxLength(4000);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.Property(x => x.Status).HasMaxLength(30);
        b.Property(x => x.Reason).HasMaxLength(100);
        b.HasIndex(x => new { x.Mode, x.DeliveryId }).IsUnique();
        b.HasIndex(x => new { x.Mode, x.Gateway, x.AccountNo, x.BankReference }).IsUnique()
            .HasFilter("bank_reference <> ''");
        b.HasIndex(x => new { x.Status, x.RetryAt });
        b.HasIndex(x => new { x.StoreId, x.ReceivedAt });
    }
}
public sealed class SePayCheckpointConfiguration : IEntityTypeConfiguration<SePayReconciliationCheckpoint>
{
    public void Configure(EntityTypeBuilder<SePayReconciliationCheckpoint> b)
    {
        b.ToTable("sepay_reconciliation_checkpoints");
        b.HasKey(x => x.Mode);
        b.Property(x => x.Mode).HasMaxLength(20);
    }
}
