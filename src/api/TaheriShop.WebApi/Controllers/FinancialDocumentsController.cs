using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.Customers;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinancialDocumentsController(IdentityDataContext db, FinancialPostingService posting,
    FinancialQueries queries, IAuthorizationService authorization) : ControllerBase
{
    private Guid ActorId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private async Task<bool> Can(string permission) => (await authorization.AuthorizeAsync(User, permission)).Succeeded;
    private Task<long?> OwnId(CancellationToken ct) => db.Customers.Where(c => c.UserId == ActorId).Select(c => (long?)c.Id).SingleOrDefaultAsync(ct);
    [HttpPost("api/finance/invoices/preview")]
    [Authorize(Policy = UserPermissions.CreateInvoices)]
    public Task<IActionResult> Preview(InvoiceRequest r, CancellationToken ct) => Handle(async () => Ok(await posting.PreviewAsync(r, ct)));
    [HttpPost("api/finance/invoices")]
    [Authorize(Policy = UserPermissions.CreateInvoices)]
    public Task<IActionResult> Invoice(InvoiceRequest r, CancellationToken ct) => Handle(async () =>
    {
        if (r.ReplacesDocumentId.HasValue && !await Can(UserPermissions.CorrectTransactions)) return Forbid();
        return await Result(await posting.InvoiceAsync(r, ActorId, ct));
    });
    [HttpPost("api/finance/payments")]
    [Authorize(Policy = UserPermissions.RecordPayments)]
    public Task<IActionResult> Payment(PaymentRequest r, CancellationToken ct) => Handle(async () =>
    {
        if (r.ReplacesDocumentId.HasValue && !await Can(UserPermissions.CorrectTransactions)) return Forbid();
        return await Result(await posting.PaymentAsync(r, ActorId, ct));
    });
    [HttpPost("api/finance/adjustments")]
    [Authorize(Policy = UserPermissions.CorrectTransactions)]
    public Task<IActionResult> Adjustment(AdjustmentRequest r, CancellationToken ct) => Handle(async () => await Result(await posting.AdjustmentAsync(r, ActorId, ct)));
    [HttpPost("api/finance/reversals")]
    [Authorize(Policy = UserPermissions.CorrectTransactions)]
    public Task<IActionResult> Reverse(ReversalRequest r, CancellationToken ct) => Handle(async () => await Result(await posting.ReverseAsync(r, ActorId, ct)));
    private async Task<IActionResult> Result(PostedDocumentResult r) => Ok(new
    {
        r.Id,
        r.OperationId,
        r.Replayed,
        balanceAfter = await Can(UserPermissions.ViewCustomerAccounts) ? r.BalanceAfter : null
    });
    [HttpGet("api/finance/customers")]
    public async Task<IActionResult> Customers([FromQuery] string? search, CancellationToken ct)
    {
        if (!await Can(UserPermissions.CreateInvoices) && !await Can(UserPermissions.RecordPayments) && !await Can(UserPermissions.CorrectTransactions)) return Forbid();
        if (string.IsNullOrWhiteSpace(search) || search.Length > 200) return BadRequest();
        var term = search.Trim(); var phone = TaheriShop.Infrastructure.Identity.Authentication.MobileNumber.Normalize(term) ?? term;
        var rows = await (from c in db.Customers.AsNoTracking()
                          join u in db.Users.AsNoTracking() on c.UserId equals u.Id
                          where (u.FirstName + " " + u.LastName).Contains(term) || u.PhoneNumber!.Contains(phone) || c.Id.ToString() == term
                          orderby u.LastName, c.Id
                          select new { c.Id, u.FirstName, u.LastName, u.PhoneNumber }).Take(50).ToArrayAsync(ct);
        return Ok(rows.Select(c => new { id = c.Id.ToString(), name = c.FirstName + " " + c.LastName, mobile = c.PhoneNumber }));
    }
    [HttpGet("api/finance/products")]
    [Authorize(Policy = UserPermissions.CreateInvoices)]
    public async Task<IActionResult> Products([FromQuery] string? search, CancellationToken ct)
    {
        if (search?.Length > 200) return BadRequest();
        var q = db.Products.AsNoTracking(); if (!string.IsNullOrWhiteSpace(search)) q = q.Where(p => p.Name.Contains(search));
        return Ok((await q.OrderBy(p => p.Name).ThenBy(p => p.Id).Take(50).ToArrayAsync(ct)).Select(p => new { id = p.Id.ToString(), p.Name, cashPrice = FinancialPostingService.Money(p.CashPrice) }));
    }
    [HttpGet("api/finance/customers/{customerId:long}/invoices")]
    [Authorize(Policy = UserPermissions.ViewCustomerAccounts)]
    public Task<IActionResult> OpenInvoices(long customerId, [FromQuery] int page = 1, CancellationToken ct = default) => Handle(async () =>
        page is < 1 or > 1000000 ? BadRequest() : Ok(await queries.OpenInvoicesAsync(customerId, page, ct)));
    [HttpGet("api/finance/customers/{customerId:long}/documents")]
    [Authorize(Policy = UserPermissions.ViewCustomerAccounts)]
    public Task<IActionResult> List(long customerId, [FromQuery] int page = 1, [FromQuery] string? kind = null,
        [FromQuery] DateTime? fromUtc = null, [FromQuery] DateTime? untilUtc = null, CancellationToken ct = default) => Handle(async () =>
        !CustomerQueries.ValidRange(page, fromUtc, untilUtc) ? BadRequest() : Ok(await queries.ListAsync(customerId, page, kind, fromUtc, untilUtc, ct)));
    [HttpGet("api/finance/documents/{id:long}")]
    [Authorize(Policy = UserPermissions.ViewCustomerAccounts)]
    public Task<IActionResult> Detail(long id, CancellationToken ct) => Handle(async () =>
        await queries.DetailAsync(id, null, ct) is { } result ? Ok(result) : NotFound());
    [HttpGet("api/my/documents")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> OwnDocuments([FromQuery] int page = 1, [FromQuery] string? kind = null, [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? untilUtc = null, CancellationToken ct = default) => Handle(async () =>
    {
        if (!CustomerQueries.ValidRange(page, fromUtc, untilUtc)) return BadRequest();
        var owner = await OwnId(ct); return owner.HasValue ? Ok(await queries.ListAsync(owner.Value, page, kind, fromUtc, untilUtc, ct)) : NotFound();
    });
    [HttpGet("api/my/documents/{id:long}")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> OwnDetail(long id, CancellationToken ct) => Handle(async () =>
    {
        var owner = await OwnId(ct); if (!owner.HasValue) return NotFound();
        return await queries.DetailAsync(id, owner.Value, ct) is { } result ? Ok(result) : NotFound();
    });
    private static async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (FinancialProblem ex) { return new ObjectResult(new { error = ex.Code }) { StatusCode = ex.Status }; }
        catch (DbUpdateException) { return new ConflictObjectResult(new { error = "FinancialConflict" }); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { return new ConflictObjectResult(new { error = "FinancialConflict" }); }
        catch (OverflowException) { return new BadRequestObjectResult(new { error = "PriceOutOfRange" }); }
        catch (ArgumentException) { return new BadRequestObjectResult(new { error = "InvalidFinancialDocument" }); }
    }
}
