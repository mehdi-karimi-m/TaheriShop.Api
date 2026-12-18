using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Customers;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerAccountsController(IdentityDataContext db, CustomerQueries queries) : ControllerBase
{
    [HttpGet("api/customers/{customerId:long}/account")]
    [Authorize(Policy = UserPermissions.ViewCustomerAccounts)]
    public async Task<IActionResult> Account(long customerId, CancellationToken cancellationToken) =>
        await Summary(customerId, cancellationToken);

    [HttpGet("api/customers/{customerId:long}/statement")]
    [Authorize(Policy = UserPermissions.ViewCustomerAccounts)]
    public Task<IActionResult> Statement(long customerId, [FromQuery] int page = 1, [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? untilUtc = null, CancellationToken cancellationToken = default) =>
        GetStatement(customerId, page, fromUtc, untilUtc, cancellationToken);

    [HttpGet("api/my/account")]
    [Authorize(Roles = UserRoles.Customer)]
    public async Task<IActionResult> MyAccount(CancellationToken cancellationToken)
    {
        var id = await OwnCustomerId(cancellationToken);
        return id.HasValue ? await Summary(id.Value, cancellationToken) : NotFound(new { error = "CustomerAccountNotProvisioned" });
    }

    [HttpGet("api/my/statement")]
    [Authorize(Roles = UserRoles.Customer)]
    public async Task<IActionResult> MyStatement([FromQuery] int page = 1, [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? untilUtc = null, CancellationToken cancellationToken = default)
    {
        var id = await OwnCustomerId(cancellationToken);
        return id.HasValue ? await GetStatement(id.Value, page, fromUtc, untilUtc, cancellationToken) : NotFound(new { error = "CustomerAccountNotProvisioned" });
    }

    private async Task<long?> OwnCustomerId(CancellationToken cancellationToken)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return await db.Customers.Where(customer => customer.UserId == userId).Select(customer => (long?)customer.Id).SingleOrDefaultAsync(cancellationToken);
    }
    private async Task<IActionResult> Summary(long customerId, CancellationToken cancellationToken)
    {
        var result = await queries.SummaryAsync(customerId, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
    private async Task<IActionResult> GetStatement(long customerId, int page, DateTime? fromUtc, DateTime? untilUtc, CancellationToken cancellationToken)
    {
        if (!CustomerQueries.ValidRange(page, fromUtc, untilUtc)) return BadRequest(new { error = "InvalidStatementRange" });
        var result = await queries.StatementAsync(customerId, page, fromUtc, untilUtc, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}
