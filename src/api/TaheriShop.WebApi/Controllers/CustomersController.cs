using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Customers;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Authentication;
using TaheriShop.Infrastructure.Identity.Customers;
using TaheriShop.Persistence.EF.Customers;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[Route("api/customers")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomersController(IdentityDataContext db, UserManager<ApplicationUser> users,
    RoleManager<IdentityRole<Guid>> roles, IAuthorizationService authorization, CustomerProvisioner provisioner, TimeProvider clock) : ControllerBase
{
    private Guid ActorId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private async Task<bool> Can(string permission) => (await authorization.AuthorizeAsync(User, permission)).Succeeded;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] string? search = null,
        [FromQuery] string status = "all", [FromQuery] string balanceStatus = "all", CancellationToken cancellationToken = default)
    {
        var financial = await Can(UserPermissions.ViewCustomerAccounts);
        if (!financial && !await Can(UserPermissions.ManageCustomers)) return Forbid();
        if (page is < 1 or > 1000000 || search?.Length > 200 || status is not ("all" or "active" or "inactive") ||
            balanceStatus is not ("all" or "debtor" or "creditor" or "settled")) return BadRequest();
        if (!financial && balanceStatus != "all") return Forbid();
        var query = from customer in db.Customers.AsNoTracking()
                    join user in db.Users.AsNoTracking() on customer.UserId equals user.Id
                    join account in db.Accounts.AsNoTracking() on customer.Id equals account.CustomerId
                    select new { customer, user, account };
        if (status != "all") query = query.Where(row => row.user.IsActive == (status == "active"));
        if (balanceStatus == "debtor") query = query.Where(row => row.account.Balance < 0);
        if (balanceStatus == "creditor") query = query.Where(row => row.account.Balance > 0);
        if (balanceStatus == "settled") query = query.Where(row => row.account.Balance == 0);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            var phone = MobileNumber.Normalize(term) ?? term;
            query = query.Where(row => (row.user.FirstName + " " + row.user.LastName).Contains(term) ||
                row.user.UserName!.Contains(term) || row.user.PhoneNumber!.Contains(phone) || row.customer.Id.ToString() == term);
        }
        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query.OrderBy(row => row.user.LastName).ThenBy(row => row.user.FirstName).ThenBy(row => row.customer.Id)
            .Skip((page - 1) * 50).Take(50).ToArrayAsync(cancellationToken);
        return Ok(new
        {
            page,
            pageSize = 50,
            totalCount,
            canViewAccounts = financial,
            items = rows.Select(row => new
            {
                id = row.customer.Id.ToString(CultureInfo.InvariantCulture),
                row.user.FirstName,
                row.user.LastName,
                row.user.UserName,
                mobileNumber = row.user.PhoneNumber,
                row.user.IsActive,
                row.customer.Version,
                balance = financial ? CustomerQueries.Money(row.account.Balance) : null,
                balanceStatus = financial ? CustomerQueries.Status(row.account.Balance) : null
            })
        });
    }

    [HttpGet("{customerId:long}")]
    public async Task<IActionResult> Get(long customerId, CancellationToken cancellationToken)
    {
        var financial = await Can(UserPermissions.ViewCustomerAccounts);
        if (!financial && !await Can(UserPermissions.ManageCustomers)) return Forbid();
        var customer = await db.Customers.AsNoTracking().SingleOrDefaultAsync(entry => entry.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();
        var user = (await users.FindByIdAsync(customer.UserId.ToString()))!;
        return Ok(new
        {
            id = customer.Id.ToString(CultureInfo.InvariantCulture),
            customer.UserId,
            user.UserName,
            profile = Profile(user),
            user.IsActive,
            customer.Version,
            createdAtUtc = DateTime.SpecifyKind(customer.CreatedAtUtc, DateTimeKind.Utc),
            openingBalanceReason = financial ? customer.OpeningBalanceReason : null,
            user.TwoFactorEnabled,
            user.TwoFactorMethod
        });
    }

    [HttpPost]
    [Authorize(Roles = UserRoles.SuperAdmin)]
    public async Task<IActionResult> Create(CreateCustomerRequest request, CancellationToken cancellationToken)
    {
        if (!decimal.TryParse(request.OpeningBalance, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var opening) ||
            (opening > 99999999999999999999m || opening < -99999999999999999999m)) return BadRequest(new { error = "InvalidRialAmount" });
        if (request.OpeningBalanceReason?.Length > 1000 || opening != 0 && string.IsNullOrWhiteSpace(request.OpeningBalanceReason))
            return BadRequest(new { error = "OpeningBalanceReasonRequired" });
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await roles.RoleExistsAsync(UserRoles.Customer))
        {
            var roleResult = await roles.CreateAsync(new IdentityRole<Guid>(UserRoles.Customer));
            if (!roleResult.Succeeded) return BadRequest(roleResult.Errors);
        }
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = request.UserName };
        ApplyProfile(user, request.Profile);
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return BadRequest(result.Errors);
        result = await users.AddToRoleAsync(user, UserRoles.Customer);
        if (!result.Succeeded) return BadRequest(result.Errors);
        var customer = await provisioner.CreateAsync(user.Id, ActorId, opening, request.OpeningBalanceReason?.Trim(), cancellationToken);
        Audit(user.Id, "CustomerCreated", new { customerId = customer.Id.ToString(CultureInfo.InvariantCulture), openingBalance = CustomerQueries.Money(opening), reason = request.OpeningBalanceReason });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Created($"/api/customers/{customer.Id}", new { id = customer.Id.ToString(CultureInfo.InvariantCulture), customer.Version });
    }

    [HttpPut("{customerId:long}")]
    [Authorize(Policy = UserPermissions.ManageCustomers)]
    public async Task<IActionResult> Update(long customerId, UpdateCustomerRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var customer = await db.Customers.SingleOrDefaultAsync(entry => entry.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();
        if (request.Version == Guid.Empty || customer.Version != request.Version) return Conflict(new { error = "CustomerChanged" });
        var user = (await users.FindByIdAsync(customer.UserId.ToString()))!;
        var normalized = MobileNumber.Normalize(request.Profile.MobileNumber);
        var phoneChanged = normalized != user.PhoneNumber;
        if (phoneChanged && user.TwoFactorEnabled && user.TwoFactorMethod == ChallengeService.SmsMethod)
            return Conflict(new { error = "DisableSmsBeforeMobileChange" });
        var before = Profile(user);
        ApplyProfile(user, request.Profile);
        if (phoneChanged) user.PhoneNumberConfirmed = false;
        if (!string.Equals(before.Email, user.Email, StringComparison.OrdinalIgnoreCase)) user.EmailConfirmed = false;
        customer.Version = Guid.NewGuid();
        Audit(user.Id, "CustomerProfileChanged", new { customerId = customer.Id.ToString(CultureInfo.InvariantCulture), request.Reason, before, after = Profile(user) });
        try
        {
            var result = phoneChanged ? await users.UpdateSecurityStampAsync(user) : await users.UpdateAsync(user);
            if (!result.Succeeded) return BadRequest(result.Errors);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { customer.Version });
        }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "CustomerChanged" }); }
    }

    [HttpPut("{customerId:long}/status")]
    [Authorize(Policy = UserPermissions.ManageCustomers)]
    public async Task<IActionResult> Status(long customerId, SetCustomerStatusRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var customer = await db.Customers.SingleOrDefaultAsync(entry => entry.Id == customerId, cancellationToken);
        if (customer is null) return NotFound();
        if (request.Version == Guid.Empty || request.Version != customer.Version) return Conflict(new { error = "CustomerChanged" });
        var user = (await users.FindByIdAsync(customer.UserId.ToString()))!;
        var before = user.IsActive;
        user.IsActive = request.IsActive;
        customer.Version = Guid.NewGuid();
        Audit(user.Id, "CustomerStatusChanged", new { customerId = customer.Id.ToString(CultureInfo.InvariantCulture), request.Reason, before, after = user.IsActive });
        try
        {
            var result = await users.UpdateSecurityStampAsync(user);
            if (!result.Succeeded) return BadRequest(result.Errors);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Ok(new { customer.Version, user.IsActive });
        }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "CustomerChanged" }); }
    }

    private static UserProfileRequest Profile(ApplicationUser user) => new()
    {
        FirstName = user.FirstName,
        LastName = user.LastName,
        MobileNumber = user.PhoneNumber!,
        LandlineNumber = user.LandlineNumber,
        Address = user.Address,
        Email = user.Email
    };
    private static void ApplyProfile(ApplicationUser user, UserProfileRequest profile)
    {
        user.FirstName = profile.FirstName.Trim(); user.LastName = profile.LastName.Trim(); user.PhoneNumber = profile.MobileNumber;
        user.LandlineNumber = profile.LandlineNumber?.Trim(); user.Address = profile.Address?.Trim(); user.Email = profile.Email?.Trim();
    }
    private void Audit(Guid targetId, string action, object details) => db.SecurityAudit.Add(new SecurityAuditEntry
    {
        ActorId = ActorId,
        TargetUserId = targetId,
        Action = action,
        Details = JsonSerializer.Serialize(details),
        CreatedAtUtc = clock.GetUtcNow().UtcDateTime
    });
}
