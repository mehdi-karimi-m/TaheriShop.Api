using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain;
using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Customers;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Persistence.EF.Finance;

public static class FinanceMapping
{
    public static void Configure(ModelBuilder builder)
    {
        var d = builder.Entity<FinancialDocument>();
        d.ToTable("FinancialDocuments"); d.Ignore(x => x.DomainEvents);
        d.HasIndex(x => x.OperationId).IsUnique(); d.HasIndex(x => new { x.CustomerId, x.Id });
        d.HasIndex(x => x.ReversesDocumentId).IsUnique().HasFilter("[ReversesDocumentId] IS NOT NULL");
        d.HasIndex(x => x.ReplacesDocumentId).IsUnique().HasFilter("[ReplacesDocumentId] IS NOT NULL");
        d.HasIndex(x => new { x.AccountId, x.TransactionId }).IsUnique();
        d.Property(x => x.RequestHash).HasMaxLength(64); d.Property(x => x.Reason).HasMaxLength(1000); d.Property(x => x.SignedAmount).HasPrecision(28, 8);
        d.HasOne<CustomerRecord>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<AccountTransaction>().WithMany().HasForeignKey(x => new { x.AccountId, x.TransactionId }).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.ReversesDocumentId).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.ReplacesDocumentId).OnDelete(DeleteBehavior.Restrict);
        var a = builder.Entity<PaymentAllocation>();
        a.Property(x => x.Amount).HasPrecision(28, 8);
        a.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.PaymentDocumentId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.InvoiceDocumentId).OnDelete(DeleteBehavior.Restrict);
        var r = builder.Entity<AllocationRelease>(); r.HasKey(x => x.AllocationId);
        r.HasOne<PaymentAllocation>().WithOne().HasForeignKey<AllocationRelease>(x => x.AllocationId).OnDelete(DeleteBehavior.Restrict);
        r.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.ReversalDocumentId).OnDelete(DeleteBehavior.Restrict);
    }
}
