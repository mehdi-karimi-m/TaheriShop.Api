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
        if (ChangeTracker.Entries<AccountTransaction>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Posted financial history is append-only.");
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
