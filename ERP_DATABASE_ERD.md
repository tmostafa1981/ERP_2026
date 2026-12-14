# ERP 2026 – Database ERD & Schema Quality Audit (`ERP_DATABASE_ERD.md`)

**قاعدة البيانات الحية المفحوصة:** SQL Server (`83` جدولاً فعلياً، آخر Migration: `20261209142940_AddOutgoingVendorCheques`)  
**نموذج EF Core:** `ERP.Infrastructure/Data/ErpDbContext.cs` (`75` كياناً في `ERP.Domain/Entities`)  
**الدقة العشرية الموحدة:** جميع أعمدة `decimal` / `decimal?` مضبوطة عالمياً على `decimal(24, 8)` في `ErpDbContext.cs:2082-2094`.

---

## 1. مخطط العلاقات الأساسي (Core & Organization & Security ERD)

```mermaid
erDiagram
    Companies ||--o{ Branches : "has"
    Companies ||--o{ FiscalYears : "has"
    FiscalYears ||--o{ FiscalPeriods : "12 monthly periods (CASCADE*)"
    Branches ||--o{ UserBranches : "assigned to"
    AspNetUsers ||--o{ UserBranches : "accesses"
    AspNetRoles ||--o{ RolePermissions : "grants"
    Permissions ||--o{ RolePermissions : "mapped"
    AspNetUsers ||--o{ UserTransactionTypePermissions : "allowed"
    TransactionTypes ||--o{ UserTransactionTypePermissions : "scoped"
    AspNetUsers ||--o{ UserPaymentMethodPermissions : "allowed"
    GLAccounts ||--o{ AccountPermissions : "restricted"
```

---

## 2. مخطط الحسابات والقيود والسندات والعملات (Accounting, Vouchers & Revaluation ERD)

```mermaid
erDiagram
    GLAccounts ||--o{ GLAccounts : "ParentId hierarchy"
    Currencies ||--o{ GLAccounts : "optional CurrencyId"
    Currencies ||--o{ CurrencyDailyRates : "daily rates"
    Branches ||--o{ JournalEntryHeaders : "IMustHaveBranch"
    FiscalYears ||--o{ JournalEntryHeaders : "period check"
    JournalEntryHeaders ||--o{ JournalEntryLines : "contains (CASCADE)"
    GLAccounts ||--o{ JournalEntryLines : "AccountId (RESTRICT)"
    CostCenters ||--o{ JournalEntryLines : "optional CostCenterId"
    Currencies ||--o{ JournalEntryLines : "CurrencyId"

    Branches ||--o{ VoucherHeaders : "IMustHaveBranch"
    JournalEntryHeaders ||--o| VoucherHeaders : "JournalEntryHeaderId (SET NULL)"
    VoucherHeaders ||--o{ VoucherLines : "contains (CASCADE)"
    GLAccounts ||--o{ VoucherLines : "AccountId"

    RevaluationHeaders ||--o{ RevaluationLines : "contains (CASCADE)"
    Currencies ||--o{ RevaluationHeaders : "CurrencyId"
    Customers ||--o{ RevaluationLines : "optional CustomerId"
    Vendors ||--o{ RevaluationLines : "optional VendorId"
```

---

## 3. مخطط المستندات والمخزون والتكلفة والاعتماد المستندي (Documents, Inventory & Landed Cost ERD)

```mermaid
erDiagram
    TransactionTypes ||--o{ DocumentHeaders : "defines behavior"
    Branches ||--o{ DocumentHeaders : "IMustHaveBranch"
    Warehouses ||--o{ DocumentHeaders : "WarehouseId"
    DocumentHeaders ||--o{ DocumentLines : "contains (CASCADE)"
    DocumentHeaders ||--o{ DocumentAdjustmentLines : "adjustments (CASCADE)"
    DocumentAdjustments ||--o{ DocumentAdjustmentLines : "master (RESTRICT)"
    DocumentHeaders ||--o{ DocumentConversionLinks : "Source -> Target"
    DocumentLines ||--o{ DocumentLineLinks : "SourceLine -> TargetLine"
    DocumentLines ||--o{ DocumentLineSerials : "serials (CASCADE)"

    Items ||--o{ ItemUnits : "units (CASCADE*)"
    Items ||--o{ ItemWarehouseCosts : "moving avg per warehouse"
    Items ||--o{ ItemCostHistories : "cost ledger"
    Items ||--o{ CostAdjustmentRecords : "cost replay audit"
    Items ||--o{ ItemSerialNumbers : "serial master"
    ItemSerialNumbers ||--o{ ItemSerialMovements : "movements (CASCADE*)"

    ImportShipments ||--o{ ImportShipmentPurchaseOrders : "PO links (CASCADE)"
    ImportShipments ||--o{ ImportShipmentReceipts : "GR links (CASCADE)"
    ImportShipments ||--o{ ImportShipmentExpenses : "expenses (CASCADE)"
    ImportShipments ||--o{ LandedCostAllocations : "allocations (CASCADE*)"
    LandedCostAllocations ||--o{ LandedCostAllocationLines : "by item (CASCADE)"
    LandedCostAllocations ||--o{ LandedCostAllocationDetails : "matrix (CASCADE)"
```

