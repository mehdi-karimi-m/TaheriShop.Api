using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TaheriShop.Application.Contract.Finance;
using TaheriShop.Domain.Finance;
using TaheriShop.Infrastructure.Identity.Finance;
using TaheriShop.Persistence.EF.Finance;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.CardTransfers;

public sealed record ReceivingCardRequest(string Number, string Holder, string Bank, bool IsActive, Guid? Version);
public sealed record ReceiptSubmission(Guid OperationId, Guid CardId, string Target, string Amount, DateTime OccurredAtUtc,
    string Reference, string? Notes, long? InvoiceId, Guid? DueId);
public sealed record ReceiptReview(bool ConfirmedAgainstBank, string? Reason);

public sealed class CardTransferService(IdentityDataContext db, FinancialPostingService posting, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    public static string Digits(string text) => string.Concat(text.Select(c => c is >= '۰' and <= '۹' ? (char)('0' + c - '۰') : c is >= '٠' and <= '٩' ? (char)('0' + c - '٠') : c));
    public static string CardNumber(string text)
    {
        var number = Digits(text).Replace(" ", "").Replace("-", "");
        if (number.Length != 16 || number.Any(c => c is < '0' or > '9') || number.Distinct().Count() == 1) throw new FinancialProblem("InvalidReceivingCard");
        var sum = number.Select((c, i) => { var n = (c - '0') * (i % 2 == 0 ? 2 : 1); return n > 9 ? n - 9 : n; }).Sum();
        if (sum % 10 != 0) throw new FinancialProblem("InvalidReceivingCard");
        return number;
    }
    public async Task<ReceivingCard> SaveCardAsync(Guid? id, ReceivingCardRequest r, Guid actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(r.Holder) || r.Holder.Length > 200 || string.IsNullOrWhiteSpace(r.Bank) || r.Bank.Length > 100) throw new FinancialProblem("InvalidReceivingCard");
        var number = CardNumber(r.Number ?? "");
        var card = id.HasValue ? await db.ReceivingCards.SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw new FinancialProblem("ReceivingCardNotFound", 404) : new ReceivingCard();
        if (id.HasValue && r.Version != card.Version) throw new FinancialProblem("ReceivingCardChanged", 409);
        if (await db.ReceivingCards.AnyAsync(c => c.Id != card.Id && c.Number == number, ct)) throw new FinancialProblem("DuplicateReceivingCard", 409);
        card.Number = number; card.Holder = r.Holder.Trim(); card.Bank = r.Bank.Trim(); card.IsActive = r.IsActive;
        if (!id.HasValue) db.ReceivingCards.Add(card);
        db.SecurityAudit.Add(new() { ActorId = actor, Action = "ReceivingCardSaved", CreatedAtUtc = Now, Details = JsonSerializer.Serialize(new { cardId = card.Id, card.IsActive }) });
        await db.SaveChangesAsync(ct); return card;
    }
    public async Task<CardTransferReceipt> SubmitAsync(ReceiptSubmission r, Guid actor, byte[] image, string contentType, CancellationToken ct)
    {
        if (r.OperationId == Guid.Empty || r.Target is not ("Account" or "Invoice" or "Installment") || r.Reference is null || r.Reference.Trim().Length is < 1 or > 100 || r.Notes?.Length > 1000 || r.OccurredAtUtc.Kind != DateTimeKind.Utc || r.OccurredAtUtc > Now)
            throw new FinancialProblem("InvalidCardReceipt");
        var amount = FinancialPostingService.Amount(r.Amount ?? ""); if (amount <= 0) throw new FinancialProblem("InvalidRialAmount");
        var reference = Digits(r.Reference.Trim()).Replace(" ", "").ToUpperInvariant();
        var hash = Convert.ToHexString(SHA256.HashData(image));
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var customer = await db.Customers.SingleOrDefaultAsync(c => c.UserId == actor, ct) ?? throw new FinancialProblem("CustomerNotFound", 404);
        var replay = await db.CardTransferReceipts.SingleOrDefaultAsync(p => p.Id == r.OperationId, ct);
        if (replay is not null)
        {
            if (replay.ActorId != actor || replay.CardId != r.CardId || replay.Amount != amount || replay.Target != r.Target || replay.Reference != reference || replay.ImageHash != hash || replay.OccurredAtUtc != r.OccurredAtUtc || replay.Notes != (r.Notes ?? "").Trim() || replay.DueId != r.DueId || r.Target == "Invoice" && replay.InvoiceId != r.InvoiceId)
                throw new FinancialProblem("OperationIdConflict", 409);
            return replay;
        }
        if (await db.FinancialDocuments.AnyAsync(d => d.OperationId == r.OperationId, ct) || await db.OnlinePayments.AnyAsync(p => p.Id == r.OperationId, ct)) throw new FinancialProblem("OperationIdConflict", 409);
        var card = await db.ReceivingCards.SingleOrDefaultAsync(c => c.Id == r.CardId && c.IsActive, ct) ?? throw new FinancialProblem("ReceivingCardNotFound", 404);
        long? invoice = null; Guid? plan = null;
        if (r.Target == "Account")
        {
            if (r.InvoiceId.HasValue || r.DueId.HasValue) throw new FinancialProblem("InvalidCardReceipt");
            plan = await db.InstallmentPlans.Where(p => p.CustomerId == customer.Id && p.InvoiceId == null && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
        }
        else if (r.Target == "Invoice")
        {
            if (!r.InvoiceId.HasValue || r.DueId.HasValue || !await db.FinancialDocuments.AnyAsync(d => d.Id == r.InvoiceId && d.CustomerId == customer.Id && d.Kind == FinancialDocumentKind.Invoice && !db.FinancialDocuments.Any(x => x.ReversesDocumentId == d.Id), ct)) throw new FinancialProblem("InvoiceNotFound", 404);
            invoice = r.InvoiceId;
            plan = await db.InstallmentPlans.Where(p => p.CustomerId == customer.Id && p.InvoiceId == invoice && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)).Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct);
        }
        else
        {
            if (!r.DueId.HasValue || r.InvoiceId.HasValue) throw new FinancialProblem("InvalidCardReceipt");
            var destination = await (from due in db.InstallmentDues
                                     join p in db.InstallmentPlans on due.PlanId equals p.Id
                                     where due.Id == r.DueId && p.CustomerId == customer.Id && !db.InstallmentPlanCancellations.Any(c => c.PlanId == p.Id)
                                     select new { p.InvoiceId, p.Id }).SingleOrDefaultAsync(ct) ?? throw new FinancialProblem("InstallmentPlanNotFound", 404);
            invoice = destination.InvoiceId; plan = destination.Id;
        }
        var day = TimeZoneInfo.ConvertTimeFromUtc(r.OccurredAtUtc, TimeZoneInfo.FindSystemTimeZoneById("Asia/Tehran")).ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var key = card.Number + "|" + day + "|" + reference;
        if (await db.CardTransferReceipts.AnyAsync(p => p.Status != "Rejected" && (p.ImageHash == hash || p.TransferKey == key), ct)) throw new FinancialProblem("DuplicateCardReceipt", 409);
        var receipt = new CardTransferReceipt
        {
            Id = r.OperationId,
            ActorId = actor,
            CustomerId = customer.Id,
            CardId = card.Id,
            DestinationNumber = card.Number,
            DestinationHolder = card.Holder,
            DestinationBank = card.Bank,
            Target = r.Target,
            Amount = amount,
            OccurredAtUtc = r.OccurredAtUtc,
            SubmittedAtUtc = Now,
            Reference = reference,
            Notes = (r.Notes ?? "").Trim(),
            TransferKey = key,
            ImageHash = hash,
            InvoiceId = invoice,
            PlanId = plan,
            DueId = r.DueId
        };
        db.CardTransferReceipts.Add(receipt);
        db.ReceiptEvidence.Add(new() { ReceiptId = receipt.Id, Bytes = image, ContentType = contentType });
        db.SecurityAudit.Add(new() { ActorId = actor, Action = "CardReceiptSubmitted", CreatedAtUtc = Now, Details = JsonSerializer.Serialize(new { receiptId = receipt.Id, customerId = customer.Id }) });
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return receipt;
    }
    public async Task ReviewAsync(Guid id, ReceiptReview r, bool approve, Guid actor, CancellationToken ct)
    {
        var p = await db.CardTransferReceipts.SingleOrDefaultAsync(p => p.Id == id, ct) ?? throw new FinancialProblem("CardReceiptNotFound", 404);
        if (p.Status == (approve ? "Approved" : "Rejected")) return;
        if (p.Status != "Pending") throw new FinancialProblem("CardReceiptAlreadyReviewed", 409);
        if (r.Reason?.Length > 1000 || !approve && string.IsNullOrWhiteSpace(r.Reason) || approve && !r.ConfirmedAgainstBank) throw new FinancialProblem("ReceiptConfirmationRequired");
        if (approve && await db.CardTransferReceipts.AnyAsync(x => x.Id != p.Id && x.Status == "Approved" && (x.ConfirmedTransferKey == p.TransferKey || x.ConfirmedImageHash == p.ImageHash), ct)) throw new FinancialProblem("DuplicateCardReceipt", 409);
        p.ReviewReason = (r.Reason ?? "").Trim(); p.ReviewedAtUtc = Now; p.ReviewedBy = actor;
        if (!approve)
        {
            p.Status = "Rejected";
            db.SecurityAudit.Add(new() { ActorId = actor, Action = "CardReceiptRejected", CreatedAtUtc = Now, Details = JsonSerializer.Serialize(new { receiptId = p.Id, reason = p.ReviewReason }) });
            await db.SaveChangesAsync(ct); return;
        }
        var invoice = p.InvoiceId; var plan = p.PlanId;
        if (invoice.HasValue && await db.FinancialDocuments.AnyAsync(d => d.ReversesDocumentId == invoice, ct)) { invoice = null; plan = null; }
        if (plan.HasValue && await db.InstallmentPlanCancellations.AnyAsync(c => c.PlanId == plan, ct)) plan = null;
        var payment = new PaymentRequest(p.Id, p.CustomerId, p.OccurredAtUtc, FinancialPostingService.Money(p.Amount), invoice, "CardTransfer", p.Reference,
            "تأیید رسید کارت‌به‌کارت " + p.Id, null, plan, plan.HasValue ? p.DueId : null);
        await posting.PaymentAsync(payment, actor, ct, confirmedFunds: true, onPosted: doc =>
        {
            p.DocumentId = doc.Id; p.Status = "Approved"; p.ConfirmedTransferKey = p.TransferKey; p.ConfirmedImageHash = p.ImageHash;
            db.SecurityAudit.Add(new() { ActorId = actor, Action = "CardReceiptApproved", CreatedAtUtc = Now, Details = JsonSerializer.Serialize(new { receiptId = p.Id, documentId = doc.Id, reason = p.ReviewReason }) });
        });
    }
}
