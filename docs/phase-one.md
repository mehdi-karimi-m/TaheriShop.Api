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

The public storefront and rendering strategy will be reviewed before the online-sales release. Unresolved policies below must be agreed before their dependent implementation begins.

## Current slice: account transaction domain

`Account` keeps its starting balance and an append-only collection of newly posted entries. Positive amounts increase the customer's credit/reduce debt; negative amounts increase debt, matching the existing deposit behavior. All amounts are rials.

Each posting requires a non-empty transaction ID and caller-supplied timestamp. Reusing an ID in the same account is rejected without changing its state. Entries preserve the balance immediately after posting. Entry order is posting order; the supplied timestamp does not reorder history.

Reversal appends an opposite entry linked to the original and requires a reason. The original amount and balance snapshot stay intact. A transaction can be reversed once; reversal entries themselves cannot be reversed. A replacement is a new transaction. The application/persistence slice must make reversal plus replacement atomic before offering correction through an API.

An opening balance is an explicit starting point, not a reconstruction of imported history. This does not yet implement historical migration or decide how imported discrepancies are represented in the final ledger.

`Deposit` now requires a transaction ID and timestamp. There are no production API consumers in this repository; unit-test callers are updated. `AccountTransactionPosted` carries the resulting balance for application integration.

This slice has no HTTP endpoints, EF mapping or database migrations. Cross-request deduplication, concurrency, operator audit identity and correction atomicity must be enforced in the application and database layers before deployment.

## Questions for subsequent slices

- Administrative and customer sign-in method and the treatment of existing Membership credentials.
- Whether installment schedules include interest, fees, grace periods or overdue penalties.
- Partial installment payments, excess payments and allocation order across multiple debts.
- Whether backdated entries affect only reports or require a controlled financial-period workflow.
- Actor identity, approval permissions and any closing of financial periods.
- React tooling, design direction and deployment environment.

## Validation and data handling

Use only synthetic values in tests and commits. Customer names, account balances, source backups, local SQL data, credentials and accountant review files belong outside this repository.

Before final migration, compare every customer balance and all source/target identifiers and financial totals; retain a separate report of accepted legacy discrepancies. Do not repair source data automatically.
