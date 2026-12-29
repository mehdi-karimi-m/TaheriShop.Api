# Direct card transfers and receipt review

Customers can see the shop's active receiving cards and declare a card transfer for their overall account, one invoice or one installment. This works independently of PayPing availability. No actual bank transfer is performed by this feature.

## Roles and workflow

Only a SuperAdmin can add/edit/deactivate destination cards at `/panel/admin/receiving-cards`. Store only the full destination card number, holder name and bank name; never a PIN, CVV2, password or expiry. Card numbers accept Persian/Arabic digits, spaces and hyphens and must be 16 digits with a valid check digit. No real destination card is seeded; the owner must introduce their own cards through this page.

Customers use the existing `/panel/my/online-payments` page, now including direct transfer and receipt submission. Required fields: destination card, positive whole-rial amount, Persian transfer date, tracking/reference number and image. Notes are optional. Amounts above the debt are allowed; after approval their excess remains customer credit. Image types are PNG/JPEG/WebP, at most 5 MiB. Client-provided filenames and MIME declarations are not trusted.

Submission records immutable evidence and leaves all account balances unchanged. The customer sees `Pending` until a reviewer acts. Invoice and installment IDs are resolved against that customer's records; changing the browser payload cannot submit against someone else's invoice/plan. The destination number/holder/bank are snapshotted, so later card changes do not rewrite the receipt's destination.

SuperAdmins and Operators review at `/panel/finance/card-receipts`. The separate `card-receipts.review` permission is granted to Operators by default and can be overridden by the SuperAdmin. Card management remains SuperAdmin-only regardless of receipt-review overrides.

Approval requires an explicit declaration that actual funds and receipt accuracy were checked against the bank statement and the transfer has not already been manually posted. The application cannot authenticate a bank receipt image by itself. A wrong amount or invalid receipt should be rejected with a required reason; it is not silently edited. Customers can submit a corrected new receipt after rejection; the old evidence and verdict remain intact.

## Accounting integrity

Approval posts a normal `CardTransfer` payment through the existing financial posting service. The source receipt, payment document, ledger entry, invoice/installment allocations and approval verdict commit atomically. The operation ID is reused as the financial document's idempotency key. Optimistic concurrency and unique confirmed transfer/image indexes prevent repeated or concurrent approval from creating a second credit.

The entire confirmed amount credits the customer. An invoice allocation is capped at that invoice's remaining amount, and an installment allocation at the selected installment's remainder; any extra remains unallocated account credit. If the invoice is reversed or the plan stopped while the receipt awaits review, the received funds are retained in the account, preserving original attempted targets in the evidence. Previously posted financial history is not overwritten.

Repeated submission of the same operation returns its original result; changing its payload conflicts. Pending/approved duplicates are rejected by image digest or normalized destination-card/Tehran-date/reference key. After rejection the same evidence can be resubmitted under a new operation. These checks are aids, not proof of bank authenticity: an edited image or fabricated reference still requires human bank verification. Reviewed receipts and submitted images cannot be edited or deleted through the persistence context.

Approval/rejection records reviewer identity, UTC timestamp, reason and security audit events. A subsequent accounting reversal does not delete the receipt or make the same bank transfer available for another automatic approval. Use the existing audited correction/replacement workflow to fix a mistaken approval; this feature never sends a bank refund.

## Privacy and deployment

Images live in the `ReceiptEvidence` SQL table and are included in normal SQL backups. They are never published under static/media URLs. Only the submitting customer and authorized reviewers can retrieve `/api/card-receipts/{id}/image`; responses are no-store, `nosniff` and sandboxed. Receipt lists project metadata only and are paginated, rather than loading image blobs.

The additive `CardTransferReceipts` migration creates `ReceivingCards`, `CardTransferReceipts` and `ReceiptEvidence` plus their keys/indexes. Back up the database before applying it using a migration identity, then deploy the new application. Existing accounts/documents are not rewritten; the restricted application login does not need schema permissions. Home-network installation retains its existing database and accounts and does not synchronize with the live shop.
