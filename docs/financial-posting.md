# Invoices, payments and account corrections

This slice posts invoices, receipts, standalone debit/credit adjustments and document reversals against the existing account ledger. It also exposes staff/customer document lists and immutable document details. It does not import legacy data, generate installment due dates, manage returns or integrate online gateways.

## Agreed behavior

- New monetary inputs are whole Iranian rials, at most 20 digits. All monetary values and long document/customer/product IDs cross the API as strings; the browser never uses floating-point numbers for money.
- An invoice increases debt. Its product names, versions, quantities, original prices/rates, accepted prices/rates, discounts, final totals and purchaser name/mobile/address are snapshotted. Subsequent product/customer changes cannot rewrite it.
- Each invoice selects cash, weekly or monthly pricing. Installment count limits and percentage precedence reuse catalog rules. Cash invoices do not automatically record receipt of money.
- Staff may override cash price/percentage for an individual invoice line and apply an invoice-level rial or percentage discount. Overrides and nonzero discounts require a reason. Unit installment prices round half upward before multiplication by whole-unit quantity; percentage discounts round half upward once against the subtotal. Discounts cannot exceed the subtotal. A fully discounted zero-total invoice still receives a zero-value ledger entry and can be reversed.
- A receipt credits the entire payment to the customer's account. Staff explicitly select the overall account or one invoice of that customer. Invoice allocation is capped at that invoice's remaining amount; the excess remains unallocated in the overall account, paying down any other overall debt or becoming credit. There is no silent allocation of general payments to invoices.
- Standalone corrections may increase credit or debt and require a reason. Opening balances and original entries remain untouched.
- Reversing an invoice adds the opposite ledger entry and appends releases of its active receipt allocations; receipts themselves remain posted. Reversing a receipt releases its allocations and adds the opposite ledger entry. Original allocations remain in history. A reversal cannot itself be reversed, and an original document can only be reversed once.
- A replacement is a separate, explicitly linked new posting after the original is reversed, with the same customer and document kind. Only one direct replacement is permitted. If a replacement is wrong, reverse it and create the next linked replacement. Reversal and replacement are separate visible actions; unsuccessful replacement does not undo a completed reversal.
- Past and current dates are accepted; future occurrence instants are rejected. UI dates are Persian/Tehran and converted to Gregorian UTC. The immutable server recording timestamp is separate from the occurrence date. Posting order and original running-balance snapshots are retained even for backdated entries.

## Integrity, retries and audit

The source document, ledger entry, explicit allocation/release records and audit event commit in one serializable transaction. Account concurrency tokens, posting-sequence uniqueness, source-operation uniqueness and unique reversal/replacement relationships prevent lost or duplicate postings. Financial documents and allocation/release history cannot be updated/deleted through the shared EF save path. A newly posted source document must match its own newly appended account entry, customer, amount and occurrence time.

Each mutation requires a nonempty client-generated `operationId`. The stored request hash includes the operation kind, actor and typed request. A retry of the same request returns the original document ID and original post-entry balance with `replayed=true`. Reusing the operation ID with different content or actor returns HTTP 409. Authorization is checked again for retries. Concurrent conflicts return a retryable 409; no partial source document or ledger change is committed.

The UI retains its operation ID and payload across retries. If the result is uncertain after a server/network failure, it locks editing and offers a retry of the same payload. A successful form stays locked. Intentional new forms are new operations; this protection is not a business rule preventing two deliberately entered equivalent sales.

Invoice posting requires a freshly accepted server preview. Posting recalculates the quote inside its transaction and compares `quoteHash`; changed prices/rates/profile/terms require a new preview. A retry of an already posted operation still returns the original result, even if current prices have changed.

Document numbers use the database-generated shared document ID. They are unique but may have gaps after rolled-back transactions; no gapless/legal tax-invoice numbering is claimed. No additional tax/shipping charge is invented.

## Access and panel routes

