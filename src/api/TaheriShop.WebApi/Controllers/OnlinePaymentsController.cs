using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Application.Contract.Payments;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Infrastructure.Identity.Payments;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting("authentication")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class OnlinePaymentsController(IdentityDataContext db, OnlinePaymentService payments) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet("api/my/online-payments")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Own(CancellationToken ct) => Handle(async () =>
    {
        var rows = await db.OnlinePayments.AsNoTracking().Where(p => p.ActorId == Actor).OrderByDescending(p => p.CreatedAtUtc).Take(50).ToArrayAsync(ct);
        var items = new List<object>(); foreach (var row in rows) items.Add(await payments.ViewAsync(row, ct));
        return Ok(new { enabled = payments.Enabled, items });
    });
    [HttpGet("api/finance/online-payments")]
    [Authorize(Policy = UserPermissions.RecordPayments)]
    public Task<IActionResult> Staff(CancellationToken ct) => Handle(async () =>
    {
        var rows = await db.OnlinePayments.AsNoTracking().OrderByDescending(p => p.CreatedAtUtc).Take(100).ToArrayAsync(ct);
        var items = new List<object>(); foreach (var row in rows) items.Add(await payments.ViewAsync(row, ct));
        return Ok(new { enabled = payments.Enabled, items });
    });
    [HttpPost("api/my/online-payments")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Create(OnlinePaymentRequest r, CancellationToken ct) => Handle(async () => Ok(await payments.ViewAsync(await payments.CreateAsync(Actor, r, ct), ct)));
    [HttpGet("api/my/online-invoices")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Invoices([FromServices] FinancialQueries queries, [FromQuery] int page = 1, CancellationToken ct = default) => Handle(async () =>
    {
        if (page is < 1 or > 1000000) return BadRequest();
        var id = await db.Customers.Where(c => c.UserId == Actor).Select(c => (long?)c.Id).SingleOrDefaultAsync(ct);
        return id.HasValue ? Ok(await queries.OpenInvoicesAsync(id.Value, page, ct)) : NotFound();
    });
    [HttpGet("api/my/online-payments/{id:guid}")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Detail(Guid id, CancellationToken ct) => Handle(async () =>
    {
        var p = await db.OnlinePayments.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.ActorId == Actor, ct);
        return p is null ? NotFound() : Ok(await payments.ViewAsync(p, ct));
    });
    [HttpPost("api/my/online-payments/{id:guid}/check")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Check(Guid id, CancellationToken ct) => Handle(async () =>
    {
        if (!await db.OnlinePayments.AnyAsync(p => p.Id == id && p.ActorId == Actor, ct)) return NotFound();
        await payments.CheckAsync(id, null, null, ct); return Ok();
    });
    [HttpPost("api/my/online-payments/{id:guid}/cancel")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Cancel(Guid id, CancellationToken ct) => Handle(async () =>
    {
        var p = await db.OnlinePayments.SingleOrDefaultAsync(p => p.Id == id && p.ActorId == Actor, ct);
        if (p is null) return NotFound(); await payments.CancelAsync(p, ct); return Ok();
    });
    public sealed record ReconcileRequest([System.ComponentModel.DataAnnotations.MaxLength(100)] string? PaymentCode);
    [HttpPost("api/finance/online-payments/{id:guid}/check")]
    [Authorize(Policy = UserPermissions.RecordPayments)]
    public Task<IActionResult> StaffCheck(Guid id, ReconcileRequest r, CancellationToken ct) => Handle(async () =>
    {
        await payments.CheckAsync(id, r.PaymentCode, null, ct);
        db.SecurityAudit.Add(new() { ActorId = Actor, Action = "OnlinePaymentReconciled", CreatedAtUtc = DateTime.UtcNow, Details = JsonSerializer.Serialize(new { paymentId = id }) });
        await db.SaveChangesAsync(ct); return Ok();
    });
    // The provider posts cross-site and cannot carry our authentication or antiforgery cookies.
    [HttpPost("payments/payping/callback")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(16384)]
    public async Task<IActionResult> Callback([FromForm] string? data, CancellationToken ct)
    {
        Guid id = Guid.Empty;
        try
        {
            using var json = JsonDocument.Parse(data ?? "{}");
            var body = json.RootElement;
            if (Guid.TryParse(body.GetProperty("clientRefId").GetString(), out id))
            {
                var code = body.GetProperty("paymentCode").GetString();
                long? reference = body.TryGetProperty("paymentRefId", out var value) && value.TryGetInt64(out var number) ? number : null;
                await payments.CheckAsync(id, code, reference, ct);
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FinancialProblem or GatewayUnavailableException or DbUpdateException) { /* A callback never declares payment success; polling/reconciliation supplies the durable result. */ }
        Response.Headers.Location = "/panel/my/online-payments" + (id == Guid.Empty ? "" : "/" + id);
        return StatusCode(303);
    }
    private static async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (FinancialProblem ex) { return new ObjectResult(new { error = ex.Code }) { StatusCode = ex.Status }; }
        catch (GatewayUnavailableException) { return new ObjectResult(new { error = "PaymentGatewayUnavailable" }) { StatusCode = 503 }; }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { return new ConflictObjectResult(new { error = "OnlinePaymentPending" }); }
        catch (DbUpdateException) { return new ConflictObjectResult(new { error = "OnlinePaymentPending" }); }
    }
}
