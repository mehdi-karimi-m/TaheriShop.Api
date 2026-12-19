# Customer management and statements

## Delivered behavior

The React panel now includes a customer directory, server-side name/username/mobile/customer-ID search, active/inactive and balance-status filters, profile details/editing, activation controls, account summaries and paged financial statements. Customers see their own account through a separate authenticated owner endpoint.

Confirmed decisions:

- Only SuperAdmin creates customer login accounts. Creation atomically provisions the Identity user, Customer role, customer record and financial account. The existing administrator user-creation endpoint also provisions a zero-balance account when its role is Customer.
- New customers default to zero. SuperAdmin may enter an opening debt or credit at creation; a nonzero opening requires an audit reason. Opening balances cannot subsequently be overwritten.
- New amounts are integer Iranian rials. Opening input accepts a signed decimal **string**, with a maximum magnitude of `99999999999999999999`. Positive balances represent customer credit; negative balances represent customer debt; zero is settled.
- Profile editing and activation changes require a reason and the last-read version. Stale edits are rejected. There is no customer/account deletion endpoint.
- Inactive customers cannot sign in; existing sessions are invalidated. Their financial records remain readable by permitted staff. Reactivation rotates the security stamp again so old sessions do not revive.
- A mobile change is blocked while SMS two-factor authentication is enabled. After it is disabled, changing the number clears confirmation and invalidates prior sessions; the new number must be proven when SMS is enrolled again.

## Access boundaries

`customer-accounts.view` allows staff account/statement access and directory/profile reading. `customers.manage` allows profile editing and activation controls. An operator granted profile management without financial viewing may read profiles, but receives no balance/status/opening-reason data and cannot use financial filters or statement endpoints. Creation remains SuperAdmin-only even if an operator has profile-management permission.

Customer-role users can read `/api/my/account` and `/api/my/statement`. Their customer record is derived from the authenticated user ID, never a request-supplied ID. They cannot enumerate the staff directory or read another customer's account through staff routes. React navigation is supplemental; the server enforces each boundary with fresh permissions.

New invoice, receipt and correction entries link to their immutable source document and expose recording time separately from occurrence time. See [financial posting](financial-posting.md).

## HTTP routes

- `GET /api/customers?page=1&search=...&status=all&balanceStatus=all`: paged directory. Status values are `all`, `active`, `inactive`; balance filters are `all`, `debtor`, `creditor`, `settled`.
- `POST /api/customers`: `userName`, `password`, `profile`, `openingBalance` (default string `"0"`), optional `openingBalanceReason`.
- `GET /api/customers/{id}`: profile, activity, version and creation metadata.
- `PUT /api/customers/{id}`: `profile`, `version`, `reason`.
- `PUT /api/customers/{id}/status`: `isActive`, `version`, `reason`.
- `GET /api/customers/{id}/account` and `GET /api/customers/{id}/statement`: permitted staff financial views.
- `GET /api/my/account` and `GET /api/my/statement`: customer-owned views.

All mutations require the established CSRF protocol. All customer responses are no-store. Financial values and long financial IDs are serialized as strings to prevent JavaScript floating-point truncation.

Statement query options are `page`, optional UTC `fromUtc` (inclusive) and `untilUtc` (exclusive). The UI accepts Persian dates using the shared calendar picker or typed Persian/Arabic/Latin digits. It converts the start of the selected Tehran day to the inclusive UTC boundary and the start of the following Tehran day to the exclusive end boundary, including historical DST changes. Display uses the Persian calendar in Asia/Tehran, independently of the browser timezone. SQL storage remains Gregorian UTC; no existing records are rewritten. See [Persian date handling](persian-dates.md).

Statements preserve posting sequence, even if a later-posted entry has an earlier occurrence date. Original `BalanceAfter` snapshots and reversal links remain visible. Date filters never recompute historical snapshots or the current balance. Filtered credit/debit totals cover all matching pages, not only the 50 displayed rows. Opening balance is a distinct starting amount, not a fabricated transaction. Statement reads use a serializable transaction for a consistent balance/history snapshot.

## Persistence and migration

`CustomerAccounts` adds `Customers`, `Accounts` and `AccountTransactions` to the new application's database. Customer records link to Identity through a unique user ID; every customer has one account. Foreign keys restrict destructive deletes. Posting sequence and reversal links have uniqueness constraints. EF saves reject values outside exact storage range/scale instead of rounding, and reject changes/deletion of posted entries and opening balances, and require matching appended transactions for balance updates. A concurrency token plus sequence uniqueness rejects competing account writes without changing the saved balance. Database-generated IDs are resolved in new account events after save; no event publication/outbox is included yet.

The migration creates zero-balance financial records only for Customer-role users **already in this new application**. It does not read or migrate the legacy WebForms database. Reapplying the migration does not duplicate accounts. A SQL Server downgrade is blocked when customer records exist, so ordinary migration rollback cannot silently drop financial data.

Storage is `decimal(28,8)` to avoid reducing the existing decimal domain model's capability; new opening input is strictly integer-only. No legacy fractional value has been imported. The later legacy migration must inspect source precision and reconcile every value; values outside the target range/scale must block import for review, never be rounded silently.

Stop old application instances before this schema upgrade so they cannot create unprovisioned customer logins during the transition. Start the new version after the migration completes. Apply the reviewed migration explicitly using the command in [authentication.md](authentication.md). Back up the target database before an actual deployment. Only independent local synthetic databases were updated during development. The legacy backup and original website remain untouched.

## Validation and scope

All 111 .NET tests and 22 Chrome browser tests passed. Coverage includes atomic customer creation, required reasons, unique mobiles, integer/large amounts, owner isolation, independent permissions, stale versions, deactivation/reactivation, SMS-protected mobile changes, posting order, reversal snapshots, filtered totals/pagination, append-only saves, write conflicts and generated event identities. SQL Server checks verify zero-balance provisioning of pre-existing new-application customers, repeated migration, and a blocked destructive downgrade. The local real SQL Server API was exercised through normal CAPTCHA/password login, synthetic customer creation, search, summary and statement reads.

This slice reads statements and permits an initial opening balance. Invoice/payment posting, returns, installment schedules and correction APIs remain the next financial workflow slices. Legacy customer/account history is not imported in this PR. Tests use synthetic financial entries; the local demonstration customer starts at zero and has no invented transaction history.
