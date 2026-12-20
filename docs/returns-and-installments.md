# Returns and installment schedules

## Agreed behavior

Returns reference immutable invoice line indexes and may cover all or part of the sold quantity. The accepted invoice prices, installment price increase and invoice discount determine the credit; current catalog prices are never used. A return credits the customer's ledger and does not automatically pay cash out. A physical refund must be recorded separately and must not be confused with the return credit.

The invoice discount is allocated proportionally across lines using cumulative half-up rounding. Each partial return uses the difference between cumulative returned values. Consequently, splitting a return into several documents cannot change the total credit, and a complete return equals the accepted net invoice total exactly, including large integer rial amounts and fully discounted invoices. Returning more than the remaining quantity is rejected atomically.

When a return reduces the invoice below its active payment allocations, the original allocations remain in history. Release entries and, where needed, smaller replacement allocations free only the excess. Payments stay in the customer's account. Reversing an invoice requires reversing its active returns first. Return reversals proceed from the latest active return backwards to preserve cumulative rounding; they restore debt but never silently reassign previously released payments.

## Plans and payments

A plan schedules existing debt and never posts another ledger entry or applies a second price increase. A customer may have one overall-account plan or separate invoice plans; overlapping coverage is rejected. Invoice principal is its net amount after active returns and explicit active receipt allocations. Overall principal is the current debit account balance. Historical fractional balances are preserved; scheduling them requires a separate migration/accounting decision rather than silent rounding.

Staff choose the first due date through the shared Persian date picker. The API receives Gregorian UTC, and SQL stores UTC. Weekly dates advance seven Tehran calendar days. Monthly dates retain the original Persian day, clamp to a shorter month's last day, then restore the original day when possible. Configured weekly/monthly count limits apply. Amounts are whole rials: equal integer portions and the division remainder in the final installment.

A receipt may target a selected installment or automatically fill the oldest unpaid due dates of the selected plan. Invoice-plan receipts must target that invoice; overall-plan receipts target the overall account. Amounts beyond the selected due(s) remain customer credit/unallocated receipt value according to the existing posting rules. Installment allocations annotate the receipt and never post money twice. Reversing a receipt removes its effective paid amount while retaining its allocation and document history.

Returns, corrections and document reversals stop affected plans with an immutable reason. Staff create a new plan for the new remaining debt; previous payments remain in the account. Manual cancellation also retains all due dates and payment links. Customers can view only their own plans, due dates, paid/remaining amounts and past-due status. No late fee is posted.

## Permissions and integrity

`returns.manage` controls return posting; `installments.manage` controls plan creation/cancellation. The existing account-view permission controls staff financial reads. Existing operator defaults remain unchanged; SuperAdmin may explicitly grant management permissions. Customers have read-only access to their own schedules.

Posting and plan mutations use serializable database transactions. A return uses the existing operation-ID/request-hash protection. Plan IDs are operation IDs, and retries must match the original customer, actor, scope, dates, period, count and reason. Browser forms preserve the same request after an uncertain network result. History is append-only, with restricted foreign keys and storage guards.

Migration `20261220013450_ReturnsAndInstallmentPlans` adds plan, due, cancellation and installment-allocation tables. It does not update existing financial documents or account transactions. SQL Server rollback refuses to remove this feature after plan or return history exists; restore a verified backup instead.

## Validation

Domain tests cover exact return/discount rounding, quantity limits, integer installment division and Persian monthly/weekly dates. API tests cover atomic posting, excess allocation release, retries, plan overlap, payment selection, automatic plan cancellation, permissions, customer isolation and immutable history. Browser tests cover return input, Persian-to-UTC plan submission and customer schedule display. SQL Server migration checks run against an isolated restored synthetic database, with a verified pre-migration backup.
