using TaheriShop.Domain.Finance;
using TaheriShop.Persistence.EF.Finance;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain;
using TaheriShop.Domain.Catalog;
using TaheriShop.Persistence.EF.Catalog;
using TaheriShop.Persistence.EF.Customers;

namespace TaheriShop.Persistence.EF.Identity;

public sealed class IdentityDataContext(DbContextOptions<IdentityDataContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<AuthenticationChallenge> AuthenticationChallenges => Set<AuthenticationChallenge>();
    public DbSet<CaptchaChallenge> CaptchaChallenges => Set<CaptchaChallenge>();
    public DbSet<UserPermissionOverride> PermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();
    public DbSet<SecurityAuditEntry> SecurityAudit => Set<SecurityAuditEntry>();
    public DbSet<CustomerRecord> Customers => Set<CustomerRecord>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountTransaction> AccountTransactions => Set<AccountTransaction>();

    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductCategory> ProductCategories => Set<ProductCategory>();
    public DbSet<ProductCategoryLink> ProductCategoryLinks => Set<ProductCategoryLink>();
    public DbSet<CatalogImage> CatalogImages => Set<CatalogImage>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductVideo> ProductVideos => Set<ProductVideo>();
    public DbSet<CatalogPricingSettings> CatalogPricingSettings => Set<CatalogPricingSettings>();
    public DbSet<CustomerPriceOverride> CustomerPriceOverrides => Set<CustomerPriceOverride>();

    public DbSet<InstallmentPlan> InstallmentPlans => Set<InstallmentPlan>();
    public DbSet<InstallmentPlanCancellation> InstallmentPlanCancellations => Set<InstallmentPlanCancellation>();
    public DbSet<InstallmentDue> InstallmentDues => Set<InstallmentDue>();
    public DbSet<InstallmentPaymentAllocation> InstallmentPaymentAllocations => Set<InstallmentPaymentAllocation>();
    public DbSet<ReceivingCard> ReceivingCards => Set<ReceivingCard>();
    public DbSet<CardTransferReceipt> CardTransferReceipts => Set<CardTransferReceipt>();
    public DbSet<ReceiptEvidence> ReceiptEvidence => Set<ReceiptEvidence>();
    public DbSet<OnlinePayment> OnlinePayments => Set<OnlinePayment>();
    public DbSet<FinancialDocument> FinancialDocuments => Set<FinancialDocument>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<AllocationRelease> AllocationReleases => Set<AllocationRelease>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        CustomerMapping.Configure(builder);
        CatalogMapping.Configure(builder);
        FinanceMapping.Configure(builder);
        var card = builder.Entity<ReceivingCard>();
        card.HasKey(c => c.Id);
        card.Property(c => c.Number).HasMaxLength(16); card.HasIndex(c => c.Number).IsUnique();
        card.Property(c => c.Holder).HasMaxLength(200); card.Property(c => c.Bank).HasMaxLength(100);
        card.Property(c => c.Version).IsConcurrencyToken();
        var receipt = builder.Entity<CardTransferReceipt>();
        receipt.HasKey(p => p.Id);
        receipt.Property(p => p.Amount).HasPrecision(28, 8);
        receipt.Property(p => p.DestinationNumber).HasMaxLength(16);
        receipt.Property(p => p.DestinationHolder).HasMaxLength(200); receipt.Property(p => p.DestinationBank).HasMaxLength(100);
        receipt.Property(p => p.Target).HasMaxLength(20); receipt.Property(p => p.Status).HasMaxLength(20);
        receipt.Property(p => p.Reference).HasMaxLength(100); receipt.Property(p => p.TransferKey).HasMaxLength(160);
        receipt.Property(p => p.ImageHash).HasMaxLength(64); receipt.Property(p => p.Notes).HasMaxLength(1000);
        receipt.Property(p => p.ReviewReason).HasMaxLength(1000); receipt.Property(p => p.Version).IsConcurrencyToken();
        receipt.Property(p => p.ConfirmedTransferKey).HasMaxLength(160); receipt.Property(p => p.ConfirmedImageHash).HasMaxLength(64);
        receipt.HasIndex(p => p.ConfirmedTransferKey).IsUnique().HasFilter("[ConfirmedTransferKey] IS NOT NULL");
        receipt.HasIndex(p => p.ConfirmedImageHash).IsUnique().HasFilter("[ConfirmedImageHash] IS NOT NULL");
        receipt.HasIndex(p => new { p.Status, p.SubmittedAtUtc });
        receipt.HasOne<CustomerRecord>().WithMany().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<ReceivingCard>().WithMany().HasForeignKey(p => p.CardId).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<FinancialDocument>().WithMany().HasForeignKey(p => p.DocumentId).OnDelete(DeleteBehavior.Restrict);
        var evidence = builder.Entity<ReceiptEvidence>();
        evidence.HasKey(e => e.ReceiptId); evidence.Property(e => e.ContentType).HasMaxLength(30);
        evidence.HasOne<CardTransferReceipt>().WithOne().HasForeignKey<ReceiptEvidence>(e => e.ReceiptId).OnDelete(DeleteBehavior.Restrict);
        var online = builder.Entity<OnlinePayment>();
        online.HasKey(p => p.Id);
        online.Property(p => p.Target).HasMaxLength(20);
        online.Property(p => p.Status).HasMaxLength(30);
        online.Property(p => p.Code).HasMaxLength(100);
        online.Property(p => p.LastError).HasMaxLength(100);
        online.Property(p => p.Version).IsConcurrencyToken();
        online.HasIndex(p => p.ActiveCustomerId).IsUnique().HasFilter("[ActiveCustomerId] IS NOT NULL");
        online.HasIndex(p => p.Code).IsUnique().HasFilter("[Code] IS NOT NULL");
        online.HasIndex(p => p.Reference).IsUnique().HasFilter("[Reference] IS NOT NULL");
        online.HasOne<CustomerRecord>().WithMany().HasForeignKey(p => p.CustomerId).OnDelete(DeleteBehavior.Restrict);
        online.HasOne<FinancialDocument>().WithMany().HasForeignKey(p => p.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<IdentityUserLogin<Guid>>().Property(login => login.LoginProvider).HasMaxLength(128);
        builder.Entity<IdentityUserLogin<Guid>>().Property(login => login.ProviderKey).HasMaxLength(128);
        builder.Entity<IdentityUserToken<Guid>>().Property(token => token.LoginProvider).HasMaxLength(128);
        builder.Entity<IdentityUserToken<Guid>>().Property(token => token.Name).HasMaxLength(128);
        builder.Entity<ApplicationUser>().Property(user => user.FirstName).IsRequired();
        builder.Entity<ApplicationUser>().Property(user => user.LastName).IsRequired();
        builder.Entity<ApplicationUser>().Property(user => user.PhoneNumber).HasMaxLength(32).IsRequired();
        builder.Entity<ApplicationUser>().HasIndex(user => user.PhoneNumber).IsUnique();
        builder.Entity<UserPermissionOverride>().HasKey(entry => new { entry.UserId, entry.Permission });
        builder.Entity<UserPermissionOverride>().Property(entry => entry.Permission).HasMaxLength(128);
        builder.Entity<UserPermissionOverride>().HasOne<ApplicationUser>().WithMany().HasForeignKey(entry => entry.UserId);
        builder.Entity<AuthenticationChallenge>().HasOne<ApplicationUser>().WithMany().HasForeignKey(entry => entry.UserId);
        builder.Entity<AuthenticationChallenge>().HasIndex(entry => new { entry.UserId, entry.CreatedAtUtc });
        builder.Entity<SecurityAuditEntry>().HasIndex(entry => entry.CreatedAtUtc);
        builder.Entity<SecuritySettings>().HasData(new SecuritySettings { Id = 1 });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ProtectFinancialHistory();
        var created = NewAccounts();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        foreach (var account in created) account.ResolveGeneratedIdentityEvents();
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ProtectFinancialHistory();
        var created = NewAccounts();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        foreach (var account in created) account.ResolveGeneratedIdentityEvents();
        return result;
    }

    private Account[] NewAccounts() => ChangeTracker.Entries<Account>().Where(entry => entry.State == EntityState.Added && entry.Entity.Id == 0)
        .Select(entry => entry.Entity).ToArray();

    private void ProtectFinancialHistory()
    {
        ChangeTracker.DetectChanges();
        foreach (var entry in ChangeTracker.Entries<ReceivingCard>().Where(e => e.State is EntityState.Added or EntityState.Modified)) entry.Entity.Version = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<CardTransferReceipt>())
        {
            if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified &&
                (entry.Property(p => p.Status).OriginalValue != "Pending" || entry.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("Status" or "DocumentId" or "ReviewedBy" or "ReviewedAtUtc" or "ReviewReason" or "ConfirmedTransferKey" or "ConfirmedImageHash" or "Version"))))
                throw new InvalidOperationException("Receipt evidence and reviewed history cannot be changed.");
            if (entry.State is EntityState.Added or EntityState.Modified) entry.Entity.Version = Guid.NewGuid();
        }
        if (ChangeTracker.Entries<ReceiptEvidence>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Submitted receipt images are immutable.");
        foreach (var entry in ChangeTracker.Entries<OnlinePayment>().Where(e => e.State is EntityState.Added or EntityState.Modified))
            entry.Entity.Version = Guid.NewGuid();
        if (ChangeTracker.Entries().Any(entry => entry.Entity is FinancialDocument or PaymentAllocation or AllocationRelease or InstallmentPlan or InstallmentDue or InstallmentPlanCancellation or InstallmentPaymentAllocation &&
            entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Posted documents and allocation history are immutable.");
        if (ChangeTracker.Entries<AccountTransaction>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Posted financial history is append-only.");
        foreach (var document in ChangeTracker.Entries<FinancialDocument>().Where(entry => entry.State == EntityState.Added))
        {
            var source = document.Entity;
            var transaction = ChangeTracker.Entries<AccountTransaction>().SingleOrDefault(entry => entry.State == EntityState.Added &&
                entry.Entity.Id == source.TransactionId && entry.Property<long>("AccountId").CurrentValue == source.AccountId);
            var account = ChangeTracker.Entries<Account>().SingleOrDefault(entry => entry.Entity.Id == source.AccountId)?.Entity;
            if (transaction is null || account?.CustomerId != source.CustomerId || transaction.Entity.Amount != source.SignedAmount ||
                transaction.Entity.OccurredOn != source.OccurredAtUtc)
                throw new InvalidOperationException("A posted source document requires its own matching new account entry.");
        }
        foreach (var plan in ChangeTracker.Entries<InstallmentPlan>().Where(e => e.State == EntityState.Added))
        {
            FinancialDocument.RequireWholeRials(plan.Entity.Principal);
            if (plan.Entity.Principal <= 0 || plan.Entity.Dues.Count == 0 || plan.Entity.Dues.Sum(d => d.Amount) != plan.Entity.Principal)
                throw new InvalidOperationException("Installments must exactly partition their existing principal.");
        }
        foreach (var due in ChangeTracker.Entries<InstallmentDue>().Where(e => e.State == EntityState.Added))
        {
            FinancialDocument.RequireWholeRials(due.Entity.Amount);
            if (due.Entity.Amount < 0 || due.Entity.DueAtUtc.Kind != DateTimeKind.Utc) throw new InvalidOperationException("Invalid installment amount or date.");
        }
        foreach (var allocation in ChangeTracker.Entries<InstallmentPaymentAllocation>().Where(e => e.State == EntityState.Added))
        {
            FinancialDocument.RequireWholeRials(allocation.Entity.Amount);
            if (allocation.Entity.Amount <= 0) throw new InvalidOperationException("Installment allocations must be positive.");
        }
        foreach (var allocation in ChangeTracker.Entries<PaymentAllocation>().Where(entry => entry.State == EntityState.Added))
        {
            FinancialDocument.RequireWholeRials(allocation.Entity.Amount);
            if (allocation.Entity.Amount <= 0) throw new InvalidOperationException("Allocations must be positive.");
        }
        foreach (var transaction in ChangeTracker.Entries<AccountTransaction>().Where(entry => entry.State == EntityState.Added))
        {
            RequireExactStorage(transaction.Entity.Amount);
            RequireExactStorage(transaction.Entity.BalanceAfter);
        }
        foreach (var entry in ChangeTracker.Entries<Account>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                RequireExactStorage(entry.Entity.OpeningBalance);
                RequireExactStorage(entry.Entity.Balance);
            }
            if (entry.State == EntityState.Deleted || entry.State == EntityState.Modified &&
                (entry.Property(account => account.OpeningBalance).IsModified || entry.Property(account => account.CustomerId).IsModified))
                throw new InvalidOperationException("Financial accounts and opening balances cannot be replaced or deleted.");
            if (entry.State == EntityState.Modified)
            {
                var additions = ChangeTracker.Entries<AccountTransaction>().Where(transaction => transaction.State == EntityState.Added &&
                    transaction.Property<long>("AccountId").CurrentValue == entry.Entity.Id).Sum(transaction => transaction.Entity.Amount);
                if (entry.Entity.Balance - entry.Property(account => account.Balance).OriginalValue != additions)
                    throw new InvalidOperationException("Balance changes require matching appended transactions.");
            }
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Property<Guid>("Version").CurrentValue = Guid.NewGuid();
        }
    }

    private static void RequireExactStorage(decimal amount)
    {
        if (amount > 99999999999999999999m || amount < -99999999999999999999m || decimal.Round(amount, 8) != amount)
            throw new InvalidOperationException("Financial value cannot be stored exactly. Review its range and scale; do not round it silently.");
    }
}