---

## 4. مخطط دورة الشيكات الواردة والصادرة والأصول الثابتة (Cheques & Fixed Assets ERD)

```mermaid
erDiagram
    IncomingChequeReceipts ||--o{ Cheques : "optional receipt header"
    VoucherHeaders ||--o{ Cheques : "historical optional"
    VoucherLines ||--o| Cheques : "filtered unique IX_Cheques_VoucherLineId"
    Cheques ||--o{ ChequeHistories : "audit trail (CASCADE*)"
    ChequeDeposits ||--o{ ChequeDepositLines : "deposit lines (CASCADE)"
    Cheques ||--o{ ChequeDepositLines : "deposited"
    Cheques ||--o{ ChequeCollections : "partial/full collections"
    Cheques ||--o{ ChequeReturns : "returns + bank fees"

    OutgoingChequeIssues ||--o{ OutgoingCheques : "issued cheques (CASCADE*)"
    Banks ||--o{ OutgoingCheques : "BankId"

    AssetCategories ||--o{ FixedAssets : "category"
    FixedAssets ||--o{ AssetTransactions : "transfers/disposals (CASCADE*)"
    AssetDepreciationRuns ||--o{ AssetDepreciationHistories : "depreciation lines (CASCADE)"
```

---

## 5. تدقيق جودة قاعدة البيانات (Schema Quality Findings)

1. **التغطية العامة (`PASS`):**
   - جميع الجداول الـ **83** تمتلك Primary Key (`0` جداول بدون PK).
   - `ErpDbContextModelSnapshot.cs` متطابق مع آخر Migration في SQL Server (`20261209142940_AddOutgoingVendorCheques`).
   - الفهارس المركبة للتقارير والتنقل وفهرس `IX_Cheques_VoucherLineId` المصفى (`WHERE [VoucherLineId] IS NOT NULL`) مفعلة.
2. **علاقات `Cascade Delete` الخطرة (`NEEDS REVIEW`):**
   - توجد `32` علاقة `CASCADE` في SQL Server، منها **6 علاقات** يجب تحويلها إلى `Restrict`:
     - `ItemUnits -> Items`
     - `OutgoingCheques -> OutgoingChequeIssues`
     - `ItemSerialMovements -> ItemSerialNumbers`
     - `FiscalPeriods -> FiscalYears`
     - `AssetTransactions -> FixedAssets`
     - `LandedCostAllocations -> ImportShipments`
3. **كيانات بها `BranchId` بدون `IMustHaveBranch` أو Query Filter (`FAIL`):**
   - `AssetDepreciationRun`, `AssetDepreciationHistory`, `RevaluationHeader`, `RevaluationLine`, `PartyGroup`.
4. **مراجع متعددة الأشكال بدون Foreign Key (`NEEDS REVIEW`):**
   - `JournalEntryHeader.SourceDocumentId`، `JournalEntryLine.SubLedgerId`، `VoucherLine.SubLedgerId`، `DocumentHeader.PartyId` (تعتمد على منطق التطبيق و`SourceDocumentType`/`PartyType`).
5. **أعمدة مكررة/مهملة:**
   - `Customer.Mobile1` و`Vendor.Mobile1` مهملتان (`b.Ignore`).
   - `VoucherHeader` يحتفظ بـ `ChequeNumber` و`BankName` تاريخياً إلى جانب `VoucherLine` و`Cheque`.
6. **تجاوز الترقيم الذري (`CodeSequenceService` `UPDLOCK, ROWLOCK`):**
   - `AssetDepreciationService.cs:755-783` و`FixedAssetService.cs:1109-1138` يستخدمان ترقيماً غير ذري في الذاكرة.
