# PayPing online payments

## Scope and policy

Authenticated, active customers can pay the full outstanding amount of their own invoice or installment, or choose a positive whole-rial amount up to their current overall debt. There is no guest checkout, shopping cart, credit financing, automatic card debit or online refund in this change. Merchant-funded fees are required: the amount collected from the customer must equal the requested principal. Gateway fees never reduce the customer's credited payment amount.

The gateway is **disabled by default**. The home-network preview can display the new screens without making bank transactions. Test doubles are registered only in tests; no simulated successful payment endpoint is shipped.

The application always uses **rials** and currently caps a single online payment at 2,147,483,647 rials. PayPing documentation is internally inconsistent: its introduction says all service amounts are tomans while its v3 report schema labels an amount as rials. Therefore both `AmountUnit` (create/verify) and `ReportAmountUnit` must be explicitly confirmed with PayPing before live activation; both default to unset. The adapter converts between confirmed wire units and rials with checked arithmetic. If the confirmed request unit is Toman, an amount not divisible by ten is rejected before creating a gateway attempt; no rounding occurs. Fractional legacy balances are preserved; they cannot be silently rounded into a new online payment.

## Activation after merchant onboarding

Create and activate the merchant account in PayPing, confirm current fee/tax/settlement terms and configure the merchant-funded fee policy. Obtain the private bearer Access Token from its developer console. Register the real public HTTPS callback domain and any required server IPs with PayPing. The LAN training address is not a substitute for an approved live domain.

Set the following through private environment variables or a secret store outside Git:

```text
OnlinePayments__Enabled=true
OnlinePayments__Provider=PayPing
OnlinePayments__AmountUnit=CONFIRM_Rial_OR_Toman
OnlinePayments__ReportAmountUnit=CONFIRM_Rial_OR_Toman
OnlinePayments__AccessToken=YOUR_PRIVATE_TOKEN
OnlinePayments__PublicBaseUrl=https://taherishop.com
```

For `deploy/home/compose.yaml`, the corresponding optional private Compose variables are `TAHERI_PAYPING_ENABLED`, `TAHERI_PAYPING_TOKEN` `TAHERI_PAYPING_PUBLIC_BASE_URL`, `TAHERI_PAYPING_AMOUNT_UNIT` and `TAHERI_PAYPING_REPORT_AMOUNT_UNIT`. Leave the first false while the merchant account is unavailable. Never paste the token into chat, commit it, embed it in React or expose it in browser requests. Restart the web service after changing settings. Enabled configuration with a missing token, unconfirmed currency units or non-HTTPS base URL fails validation.

The migration `OnlinePayments` creates a new table and indexes; it does not rewrite existing financial records. Back up SQL and persistent state first, apply the migration with a separate migration/admin identity, then deploy the web image. The application's restricted database login does not need schema permissions.

## Payment lifecycle

A customer-generated operation UUID is persisted before requesting a payment code. Retrying the same operation returns the existing attempt without another gateway create call. Only one unresolved online attempt per customer is allowed, enforced by a filtered unique index and serializable validation. A timeout creating a payment leaves `NeedsReview`; it does not invent a failure or automatically send a fresh charge request. Staff can recover it using the provider's payment code from their dashboard.

PayPing POSTs a form containing JSON `data` to `/payments/payping/callback`. This callback is deliberately anonymous and antiforgery-exempt; customer actions still require authentication, ownership, CSRF and rate limiting. The callback never trusts its claimed status or amount to credit an account. The application obtains an authenticated report and Verify result, matching the payment code, reference, client operation ID, amount and zero payer fee.

HTTP 202/502 verification remains pending. HTTP 409 is accepted only with metadata code 110 and the returned receipt details, which are validated exactly like an initial success. Missing optional VAT is retained as unknown, not silently reported as a known zero. Tokens, full card numbers and provider response bodies are not logged or stored.

A receipt, its account entry, invoice/installment allocations and completion of the online attempt commit in one transaction. Repeated callbacks, worker passes or browser checks cannot post another receipt. Disabling new payments does not stop reconciliation of existing attempts while a token remains configured. Reconciliation checks run every 20 seconds and survive application restarts. They also recover a lost browser callback using the provider's report API.

If another payment, return or correction changes the debt while the gateway is open, already-received money must still be recorded. Valid original invoice/plan targets are used; a reversed invoice or stopped plan falls back to an unallocated account credit, with the original attempted targets retained. A resulting overpayment remains customer credit. The system never rewrites an existing financial document to hide this change.

An unpaid payment link is never expired only in our database: it could still accept money. Cancellation releases the reservation only after PayPing confirms deletion (HTTP 204); an authenticated report of a failed or returned payment also releases it. A later callback is still verified even for a previously failed attempt, so legitimately received money cannot disappear. Failed or ambiguous cancellation keeps the payment unresolved. Creating a request, manually reconciling and posting its receipt are auditable. Verified financial reversals remain accounting corrections and do not initiate an automatic bank refund.

## Screens and operations

Customers use `/panel/my/online-payments` and can choose account, invoice or installment payment. They see prior attempts, continue the same pending gateway link, check its result or cancel an unpaid link. Invoice selection is paged. After a cross-site callback, they may need to sign in again before viewing their private result.

Staff with `payments.record` use `/panel/finance/online-payments` to inspect recent attempts and reconcile them, supplying a provider payment code if creation's result was unknown. Unknown outcomes must be resolved from PayPing records before a new attempt is allowed. Do not manually record the same bank payment as an unrelated cash deposit. The screen currently displays the latest 100 staff attempts / 50 customer attempts; an individual customer receipt remains accessible by its result URL and in the permanent account documents.

A complete live smoke test remains required after obtaining credentials: a small successful payment, cancellation, browser-close recovery, fee verification and settlement reconciliation. Automated tests use isolated SQLite accounts and a fake HTTP gateway; they do not prove merchant activation or bank settlement.

## Official protocol reference

Reviewed 2026-12-29: [PayPing API documentation](https://docs.payping.ir/) and its linked [OpenAPI specification](https://statics.payping.ir/openapi.json). Implemented endpoints: `POST /v3/pay`, `GET /v3/report/{paymentCode}`, `POST /v3/pay/verify`, `DELETE /v3/pay` and the fixed `https://api.payping.ir/v3/pay/start/{paymentCode}` browser redirect.
