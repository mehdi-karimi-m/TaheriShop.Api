using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace TaheriShop.Persistence.EF.Identity;

public sealed class IdentityDataContext(DbContextOptions<IdentityDataContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<AuthenticationChallenge> AuthenticationChallenges => Set<AuthenticationChallenge>();
    public DbSet<CaptchaChallenge> CaptchaChallenges => Set<CaptchaChallenge>();
    public DbSet<UserPermissionOverride> PermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<SecuritySettings> SecuritySettings => Set<SecuritySettings>();
    public DbSet<SecurityAuditEntry> SecurityAudit => Set<SecurityAuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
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
}
