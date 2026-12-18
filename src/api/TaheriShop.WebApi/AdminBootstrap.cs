using Microsoft.AspNetCore.Identity;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi;

public static class AdminBootstrap
{
    public static async Task CreateAsync(IServiceProvider services, IConfiguration configuration)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var settings = configuration.GetSection("BootstrapAdmin");
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = settings["UserName"],
            FirstName = settings["FirstName"] ?? string.Empty,
            LastName = settings["LastName"] ?? string.Empty,
            PhoneNumber = settings["MobileNumber"],
            Email = settings["Email"]
        };
        var password = settings["Password"] ?? throw new InvalidOperationException("Supply BootstrapAdmin credentials using secrets or environment variables.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        foreach (var role in new[] { UserRoles.SuperAdmin, UserRoles.Operator, UserRoles.Customer })
            if (!await roles.RoleExistsAsync(role)) Ensure(await roles.CreateAsync(new IdentityRole<Guid>(role)));
        if ((await users.GetUsersInRoleAsync(UserRoles.SuperAdmin)).Count > 0)
            throw new InvalidOperationException("A super administrator already exists. Use authenticated user management.");
        Ensure(await users.CreateAsync(user, password));
        Ensure(await users.AddToRoleAsync(user, UserRoles.SuperAdmin));
        await transaction.CommitAsync();
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded) throw new InvalidOperationException("Admin bootstrap validation failed: " + string.Join(", ", result.Errors.Select(error => error.Code)));
    }
}
