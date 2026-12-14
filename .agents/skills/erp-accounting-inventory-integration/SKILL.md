---
name: erp-accounting-inventory-integration
description: Accounting, General Ledger, Sub-Ledger, Inventory Costing, Cheque Lifecycle, and Landed Cost integration rules for ERP 2026. Use when designing or auditing journal entry posting, control accounts, multi-currency rounding, fiscal year validation, inventory valuation, or document-to-GL flows.
---

# ERP 2026 Accounting & Inventory Integration

Use this skill whenever building or auditing financial posting, inventory costing, or sub-ledger integration in **ERP 2026**.

## 1. General Ledger & Double-Entry Invariants
- **Local Balance Invariant**: Every `JournalEntryHeader` must satisfy `Sum(DebitLocal) == Sum(CreditLocal)` rounded to 4 decimal places before committing.
- **Multi-Currency Rule**: `AmountLocal = Math.Round(AmountForeign * ExchangeRate, 4)` (base currency `EGP`, `ExchangeRate = 1.0`). Accounts with a fixed `CurrencyId` must reject mismatched currency lines.
- **Fiscal Year Governance**: Block any create, edit, post, unpost, or reverse if `FiscalYear.IsClosed == true` or `TransactionDate` falls outside `[StartDate, EndDate]` of an active fiscal year.
- **Source Document Immutability**: Journal entries with `SourceDocumentType != ManualJV` must never be edited or deleted directly from Journal Entries; mutations must originate from the source document (`UniversalDocumentService`, `ChequeService`, `OutgoingChequeService`, `LandedCostService`, `CashBankVouchersController`).

## 2. Chart of Accounts & Sub-Ledger Rules
- **Group Accounts (`IsGroup == true`)**: Must have `BranchId == null` and must never receive direct journal lines. Trial Balance totals use bottom-up roll-up (`Level DESC`).
- **Control & Reconciliation Accounts**:
  - `Customer.FinancialAccountId` (default `110201`) and `Vendor.FinancialAccountId` (default `210101`).
  - If `GLAccount.IsReconciliationAccount == true`, every line must specify `SubLedgerType` and `SubLedgerId`.
  - If `GLAccount.RequiresCostCenter == true`, every line must specify a valid transactional `CostCenterId`.
- **Account Usage (`AccountUsage`)**: Respect `All`, `JournalVoucher`, `Payment`, `Receipt` restrictions.
- **Branch-Scoped GL Accounts**: `GLAccount.BranchId != null` is restricted to that branch; `BranchId` cannot be changed once posted lines exist.

## 3. Cheques, Vouchers, Inventory & Landed Cost
- **Incoming & Outgoing Cheques**:
  - Receipt/Payment vouchers exclude `VoucherPaymentMethod.Cheque` for new entries; cheques flow through `IncomingChequeReceipt` (`11010301` portfolio -> `11010302` under collection -> bank/cash) and `OutgoingChequeIssue` (`210103` notes payable -> bank).
  - Never double-credit a customer on cheque collection; customer balance is credited upon cheque receipt.
- **Inventory & Landed Cost**:
  - Maintain `DocumentLine` -> `ItemCostHistory` / `CostAdjustmentRecord` links; update lines in-place when editing documents so cost links remain intact.
  - Ensure `DocumentAdjustmentLine` amounts (`Amount` in document currency, `AmountLocal` in base currency) keep generated journal entries balanced.
