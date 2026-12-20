# Phase one: customer accounts and visitor sales

## Agreed scope

- Rebuild customer, product, order, return, payment and account management first.
- Deliver online shopping and the Iranian payment gateway in a later release.
- Store monetary amounts in Iranian rials. Decimal precision is retained pending a separate decision about legacy fractional amounts.
- Support arbitrary payments and scheduled installments.
- Allow the administrator to allocate a payment to the customer's overall account or a specific invoice.
- Support installment plans for an invoice or the customer's overall debt.
- Correct posted financial records using additional entries while retaining the original history.
- Preserve existing balances and historical records during migration, including pre-existing discrepancies. Any reconciliation is a separate accounting decision.
- Deliver each implementation slice on a branch and pull request for review.

## Delivery order

1. Account transaction domain: record credits, debits and reversals with tests.
2. Customer management and SQL Server persistence, with authenticated administrative access before any customer data is exposed.
3. Product, invoice and return workflows connected to the account ledger.
4. Payment allocation and installment schedules using the agreed options above.
5. React administration and customer SPAs, including account statements.
6. Repeatable migration, reconciliation reports, staging acceptance and cutover rehearsal.

The public cash-price catalog uses ASP.NET Core Razor; administration and customer panels remain React SPAs. Online checkout remains a later release. Unresolved policies below must be agreed before their dependent implementation begins.

## Completed foundations

- Account domain entries, balance snapshots and append-only reversal behavior.
- Identity sign-in, optional SMS/TOTP, CAPTCHA and customizable staff permissions.
- Persian React authentication and security administration panels.
- [Customer management, SQL Server account persistence and staff/customer statements](customer-accounts.md).
- [Product/category administration, public Razor catalog and private installment quotations](product-catalog.md).
- [Invoice/receipt posting, explicit allocation, standalone corrections and linked reversals/replacements](financial-posting.md).
- [Partial returns, exact original-price credits and invoice/overall installment schedules](returns-and-installments.md).

Customer creation defaults to zero with an optional audited opening balance entered by SuperAdmin. New monetary input is integer rials; legacy precision is reviewed separately during migration. Customer deactivation blocks sign-in without deleting financial history. SMS-protected mobile changes require disabling SMS enrollment first.

The current account read model preserves posting order and original balance snapshots. Financial documents now post atomically against this model; return credits and installment schedules retain their source documents and append-only history. Imported discrepancies are not reconstructed or repaired automatically.

## Questions for subsequent slices

- The treatment of existing Membership credentials during the legacy migration.
- Grace periods or overdue penalties, if requested later. Schedule generation now follows the approved Persian weekly/monthly rules.
- Further allocation policies across unrelated debts, if requested later. Selected and oldest-due installment allocation are implemented.
- Closing/reopening financial periods, if required later. Current posting allows backdated occurrence with unchanged posting order and original balance snapshots.
- Actor identity, approval permissions and any closing of financial periods.
- Production deployment environment, persistent image storage and cutover SEO/legacy URL mapping.

## Validation and data handling

Use only synthetic values in tests and commits. Customer names, account balances, source backups, local SQL data, credentials and accountant review files belong outside this repository.

Before final migration, compare every customer balance and all source/target identifiers and financial totals; retain a separate report of accepted legacy discrepancies. Do not repair source data automatically.