- `invoices.create`: preview and post invoices, including reasoned invoice-specific price overrides.
- `payments.record`: post receipts.
- `transactions.correct`: standalone adjustments and reversals. Replacement invoice/receipt posting additionally requires its ordinary posting permission.
- `customer-accounts.view`: staff document/ledger reading. Posting without this permission returns no overall balance and does not grant document-directory access.

Operator defaults include invoice/receipt posting and account viewing, but not corrections. SuperAdmin may grant/deny the existing individual permissions. A minimal customer lookup is available to authorized financial writers without exposing account balances. Customers use owner-derived document routes and cannot select another account or post financial entries.

Panel routes: `/panel/finance`, `/panel/finance/invoices/new`, `/panel/finance/payments/new`, `/panel/finance/adjustments/new`, `/panel/finance/customers/{id}`, `/panel/finance/documents/{id}`, `/panel/my/documents`, `/panel/my/documents/{id}`. Customer profiles and statement rows link to relevant financial actions/source documents. Document details show current allocation status alongside original history. All date inputs reuse the shared Persian picker.

An invoice's outstanding **allocation** is different from the overall account balance: general receipts and standalone adjustments change the account without automatically changing invoice allocations. The panel labels this distinction explicitly.

## HTTP contracts

All mutations require authenticated permission checks, CSRF, an operation ID and UTC `occurredAtUtc`.

- `POST /api/finance/invoices/preview`: customer, lines (`productId`, positive integer `quantity`, optional `cashPriceOverride`/`percentageOverride`), `mode` (`Cash`, `Weekly`, `Monthly`), `count`, `discountKind` (`Amount`/`Percent`), `discountValue`, `reason`, optional `replacesDocumentId`. Returns the snapshot and quote hash; no ledger writes occur.
- `POST /api/finance/invoices`: same contract plus the accepted `quoteHash`.
- `POST /api/finance/payments`: positive `amount`, optional `invoiceId`, `method`, optional-empty `reference` and `reason`, optional `replacesDocumentId`. A selected invoice must belong to that customer and must not be reversed.
- `POST /api/finance/adjustments`: nonzero `signedAmount`, required `reason`, optional `replacesDocumentId`. Positive increases credit; negative increases debt.
- `POST /api/finance/reversals`: original `documentId`, same `customerId` and required reason.
- `GET /api/finance/customers?search=...`, `/api/finance/products?search=...`: bounded writer lookups.
- `GET /api/finance/customers/{id}/documents`: page size 25, optional kind and inclusive/exclusive UTC date bounds.
- `GET /api/finance/customers/{id}/invoices`: paged non-reversed invoice selection and allocation remainder.
- `GET /api/finance/documents/{id}`: staff document detail, snapshot and historical/current allocations.
- `GET /api/my/documents`, `/api/my/documents/{id}`: owner-only equivalents.

Successful writes return `id`, `operationId`, `replayed` and the original `balanceAfter` (null without account-view permission). JSON responses are non-cacheable. Existing statements include `documentId` and `recordedAtUtc` for new source-backed entries, while preserving older entries.

## Deployment and verification

Apply additive migration `20261218235652_FinancialDocuments` after stopping older app instances and taking/verifying a SQL backup. Back up uploaded catalog images separately alongside SQL. The migration adds three tables and does not rewrite existing accounts/transactions. Its downgrade refuses to drop posted financial history. Revert application code while retaining the additive schema, or restore a verified backup through a controlled recovery procedure.

Tests cover exact arithmetic, zero invoices, sign conventions, idempotency, changed-quote rejection, immutable price/profile snapshots, partial/general/extra payments, corrections, linked replacements, allocation release, ownership/permissions, large amounts, overflow rollback, source-entry integrity and backdated order. Browser tests cover preview acceptance, invalidation, uncertain-result retries, exact money, permissions, source-document links and mobile RTL. Real local SQL verification exercises two simultaneous invoice payments and retries, plus actual backup restoration into a separate synthetic database and blocked destructive downgrade. Only synthetic preview data is used; the legacy source remains untouched.
