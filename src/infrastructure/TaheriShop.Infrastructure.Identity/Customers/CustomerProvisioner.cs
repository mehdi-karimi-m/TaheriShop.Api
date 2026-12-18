using TaheriShop.Domain;
using TaheriShop.Persistence.EF.Customers;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Customers;

public sealed class CustomerProvisioner(IdentityDataContext db, TimeProvider clock)
{
    public async Task<CustomerRecord> CreateAsync(Guid userId, Guid? actorId, decimal openingBalance = 0,
        string? reason = null, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Customer provisioning requires an explicit transaction.");
        var customer = new CustomerRecord
        {
            UserId = userId,
            CreatedByUserId = actorId,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            OpeningBalanceReason = reason
        };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(cancellationToken);
        db.Accounts.Add(new Account(0, customer.Id, openingBalance));
        await db.SaveChangesAsync(cancellationToken);
        return customer;
    }
}
