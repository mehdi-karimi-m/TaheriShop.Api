using Microsoft.EntityFrameworkCore;
using TaheriShop.Domain;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Persistence.EF.Customers;

internal static class CustomerMapping
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<CustomerRecord>(entity =>
        {
            entity.ToTable("Customers");
            entity.HasKey(customer => customer.Id);
            entity.Property(customer => customer.Id).ValueGeneratedOnAdd();
            entity.HasIndex(customer => customer.UserId).IsUnique();
            entity.HasOne<ApplicationUser>().WithOne().HasForeignKey<CustomerRecord>(customer => customer.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(customer => customer.Version).IsConcurrencyToken();
            entity.Property(customer => customer.OpeningBalanceReason).HasMaxLength(1000);
        });
        builder.Entity<Account>(entity =>
        {
            entity.ToTable("Accounts");
            entity.HasKey(account => account.Id);
            entity.Property(account => account.Id).ValueGeneratedOnAdd();
            entity.Ignore(account => account.DomainEvents);
            entity.Property(account => account.OpeningBalance).HasPrecision(28, 8);
            entity.Property(account => account.Balance).HasPrecision(28, 8);
            entity.Property<Guid>("Version").IsConcurrencyToken();
            entity.HasOne<CustomerRecord>().WithOne().HasForeignKey<Account>(account => account.CustomerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(account => account.Transactions).WithOne().HasForeignKey("AccountId").OnDelete(DeleteBehavior.Restrict);
            entity.Navigation(account => account.Transactions).HasField("_transactions").UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        builder.Entity<AccountTransaction>(entity =>
        {
            entity.ToTable("AccountTransactions");
            entity.Property<long>("AccountId");
            entity.HasKey("AccountId", nameof(AccountTransaction.Id));
            entity.Property(transaction => transaction.Id).ValueGeneratedNever();
            entity.Property(transaction => transaction.Amount).HasPrecision(28, 8);
            entity.Property(transaction => transaction.BalanceAfter).HasPrecision(28, 8);
            entity.Property(transaction => transaction.Type);
            entity.Property(transaction => transaction.OccurredOn);
            entity.Property(transaction => transaction.Reason).HasMaxLength(1000);
            entity.Property(transaction => transaction.ReversesTransactionId);
            entity.Property(transaction => transaction.PostingSequence);
            entity.HasIndex("AccountId", nameof(AccountTransaction.PostingSequence)).IsUnique();
            entity.HasIndex("AccountId", nameof(AccountTransaction.ReversesTransactionId)).IsUnique()
                .HasFilter("[ReversesTransactionId] IS NOT NULL");
        });
    }
}
