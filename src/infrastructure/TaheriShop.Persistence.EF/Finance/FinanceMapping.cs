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
        var plan = builder.Entity<InstallmentPlan>();
        plan.Property(x => x.Principal).HasPrecision(28, 8);
        plan.Property(x => x.Period).HasMaxLength(20); plan.Property(x => x.Reason).HasMaxLength(1000);
        plan.HasOne<CustomerRecord>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.InvoiceId).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        plan.HasMany(x => x.Dues).WithOne().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        var due = builder.Entity<InstallmentDue>(); due.Property(x => x.Amount).HasPrecision(28, 8);
        due.HasIndex(x => new { x.PlanId, x.Number }).IsUnique();
        var cancel = builder.Entity<InstallmentPlanCancellation>(); cancel.HasKey(x => x.PlanId);
        cancel.Property(x => x.Reason).HasMaxLength(1000);
        cancel.HasOne<InstallmentPlan>().WithOne().HasForeignKey<InstallmentPlanCancellation>(x => x.PlanId).OnDelete(DeleteBehavior.Restrict);
        cancel.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
        var payment = builder.Entity<InstallmentPaymentAllocation>(); payment.Property(x => x.Amount).HasPrecision(28, 8);
        payment.HasOne<InstallmentDue>().WithMany().HasForeignKey(x => x.DueId).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<FinancialDocument>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
    }
}
