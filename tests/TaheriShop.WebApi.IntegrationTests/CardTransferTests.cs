using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain.Finance;
using TaheriShop.Infrastructure.Identity.CardTransfers;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.WebApi.IntegrationTests;

public sealed class CardTransferTests
{
    // Synthetic Luhn-valid test number; not a merchant's real card.
    private static string Number => "9999990000000006";
    private static byte[] Image() => new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }.Concat(Guid.NewGuid().ToByteArray()).ToArray();
    private static async Task<(AuthenticationFactory Factory, ReceivingCard Card, long Customer)> Setup()
    {
        var f = new AuthenticationFactory(); await f.InitializeAsync();
        using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
        var id = await db.Customers.Select(c => c.Id).SingleAsync();
        await scope.ServiceProvider.GetRequiredService<FinancialPostingService>().AdjustmentAsync(new(Guid.NewGuid(), id, f.Clock.GetUtcNow().UtcDateTime, "-1000", "Synthetic opening debt", null), f.AdminId, default);
        var card = await scope.ServiceProvider.GetRequiredService<CardTransferService>().SaveCardAsync(null, new(Number, "Synthetic holder", "Synthetic bank", true, null), f.AdminId, default);
        return (f, card, id);
    }
    private static ReceiptSubmission Request(AuthenticationFactory f, ReceivingCard card, string amount = "300") => new(Guid.NewGuid(), card.Id, "Account", amount,
        f.Clock.GetUtcNow().UtcDateTime.AddHours(-1), "123456", "Synthetic receipt", null, null);
    private static async Task<CardTransferReceipt> Submit(AuthenticationFactory f, ReceiptSubmission r, byte[]? image = null)
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CardTransferService>().SubmitAsync(r, f.CustomerId, image ?? Image(), "image/png", default);
    }
    private static async Task Review(AuthenticationFactory f, Guid id, bool approve, bool confirmed = true, string reason = "Synthetic bank verification")
    {
        using var scope = f.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CardTransferService>().ReviewAsync(id, new(confirmed, reason), approve, f.OperatorId, default);
    }
    [Fact]
    public async Task Submission_does_not_change_balance_and_approval_posts_exactly_once()
    {
        var (f, card, customer) = await Setup(); using (f)
        {
            var p = await Submit(f, Request(f, card));
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
                Assert.Equal(-1000, (await db.Accounts.SingleAsync()).Balance);
                Assert.False(await db.FinancialDocuments.AnyAsync(d => d.Kind == FinancialDocumentKind.Payment));
            }
            await Review(f, p.Id, true); await Review(f, p.Id, true);
            using var final = f.Services.CreateScope(); var data = final.ServiceProvider.GetRequiredService<IdentityDataContext>();
            var receipt = await data.CardTransferReceipts.SingleAsync();
            Assert.Equal("Approved", receipt.Status); Assert.Equal(f.OperatorId, receipt.ReviewedBy);
            Assert.Equal(-700, (await data.Accounts.SingleAsync(a => a.CustomerId == customer)).Balance);
            Assert.Equal(1, await data.FinancialDocuments.CountAsync(d => d.Kind == FinancialDocumentKind.Payment));
            Assert.Equal(receipt.DocumentId, (await data.FinancialDocuments.SingleAsync(d => d.Kind == FinancialDocumentKind.Payment)).Id);
            await Assert.ThrowsAsync<FinancialProblem>(() => Review(f, p.Id, false));
        }
    }
    [Fact]
    public async Task Explicit_confirmation_is_required_and_rejection_preserves_the_original_account()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var p = await Submit(f, Request(f, card));
            await Assert.ThrowsAsync<FinancialProblem>(() => Review(f, p.Id, true, false));
            await Assert.ThrowsAsync<FinancialProblem>(() => Review(f, p.Id, false, false, ""));
            await Review(f, p.Id, false, false, "Not found in bank statement");
            await Assert.ThrowsAsync<FinancialProblem>(() => Review(f, p.Id, true));
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal(-1000, (await db.Accounts.SingleAsync()).Balance);
            Assert.Equal("Not found in bank statement", (await db.CardTransferReceipts.SingleAsync()).ReviewReason);
            Assert.False(await db.FinancialDocuments.AnyAsync(d => d.Kind == FinancialDocumentKind.Payment));
        }
    }
    [Fact]
    public async Task Overpayment_is_accepted_and_becomes_customer_credit_only_after_approval()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var p = await Submit(f, Request(f, card, "1300")); await Review(f, p.Id, true);
            using var scope = f.Services.CreateScope();
            Assert.Equal(300, (await scope.ServiceProvider.GetRequiredService<IdentityDataContext>().Accounts.SingleAsync()).Balance);
        }
    }
    [Fact]
    public async Task Same_operation_replays_but_same_image_or_bank_reference_cannot_be_submitted_twice()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var r = Request(f, card); var image = Image(); var p = await Submit(f, r, image);
            Assert.Equal(p.Id, (await Submit(f, r, image)).Id);
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, r with { OperationId = Guid.NewGuid(), Reference = "different" }, image));
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, r with { OperationId = Guid.NewGuid() }));
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, r with { Amount = "301" }, image));
            await Review(f, p.Id, true);
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, r with { OperationId = Guid.NewGuid() }, image));
        }
    }
    [Fact]
    public async Task Rejected_receipt_can_be_resubmitted_as_new_without_rewriting_history()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var r = Request(f, card); var image = Image(); var p = await Submit(f, r, image);
            await Review(f, p.Id, false); var replacement = await Submit(f, r with { OperationId = Guid.NewGuid() }, image);
            Assert.NotEqual(p.Id, replacement.Id);
            using var scope = f.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal(2, await db.CardTransferReceipts.CountAsync());
            var original = await db.CardTransferReceipts.SingleAsync(x => x.Id == p.Id); original.Notes = "tampered";
            await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        }
    }
    [Fact]
    public async Task Changing_or_disabling_card_keeps_the_receipts_original_destination_snapshot()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var p = await Submit(f, Request(f, card));
            using (var scope = f.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<CardTransferService>().SaveCardAsync(card.Id, new(Number, "Changed holder", "Changed bank", false, card.Version), f.AdminId, default);
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, Request(f, card) with { Reference = "another" }));
            await Review(f, p.Id, true);
            using var final = f.Services.CreateScope();
            Assert.Equal("Synthetic holder", (await final.ServiceProvider.GetRequiredService<IdentityDataContext>().CardTransferReceipts.SingleAsync()).DestinationHolder);
        }
    }
    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    public async Task Invalid_amount_is_not_accepted(string amount)
    {
        var (f, card, _) = await Setup(); using (f) await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, Request(f, card, amount)));
    }
    [Fact]
    public async Task Future_date_and_missing_reference_are_rejected()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, Request(f, card) with { OccurredAtUtc = f.Clock.GetUtcNow().UtcDateTime.AddDays(1) }));
            await Assert.ThrowsAsync<FinancialProblem>(() => Submit(f, Request(f, card) with { Reference = "" }));
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Invoice_and_installment_receipts_allocate_only_on_approval(bool installment)
    {
        var (f, card, customer) = await Setup(); using (f)
        {
            long invoice; Guid due = Guid.Empty;
            using (var scope = f.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
                var product = new TaheriShop.Domain.Catalog.Product("Synthetic", "synthetic", "", "", 500, null, null, true, f.Clock.GetUtcNow().UtcDateTime);
                db.Products.Add(product); await db.SaveChangesAsync();
                var posting = scope.ServiceProvider.GetRequiredService<FinancialPostingService>();
                var request = new InvoiceRequest(Guid.NewGuid(), customer, f.Clock.GetUtcNow().UtcDateTime, [new(product.Id, 1, null, null)], "Cash", 1, "Amount", "0", "", null, null);
                var quote = await posting.PreviewAsync(request, default);
                invoice = long.Parse((await posting.InvoiceAsync(request with { QuoteHash = quote.QuoteHash }, f.AdminId, default)).Id);
                if (installment)
                {
                    await scope.ServiceProvider.GetRequiredService<InstallmentService>().CreateAsync(new(Guid.NewGuid(), customer, invoice, "Weekly", 2, new DateTime(2026, 12, 30, 20, 30, 0, DateTimeKind.Utc), "Synthetic schedule"), f.AdminId, default);
                    due = await db.InstallmentDues.OrderBy(d => d.Number).Select(d => d.Id).FirstAsync();
                }
            }
            var r = Request(f, card, "700") with { Target = installment ? "Installment" : "Invoice", InvoiceId = installment ? null : invoice, DueId = installment ? due : null };
            var receipt = await Submit(f, r);
            using (var pending = f.Services.CreateScope()) Assert.False(await pending.ServiceProvider.GetRequiredService<IdentityDataContext>().PaymentAllocations.AnyAsync());
            await Review(f, receipt.Id, true);
            using var final = f.Services.CreateScope(); var data = final.ServiceProvider.GetRequiredService<IdentityDataContext>();
            Assert.Equal(500, await data.PaymentAllocations.SumAsync(a => a.Amount));
            if (installment) Assert.Equal(250, await data.InstallmentPaymentAllocations.SumAsync(a => a.Amount));
            Assert.Equal(-800, (await data.Accounts.SingleAsync()).Balance);
        }
    }

    [Fact]
    public async Task Another_customer_cannot_read_private_image_or_see_the_receipt()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var receipt = await Submit(f, Request(f, card));
            using (var scope = f.Services.CreateScope())
            {
                var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>();
                var other = new ApplicationUser { Id = Guid.NewGuid(), UserName = "other-customer", FirstName = "Other", LastName = "Synthetic", PhoneNumber = "+989120000099", IsActive = true };
                Assert.True((await users.CreateAsync(other, AuthenticationFactory.Password)).Succeeded);
                Assert.True((await users.AddToRoleAsync(other, TaheriShop.Application.Contract.Identity.UserRoles.Customer)).Succeeded);
            }
            using var otherClient = await Client(f, "other-customer");
            Assert.Equal(HttpStatusCode.NotFound, (await otherClient.GetAsync($"/api/card-receipts/{receipt.Id}/image")).StatusCode);
            var list = await otherClient.GetFromJsonAsync<JsonElement>("/api/my/card-receipts");
            Assert.Equal(0, list.GetProperty("items").GetArrayLength());
        }
    }

    private static async Task<HttpClient> Client(AuthenticationFactory f, string name)
    {
        var c = f.NewClient(); await Post(c, "/api/auth/login", new { userName = name, password = AuthenticationFactory.Password, captcha = new { token = "valid" } }); return c;
    }
    private static async Task<HttpResponseMessage> Post(HttpClient c, string path, object value)
    {
        var token = await c.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery"); using var r = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(value) };
        r.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await c.SendAsync(r);
    }
    [Fact]
    public async Task Cards_are_admin_only_while_operator_can_review_and_customers_cannot_approve()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            var p = await Submit(f, Request(f, card)); using var customer = await Client(f, "customer"); using var staff = await Client(f, "operator"); using var anonymous = f.NewClient();
            Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/admin/receiving-cards")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Post(customer, $"/api/finance/card-receipts/{p.Id}/approve", new { confirmedAgainstBank = true })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/card-receipts/{p.Id}/image")).StatusCode);
            var own = await customer.GetAsync($"/api/card-receipts/{p.Id}/image"); Assert.Equal(HttpStatusCode.OK, own.StatusCode);
            Assert.True(own.Headers.CacheControl!.NoStore); Assert.Equal("nosniff", own.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/api/card-receipts/{p.Id}/image")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Post(staff, $"/api/finance/card-receipts/{p.Id}/approve", new { confirmedAgainstBank = true })).StatusCode);
        }
    }
    [Fact]
    public async Task Actual_multipart_submission_requires_image_and_rejects_non_image_payloads()
    {
        var (f, card, _) = await Setup(); using (f)
        {
            using var client = await Client(f, "customer");
            async Task<HttpResponseMessage> Upload(byte[] image)
            {
                var token = await client.GetFromJsonAsync<JsonElement>("/api/auth/antiforgery"); using var content = new MultipartFormDataContent();
                content.Add(new StringContent(JsonSerializer.Serialize(Request(f, card), new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8), "data");
                content.Add(new ByteArrayContent(image), "file", "untrusted-filename.html"); using var request = new HttpRequestMessage(HttpMethod.Post, "/api/my/card-receipts") { Content = content };
                request.Headers.Add("X-CSRF-TOKEN", token.GetProperty("token").GetString()); return await client.SendAsync(request);
            }
            Assert.Equal(HttpStatusCode.BadRequest, (await Upload(Encoding.UTF8.GetBytes("<html>not an image</html>"))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Upload(Image())).StatusCode);
        }
    }
}
