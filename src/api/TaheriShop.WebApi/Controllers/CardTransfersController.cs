using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Identity;
using TaheriShop.Infrastructure.Identity.CardTransfers;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.Controllers;

[ApiController]
[Authorize]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CardTransfersController(IdentityDataContext db, CardTransferService transfers, IAuthorizationService authorization) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    [HttpGet("api/my/receiving-cards")]
    [Authorize(Roles = UserRoles.Customer)]
    public async Task<IActionResult> Cards(CancellationToken ct) => Ok(await db.ReceivingCards.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Bank).Select(c => new { c.Id, c.Number, c.Holder, c.Bank }).ToArrayAsync(ct));
    [HttpGet("api/admin/receiving-cards")]
    [Authorize(Roles = UserRoles.SuperAdmin)]
    public async Task<IActionResult> AdminCards(CancellationToken ct) => Ok(await db.ReceivingCards.AsNoTracking().OrderBy(c => c.Bank).ToArrayAsync(ct));
    [HttpPost("api/admin/receiving-cards")]
    [Authorize(Roles = UserRoles.SuperAdmin)]
    public Task<IActionResult> AddCard(ReceivingCardRequest r, CancellationToken ct) => Handle(async () => Ok(await transfers.SaveCardAsync(null, r, Actor, ct)));
    [HttpPut("api/admin/receiving-cards/{id:guid}")]
    [Authorize(Roles = UserRoles.SuperAdmin)]
    public Task<IActionResult> EditCard(Guid id, ReceivingCardRequest r, CancellationToken ct) => Handle(async () => Ok(await transfers.SaveCardAsync(id, r, Actor, ct)));
    [HttpPost("api/my/card-receipts")]
    [Authorize(Roles = UserRoles.Customer)]
    [EnableRateLimiting("authentication")]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public Task<IActionResult> Submit([FromForm] string data, IFormFile file, CancellationToken ct) => Handle(async () =>
    {
        if (data.Length > 6000 || file is null || file.Length is < 12 or > 5 * 1024 * 1024) return BadRequest(new { error = "InvalidReceiptImage" });
        var r = JsonSerializer.Deserialize<ReceiptSubmission>(data, Json) ?? throw new FinancialProblem("InvalidCardReceipt");
        using var buffer = new MemoryStream(); await file.CopyToAsync(buffer, ct); var image = buffer.ToArray();
        var contentType = image.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) ? "image/png" :
            image[0] == 255 && image[1] == 216 && image[2] == 255 ? "image/jpeg" :
            image.AsSpan(0, 4).SequenceEqual("RIFF"u8) && image.AsSpan(8, 4).SequenceEqual("WEBP"u8) ? "image/webp" : null;
        if (contentType is null) return BadRequest(new { error = "InvalidReceiptImage" });
        var result = await transfers.SubmitAsync(r, Actor, image, contentType, ct);
        return Ok(new { result.Id, result.Status });
    });
    [HttpGet("api/my/card-receipts")]
    [Authorize(Roles = UserRoles.Customer)]
    public Task<IActionResult> Own([FromQuery] int page = 1, CancellationToken ct = default) => List(true, page, null, ct);
    [HttpGet("api/finance/card-receipts")]
    [Authorize(Policy = UserPermissions.ReviewCardReceipts)]
    public Task<IActionResult> Staff([FromQuery] int page = 1, [FromQuery] string? status = null, CancellationToken ct = default) => List(false, page, status, ct);
    private async Task<IActionResult> List(bool own, int page, string? status, CancellationToken ct)
    {
        if (page is < 1 or > 1000000 || status is not (null or "Pending" or "Approved" or "Rejected")) return BadRequest();
        var query = db.CardTransferReceipts.AsNoTracking().Where(r => !own || r.ActorId == Actor);
        if (status is not null) query = query.Where(r => r.Status == status);
        var totalCount = await query.CountAsync(ct);
        var rows = await (from r in query
                          join c in db.Customers on r.CustomerId equals c.Id
                          join u in db.Users on c.UserId equals u.Id
                          orderby r.SubmittedAtUtc descending, r.Id
                          select new
                          {
                              r.Id,
                              r.CustomerId,
                              customerName = u.FirstName + " " + u.LastName,
                              r.Amount,
                              r.Target,
                              r.InvoiceId,
                              r.DueId,
                              r.DestinationNumber,
                              r.DestinationHolder,
                              r.DestinationBank,
                              r.OccurredAtUtc,
                              r.SubmittedAtUtc,
                              r.Reference,
                              r.Notes,
                              r.Status,
                              r.DocumentId,
                              r.ReviewedAtUtc,
                              r.ReviewReason
                          }).Skip((page - 1) * 25).Take(25).ToArrayAsync(ct);
        return Ok(new
        {
            page,
            pageSize = 25,
            totalCount,
            items = rows.Select(r => new
            {
                r.Id,
                customerId = r.CustomerId.ToString(),
                r.customerName,
                amount = FinancialPostingService.Money(r.Amount),
                r.Target,
                invoiceId = r.InvoiceId?.ToString(),
                r.DueId,
                r.DestinationNumber,
                r.DestinationHolder,
                r.DestinationBank,
                r.OccurredAtUtc,
                r.SubmittedAtUtc,
                r.Reference,
                r.Notes,
                r.Status,
                documentId = r.DocumentId?.ToString(),
                r.ReviewedAtUtc,
                r.ReviewReason,
                imageUrl = "/api/card-receipts/" + r.Id + "/image"
            })
        });
    }
    [HttpGet("api/card-receipts/{id:guid}/image")]
    public async Task<IActionResult> Image(Guid id, CancellationToken ct)
    {
        var receipt = await db.CardTransferReceipts.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
        if (receipt is null || receipt.ActorId != Actor && !(await authorization.AuthorizeAsync(User, UserPermissions.ReviewCardReceipts)).Succeeded) return NotFound();
        var image = await db.ReceiptEvidence.AsNoTracking().SingleAsync(i => i.ReceiptId == id, ct);
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return File(image.Bytes, image.ContentType);
    }
    [HttpPost("api/finance/card-receipts/{id:guid}/approve")]
    [Authorize(Policy = UserPermissions.ReviewCardReceipts)]
    public Task<IActionResult> Approve(Guid id, ReceiptReview r, CancellationToken ct) => Handle(async () => { await transfers.ReviewAsync(id, r, true, Actor, ct); return Ok(); });
    [HttpPost("api/finance/card-receipts/{id:guid}/reject")]
    [Authorize(Policy = UserPermissions.ReviewCardReceipts)]
    public Task<IActionResult> Reject(Guid id, ReceiptReview r, CancellationToken ct) => Handle(async () => { await transfers.ReviewAsync(id, r, false, Actor, ct); return Ok(); });
    private static async Task<IActionResult> Handle(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (FinancialProblem ex) { return new ObjectResult(new { error = ex.Code }) { StatusCode = ex.Status }; }
        catch (JsonException) { return new BadRequestObjectResult(new { error = "InvalidCardReceipt" }); }
        catch (DbUpdateException) { return new ConflictObjectResult(new { error = "CardReceiptConflict" }); }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number is 1205 or 1222) { return new ConflictObjectResult(new { error = "CardReceiptConflict" }); }
        catch (OverflowException) { return new BadRequestObjectResult(new { error = "PriceOutOfRange" }); }
        catch (ArgumentException) { return new BadRequestObjectResult(new { error = "InvalidCardReceipt" }); }
    }
}
