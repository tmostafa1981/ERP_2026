# تقرير سلامة قاعدة البيانات الشامل — المرحلة الثالثة (`ERP 2026`)

**تاريخ الفحص:** 2026-12-20  
**نوع الفحص:** قراءة فقط (Read-Only) — **لم يتم تنفيذ أي تعديل أو Migration أو DDL/DML على قاعدة البيانات الفعلية.**  
**قاعدة البيانات المفحوصة:** `db_ab95d6_sewtec2026` (SQL Server `SQL1002.site4now.net`)  
**المرجع البرمجي:** `ERP.Infrastructure/Migrations/ErpDbContextModelSnapshot.cs` و`ERP.Infrastructure/Data/ErpDbContext.cs`

---

## 1. الملخص التنفيذي لقاعدة البيانات

| المؤشر | النتيجة المرصودة فعليًا | الحالة |
|---|---|---|
| إجمالي جداول المستخدم (باستثناء `__EFMigrationsHistory`) | **87** جدولًا في قاعدة البيانات الحية = **87** جدولًا في `ErpDbContextModelSnapshot.cs` | **PASS** |
| جداول بدون مفتاح أساسي (`Primary Key`) | **0** | **PASS** |
| أعمدة `decimal` ذات `scale < 4` أو `precision < 18` | **0** | **PASS** |
| عدد الـ Migrations | **31** ملفًا في الكود مقابل **30** سجلًا في `__EFMigrationsHistory` | **FAIL (Critical Drift)** |
| الـ Migration المفقودة في قاعدة البيانات الحية | `20261213112701_HardenCascadeDeleteBehavior` | **FAIL (Critical)** |
| اختلافات الأعمدة بين Snapshot وقاعدة البيانات الحية | عمود واحد زائد في قاعدة البيانات: `AspNetUsers.HasAllCompanies (bit)` + 9 فروق `Nullability` شكلية على مفاتيح جداول Identity | **NEEDS REVIEW** |
| علاقات `ON DELETE CASCADE` النشطة فعليًا في SQL Server | **33** علاقة (منها **6 علاقات خطرة** على بيانات تاريخية/مالية لم تُحَوّل بعد إلى `NO_ACTION`) + **3** علاقات `SET_NULL` | **FAIL (High)** |
| مفاتيح أجنبية غير موثوقة (`is_not_trusted = 1`) | **7** مفاتيح أجنبية (`is_disabled = 0`) | **NEEDS REVIEW** |
| أعمدة FK بدون فهرس بادئ (`leading index`) | **44** عمودًا | **NEEDS REVIEW (Perf)** |
| جداول بدون عمود `RowVersion` | **33** جدولًا (منها 6 جداول رئيسية/إعدادات قابلة للتعديل يجب إضافته إليها) | **NEEDS REVIEW** |
| قيود يومية غير متوازنة (`ABS(D-C) > 0.0001`) | **0** | **PASS** |
| سطور قيود على حسابات تجميعية (`IsGroup = 1`) | **0** | **PASS** |
| مستندات مرحّلة ذات أثر محاسبي بدون قيد | **0** | **PASS** |
| سندات مرحّلة بدون قيد | **0** | **PASS** |
| أرصدة مخزنية سالبة أو متوسط تكلفة سالب | **0** / **0** | **PASS** |
| شيكات عالقة في حالة `Status = 1 (Received)` | **6** شيكات في الفرع `3` بإجمالي **305,000.00** | **NEEDS REVIEW** |

---

## 2. انحراف الـ Migrations الحرج (`Migration Drift`)

- **عدد الـ Migrations في الكود:** `31`
- **عدد الـ Migrations المطبقة في `dbo.__EFMigrationsHistory`:** `30`
- **المفقود في قاعدة البيانات الحية:**
  - `20261213112701_HardenCascadeDeleteBehavior`

> [!CAUTION]
> بسبب عدم تطبيق هذه الـ Migration على قاعدة البيانات الحية، لا تزال **6 علاقات حذف متسلسل (`ON DELETE CASCADE`) خطرة** مفعّلة فعليًا في SQL Server رغم أن EF Core Model يضبطها على `DeleteBehavior.Restrict`:
> 1. `FK_AssetTransactions_FixedAssets_AssetId` (`AssetTransactions` → `FixedAssets`)
> 2. `FK_FiscalPeriods_FiscalYears` (`FiscalPeriods` → `FiscalYears`)
> 3. `FK_ItemSerialMovements_ItemSerialNumbers` (`ItemSerialMovements` → `ItemSerialNumbers`)
> 4. `FK_ItemUnits_Items` (`ItemUnits` → `Items`)
> 5. `FK_LandedCostAllocations_ImportShipments_ImportShipmentId` (`LandedCostAllocations` → `ImportShipments`)
> 6. `FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId` (`OutgoingCheques` → `OutgoingChequeIssues`)

أي حذف مباشر من SQL Server أو عبر أداة صيانة قد يحذف سجلات حركات أصول أو فترات محاسبية أو حركات سيريالات أو توزيعات تكلفة استيراد أو شيكات صادرة بالخطأ.

**الإجراء الموصى به (بعد موافقة المالك والنسخ الاحتياطي):** تطبيق `20261213112701_HardenCascadeDeleteBehavior` في نافذة صيانة مع التحقق المسبق من عدم وجود سجلات يتيمة.

### 2.1 عيب حرج في قابلية إعادة بناء قاعدة البيانات من الـ Migrations (`Fresh-DB Migration Failure`)
- **الاكتشاف العملي (LocalDB):** عند محاولة تشغيل `await db.Database.MigrateAsync()` على قاعدة SQL Server فارغة جديدة، **يفشل التنفيذ** عند الـ Migration رقم:
  - `20261010110743_AddDefaultPartiesAndCashAccountToTransactionType.cs:14-35`
  - الخطأ: `Microsoft.Data.SqlClient.SqlException: Cannot find the object "TransactionTypes" because it does not exist or you do not have permissions.`
- **السبب الجذري:** **لا يوجد أي `CreateTable("TransactionTypes")` في أيٍّ من الـ 31 EF Core Migration** (أُنشئ الجدول سابقًا خارج سلسلة الـ Migrations عبر SQL يدوي أو `SeedData.cs`).
- **التأثير:** يستحيل بناء بيئة CI/CD أو استعادة كوارث (DR) أو قاعدة اختبار جديدة عبر `dotnet ef database update` وحده؛ واضطرت اختبارات `SqlServerIsolatedIntegrationTests` لاستخدام `EnsureCreatedAsync()` (التي أنشأت الـ 87 جدولًا جميعها مع التحقق من وجود الـ 6 علاقات `NO_ACTION` سليمة في النموذج).

---

## 3. اختلافات الأعمدة والـ Nullability (`Snapshot vs Live DB`)

إجمالي الفروق المرصودة عبر المقارنة البرمجية بين `ErpDbContextModelSnapshot.cs` ومخطط SQL Server الحي: **10** فروق:

| الجدول | العمود | نوع الاختلاف | التفصيل | التقييم |
|---|---|---|---|---|
| `AspNetUsers` | `HasAllCompanies` | `[COL IN LIVE DB ONLY]` | عمود `bit` موجود في SQL Server الحي وغير معرّف في `ErpDbContextModelSnapshot.cs` | **High** (توثيق/مزامنة مطلوبة — إما إزالة مخطط قديم بعد التحقق أو إضافته للـ Model) |
| `AspNetRoles` | `Id` | `NULLABILITY DIFF` | `ModelNullable=True` (ناتج قراءة Regex بدون تتبع قيد `HasKey`) vs `DbNullable=False` (`nvarchar`) | شكلي (مفتاح أساسي غير قابل لـ `NULL` فعليًا) |
| `AspNetUsers` | `Id` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserLogins` | `LoginProvider` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserLogins` | `ProviderKey` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserRoles` | `RoleId` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserRoles` | `UserId` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserTokens` | `LoginProvider` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserTokens` | `Name` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |
| `AspNetUserTokens` | `UserId` | `NULLABILITY DIFF` | `ModelNullable=True` vs `DbNullable=False` (`nvarchar`) | شكلي (PK) |

---

## 4. مصفوفة المطابقة الكاملة لـ 87 جدولًا (`Entity ↔ SQL Server Table`)

جميع الجداول الـ **87** تطابق كياناتها في `ErpDbContextModelSnapshot.cs` وتحتوي على `Primary Key`.  
(`C` = عدد الأعمدة، `FK(Cas)` = عدد المفاتيح الأجنبية وبداخل القوس عدد `CASCADE`، `Ix` = عدد الفهارس، `Br` = وجود عمود `BranchId`، `RV` = وجود عمود `RowVersion`، `Rows` = عدد الصفوف الحية).

| # | جدول SQL Server | الكيان (`EF Core Entity`) | C | FK(Cas) | Ix | Br | RV | Rows | الحالة / ملاحظات |
|---|---|---|---|---|---|---|---|---|---|
| 1 | `AccountPermissions` | `AccountPermission` | 7 | 1(1) | 2 | No | No | 0 | FK غير موثوق (`is_not_trusted`)؛ بدون `BranchId` (عام) |
| 2 | `AspNetRoleClaims` | `IdentityRoleClaim<string>` | 4 | 1(1) | 2 | No | No | 0 | قياسي ASP.NET Identity |
| 3 | `AspNetRoles` | `ApplicationRole` | 12 | 0(0) | 2 | No | No | 15 | لا ينفذ `IAuditableEntity` |
| 4 | `AspNetUserClaims` | `IdentityUserClaim<string>` | 4 | 1(1) | 2 | No | No | 0 | قياسي ASP.NET Identity |
| 5 | `AspNetUserLogins` | `IdentityUserLogin<string>` | 4 | 1(1) | 2 | No | No | 0 | قياسي ASP.NET Identity |
| 6 | `AspNetUserRoles` | `IdentityUserRole<string>` | 2 | 2(2) | 2 | No | No | 32 | قياسي ASP.NET Identity |
| 7 | `AspNetUsers` | `ApplicationUser` | 28 | 0(0) | 3 | No | No | 9 | عمود زائد `HasAllCompanies (bit)`؛ لا ينفذ `IAuditableEntity` |
| 8 | `AspNetUserTokens` | `IdentityUserToken<string>` | 4 | 1(1) | 1 | No | No | 0 | قياسي ASP.NET Identity |
| 9 | `AssetCategories` | `AssetCategory` | 19 | 7(0) | 9 | Yes | Yes | 1 | `BranchId?` بدون `IMustHaveBranch`/Query Filter |
| 10 | `AssetDepreciationHistories` | `AssetDepreciationHistory` | 19 | 6(1) | 7 | Yes | No | 2 | بدون `IMustHaveBranch`/Query Filter |
| 11 | `AssetDepreciationRuns` | `AssetDepreciationRun` | 22 | 7(0) | 9 | Yes | Yes | 2 | بدون `IMustHaveBranch`/Query Filter |
| 12 | `AssetTransactions` | `AssetTransaction` | 23 | 8(1) | 9 | No | No | 3 | **CASCADE خطر** (`→ FixedAssets`) بسبب Migration مفقودة |
| 13 | `AuditLogs` | `AuditLog` | 27 | 0(0) | 11 | Yes | No | 1270 | فهارس زائدة ترفع كلفة الكتابة |
| 14 | `Banks` | `Bank` | 8 | 0(0) | 3 | No | No | 22 | جدول رئيسي قابل للتعديل بدون `RowVersion` |
| 15 | `Branches` | `Branch` | 15 | 1(0) | 3 | No | Yes | 76 | سليم (كل الفروع مرتبطة بشركات صالحة) |
| 16 | `ChequeCollections` | `ChequeCollection` | 22 | 7(0) | 8 | Yes | Yes | 16 | سليم (`IMustHaveBranch`) |
| 17 | `ChequeDepositLines` | `ChequeDepositLine` | 7 | 2(1) | 3 | No | No | 3 | تابع معزول عبر `ChequeDeposits` |
| 18 | `ChequeDeposits` | `ChequeDeposit` | 18 | 6(0) | 8 | Yes | Yes | 3 | سليم (`IMustHaveBranch`) |
| 19 | `ChequeHistories` | `ChequeHistory` | 17 | 3(1) | 4 | Yes | No | 64 | له Query Filter لكن بدون `IMustHaveBranch` |
| 20 | `ChequeReturns` | `ChequeReturn` | 24 | 8(0) | 9 | Yes | Yes | 5 | سليم (`IMustHaveBranch`) |
| 21 | `Cheques` | `Cheque` | 41 | 13(0) | 16 | Yes | Yes | 30 | **6 شيكات** عالقة في `Status = 1 (Received)` بالفرع `3` |
| 22 | `Cities` | `City` | 9 | 1(0) | 2 | No | Yes | 8 | `GovernorateId` بدون فهرس بادئ |
| 23 | `CodeSequences` | `CodeSequence` | 10 | 1(0) | 2 | Yes | No | 323 | `BranchId` بدون فهرس بادئ؛ بدون `RowVersion` (يعتمد `UPDLOCK`) |
| 24 | `Companies` | `Company` | 14 | 0(0) | 1 | No | Yes | 29 | 29 شركة شقيقة مسطحة (لا يوجد `ParentCompanyId`) |
| 25 | `CostAdjustmentRecords` | `CostAdjustmentRecord` | 21 | 7(0) | 9 | Yes | No | 22 | لا ينفذ `IAuditableEntity` |
| 26 | `CostCenters` | `CostCenter` | 10 | 1(0) | 3 | No | Yes | 0 | سليم |
| 27 | `Currencies` | `Currency` | 11 | 0(0) | 2 | No | Yes | 6 | سليم |
| 28 | `CurrencyDailyRates` | `CurrencyDailyRate` | 10 | 1(0) | 3 | No | Yes | 9 | سليم |
| 29 | `CustomerCategories` | `CustomerCategory` | 11 | 2(0) | 3 | Yes | Yes | 456 | سليم (`IMustHaveBranch`) |
| 30 | `Customers` | `Customer` | 26 | 9(0) | 5 | Yes | Yes | 4 | 5 FKs بدون فهرس بادئ؛ `SET_NULL → PartyGroups` |
| 31 | `DocumentAdjustmentLines` | `DocumentAdjustmentLine` | 17 | 4(1) | 3 | No | Yes | 9 | 2 FKs بدون فهرس بادئ |
| 32 | `DocumentAdjustments` | `DocumentAdjustment` | 16 | 2(0) | 3 | No | Yes | 1 | FK غير موثوق (`→ GLAccounts`) وبدون فهرس بادئ |
| 33 | `DocumentConversionLinks` | `DocumentConversionLink` | 6 | 2(0) | 2 | No | No | 29 | `TargetDocumentId` بدون فهرس؛ لا ينفذ `IAuditableEntity` |
| 34 | `DocumentHeaders` | `DocumentHeader` | 36 | 11(0) | 9 | Yes | Yes | 55 | 6 FKs بدون فهرس بادئ؛ تنقص فهارس استعلام عالية الحجم |
| 35 | `DocumentLineLinks` | `DocumentLineLink` | 6 | 3(0) | 2 | No | No | 57 | `ItemId` و`TargetDocumentLineId` بدون فهرس |
| 36 | `DocumentLines` | `DocumentLine` | 24 | 5(1) | 3 | No | No | 100 | 3 FKs بدون فهرس بادئ؛ تنقص فهارس تغطية |
| 37 | `DocumentLineSerials` | `DocumentLineSerial` | 4 | 2(1) | 2 | No | No | 164 | `ItemSerialNumberId` بدون فهرس بادئ |
| 38 | `Drivers` | `Driver` | 12 | 1(0) | 3 | Yes | Yes | 1 | سليم (`IMustHaveBranch`) |
| 39 | `FiscalPeriods` | `FiscalPeriod` | 13 | 1(1) | 2 | No | Yes | 12 | **CASCADE خطر** (`→ FiscalYears`) بسبب Migration مفقودة |
| 40 | `FiscalYears` | `FiscalYear` | 12 | 0(0) | 1 | No | Yes | 1 | سليم |
| 41 | `FixedAssets` | `FixedAsset` | 57 | 13(0) | 17 | Yes | Yes | 3 | سليم (`IMustHaveBranch`) |
| 42 | `GLAccounts` | `GLAccount` | 20 | 3(0) | 7 | Yes | Yes | 1255 | 3 FKs غير موثوقة (`Branches`, `Currencies`, `Parent`) |
| 43 | `Governorates` | `Governorate` | 8 | 0(0) | 2 | No | Yes | 4 | سليم |
| 44 | `ImportShipmentExpenses` | `ImportShipmentExpense` | 30 | 8(1) | 9 | Yes | Yes | 4 | سليم (`IMustHaveBranch`) |
| 45 | `ImportShipmentPurchaseOrders` | `ImportShipmentPurchaseOrder` | 5 | 2(1) | 3 | No | No | 2 | لا ينفذ `IAuditableEntity` |
| 46 | `ImportShipmentReceipts` | `ImportShipmentReceipt` | 6 | 2(1) | 3 | No | No | 2 | لا ينفذ `IAuditableEntity` |
| 47 | `ImportShipments` | `ImportShipment` | 15 | 4(0) | 6 | Yes | Yes | 2 | سليم (`IMustHaveBranch`) |
| 48 | `IncomingChequeReceipts` | `IncomingChequeReceipt` | 20 | 7(0) | 9 | Yes | Yes | 18 | سليم (`IMustHaveBranch`) |
| 49 | `ItemCostHistories` | `ItemCostHistory` | 19 | 5(0) | 6 | Yes | No | 37 | لا ينفذ `IAuditableEntity` |
| 50 | `ItemGroups` | `ItemGroup` | 9 | 1(0) | 2 | No | Yes | 7 | `ParentId` بدون فهرس بادئ |
| 51 | `Items` | `Item` | 17 | 2(0) | 4 | No | Yes | 8 | `ItemGroupId` بدون فهرس بادئ |
| 52 | `ItemSerialMovements` | `ItemSerialMovement` | 19 | 6(1) | 4 | No | No | 226 | **CASCADE خطر** (`→ ItemSerialNumbers`)؛ 4 FKs بدون فهرس |
| 53 | `ItemSerialNumbers` | `ItemSerialNumber` | 29 | 3(0) | 4 | Yes | Yes | 113 | `WarehouseId`، `InDocId`، `OutDocId` بدون فهارس |
| 54 | `ItemUnits` | `ItemUnit` | 12 | 2(1) | 2 | No | Yes | 8 | **CASCADE خطر** (`→ Items`)؛ `UnitId` بدون فهرس |
| 55 | `ItemWarehouseCosts` | `ItemWarehouseCost` | 12 | 4(0) | 5 | Yes | Yes | 5 | سليم (`IMustHaveBranch`، 0 كميات/تكلفة سالبة) |
| 56 | `JournalEntryHeaders` | `JournalEntryHeader` | 18 | 2(0) | 9 | Yes | Yes | 92 | سليم (0 قيود غير متوازنة) |
| 57 | `JournalEntryLines` | `JournalEntryLine` | 17 | 4(1) | 10 | No | No | 219 | فهارس مكررة (`IX_JournalEntryLines_Currency` + `CurrencyId`) |
| 58 | `LandedCostAllocationDetails` | `LandedCostAllocationDetail` | 8 | 3(1) | 4 | No | No | 28 | لا ينفذ `IAuditableEntity` |
| 59 | `LandedCostAllocationLines` | `LandedCostAllocationLine` | 17 | 5(1) | 6 | No | No | 10 | لا ينفذ `IAuditableEntity` |
| 60 | `LandedCostAllocations` | `LandedCostAllocation` | 23 | 4(1) | 6 | Yes | Yes | 4 | **CASCADE خطر** (`→ ImportShipments`) |
| 61 | `OutgoingChequeIssues` | `OutgoingChequeIssue` | 20 | 7(0) | 9 | Yes | Yes | 0 | سليم (`IMustHaveBranch`) |
| 62 | `OutgoingCheques` | `OutgoingCheque` | 38 | 12(1) | 14 | Yes | Yes | 0 | **CASCADE خطر** (`→ OutgoingChequeIssues`) |
| 63 | `PartyGroups` | `PartyGroup` | 9 | 1(0) | 2 | Yes | No | 9 | بدون `IMustHaveBranch`، بدون `RowVersion`، بدون `IAuditableEntity` |
| 64 | `Permissions` | `Permission` | 9 | 0(0) | 2 | No | No | 297 | لا ينفذ `IAuditableEntity` |
| 65 | `PrintProfiles` | `PrintProfile` | 13 | 0(0) | 2 | No | No | 7 | جدول قابل للتعديل بدون `RowVersion` |
| 66 | `PrintTemplates` | `PrintTemplate` | 24 | 4(0) | 8 | Yes | Yes | 5 | `BranchId?` (نطاق متعدد المستويات) |
| 67 | `RevaluationHeaders` | `RevaluationHeader` | 26 | 8(0) | 11 | Yes | Yes | 0 | **حرج:** بدون `IMustHaveBranch` أو Query Filter |
| 68 | `RevaluationLines` | `RevaluationLine` | 22 | 6(1) | 8 | Yes | No | 0 | **عالٍ:** بدون `IMustHaveBranch` أو Query Filter |
| 69 | `RolePermissions` | `RolePermission` | 5 | 1(1) | 2 | No | No | 833 | عام على الدور (بدون `BranchId`)؛ لا ينفذ `IAuditableEntity` |
| 70 | `RoleTransactionTypePermissions` | `RoleTransactionTypePermission` | 12 | 1(1) | 3 | No | No | 23 | عام على الدور (بدون `BranchId`)؛ لا ينفذ `IAuditableEntity` |
| 71 | `Salesmen` | `Salesman` | 11 | 1(0) | 2 | Yes | Yes | 2 | سليم (`IMustHaveBranch`) |
| 72 | `SystemFeedbacks` | `SystemFeedback` | 20 | 1(0) | 6 | Yes | No | 34 | بدون `IMustHaveBranch`/Query Filter؛ بدون `RowVersion` |
| 73 | `SystemSettings` | `SystemSetting` | 8 | 1(0) | 3 | No | No | 12 | جدول إعدادات قابل للتعديل بدون `RowVersion` |
| 74 | `TaxRates` | `TaxRate` | 10 | 0(0) | 2 | No | No | 3 | جدول رئيسي قابل للتعديل بدون `RowVersion` |
| 75 | `TransactionTypeAdjustments` | `TransactionTypeAdjustment` | 9 | 2(1) | 2 | No | Yes | 3 | 2 FKs غير موثوقة (`is_not_trusted`) |
| 76 | `TransactionTypeConversions` | `TransactionTypeConversion` | 7 | 2(0) | 2 | No | No | 9 | `TargetTransactionTypeId` بدون فهرس؛ لا ينفذ `IAuditableEntity` |
| 77 | `TransactionTypes` | `TransactionType` | 33 | 10(0) | 8 | Yes | Yes | 23 | 5 FKs بدون فهرس بادئ |
| 78 | `Units` | `Unit` | 8 | 0(0) | 2 | No | Yes | 5 | سليم |
| 79 | `UserBranches` | `UserBranch` | 3 | 1(1) | 2 | Yes | No | 387 | لا ينفذ `IAuditableEntity` |
| 80 | `UserPaymentMethodPermissions` | `UserPaymentMethodPermission` | 13 | 0(0) | 2 | No | Yes | 8 | عام على المستخدم (بدون `BranchId`) |
| 81 | `UserTransactionTypePermissions` | `UserTransactionTypePermission` | 12 | 2(2) | 2 | No | No | 23 | `TransactionTypeId` بدون فهرس؛ لا ينفذ `IAuditableEntity` |
| 82 | `Vehicles` | `Vehicle` | 13 | 1(0) | 4 | Yes | Yes | 1 | سليم (`IMustHaveBranch`) |
| 83 | `VendorCategories` | `VendorCategory` | 11 | 2(0) | 3 | Yes | Yes | 76 | سليم (`IMustHaveBranch`) |
| 84 | `Vendors` | `Vendor` | 25 | 8(0) | 5 | Yes | Yes | 5 | 4 FKs بدون فهرس بادئ؛ `SET_NULL → PartyGroups` |
| 85 | `VoucherHeaders` | `VoucherHeader` | 26 | 5(0) | 9 | Yes | Yes | 6 | `SET_NULL → JournalEntryHeaders` |
| 86 | `VoucherLines` | `VoucherLine` | 21 | 4(1) | 8 | No | No | 6 | تابع معزول عبر `VoucherHeaders` |
| 87 | `Warehouses` | `Warehouse` | 10 | 1(0) | 2 | Yes | Yes | 76 | سليم (`IMustHaveBranch`) |

---

## 5. علاقات `CASCADE` و`SET_NULL` في قاعدة البيانات الحية (36 علاقة)

### 5.1 العلاقات الـ 3 بنوع `SET_NULL`
- `Customers` → `PartyGroups` (`FK_Customers_PartyGroups_PartyGroupId`)
- `Vendors` → `PartyGroups` (`FK_Vendors_PartyGroups_PartyGroupId`)
- `VoucherHeaders` → `JournalEntryHeaders` (`FK_VoucherHeaders_JournalEntryHeaders_JournalEntryHeaderId`) — *تُراجع لاحقًا للتأكد من عدم فك ارتباط سند مرحّل بقيده عن طريق الخطأ.*

### 5.2 العلاقات الـ 33 بنوع `CASCADE`
- **6 علاقات خطرة (يجب تحويلها فورًا بتطبيق Migration `20261213112701_HardenCascadeDeleteBehavior`):**
  - `AssetTransactions → FixedAssets`
  - `FiscalPeriods → FiscalYears`
  - `ItemSerialMovements → ItemSerialNumbers`
  - `ItemUnits → Items`
  - `LandedCostAllocations → ImportShipments`
  - `OutgoingCheques → OutgoingChequeIssues`
- **27 علاقة أخرى (معظمها Identity أو سطور تابعة/روابط صلاحيات):**
  - Identity (6): `AspNetRoleClaims`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserRoles` (×2), `AspNetUserTokens`.
  - سطور تابعة مملوكة للرأس (13): `AssetDepreciationHistories`, `ChequeDepositLines`, `ChequeHistories`, `DocumentAdjustmentLines`, `DocumentLines`, `DocumentLineSerials`, `ImportShipmentExpenses`, `ImportShipmentPurchaseOrders`, `ImportShipmentReceipts`, `JournalEntryLines`, `LandedCostAllocationDetails`, `LandedCostAllocationLines`, `RevaluationLines`, `VoucherLines` *(14 علاقة سطور تابعة)*.
  - صلاحيات وإعدادات (7): `AccountPermissions → GLAccounts`, `RolePermissions → Permissions`, `RoleTransactionTypePermissions → TransactionTypes`, `TransactionTypeAdjustments → TransactionTypes`, `UserBranches → Branches`, `UserTransactionTypePermissions → TransactionTypes` و`AspNetUsers`.

---

## 6. المفاتيح الأجنبية غير الموثوقة (`is_not_trusted = 1`) — 7 مفاتيح

جميعها مفعّلة (`is_disabled = 0`) لكن لم يتحقق SQL Server من صحة البيانات التاريخية بعد إنشائها أو تعديلها (`WITH NOCHECK`):
1. `FK_AccountPermissions_GLAccounts_AccountId` (`AccountPermissions` → `GLAccounts`)
2. `FK_DocumentAdjustments_GLAccounts` (`DocumentAdjustments` → `GLAccounts`)
3. `FK_GLAccounts_Branches_BranchId` (`GLAccounts` → `Branches`)
4. `FK_GLAccounts_Currencies` (`GLAccounts` → `Currencies`)
5. `FK_GLAccounts_Parent` (`GLAccounts` → `GLAccounts`)
6. `FK_TransactionTypeAdjustments_DocumentAdjustments` (`TransactionTypeAdjustments` → `DocumentAdjustments`)
7. `FK_TransactionTypeAdjustments_TransactionTypes` (`TransactionTypeAdjustments` → `TransactionTypes`)

**التأثير:** يمنع محسن الاستعلامات (Query Optimizer) من الاستفادة من هذه العلاقات في خطط التنفيذ (`Join Elimination`).  
**الإجراء الموصى به (بعد موافقة المالك):**
```sql
ALTER TABLE dbo.AccountPermissions WITH CHECK CHECK CONSTRAINT FK_AccountPermissions_GLAccounts_AccountId;
ALTER TABLE dbo.DocumentAdjustments WITH CHECK CHECK CONSTRAINT FK_DocumentAdjustments_GLAccounts;
ALTER TABLE dbo.GLAccounts WITH CHECK CHECK CONSTRAINT FK_GLAccounts_Branches_BranchId;
ALTER TABLE dbo.GLAccounts WITH CHECK CHECK CONSTRAINT FK_GLAccounts_Currencies;
ALTER TABLE dbo.GLAccounts WITH CHECK CHECK CONSTRAINT FK_GLAccounts_Parent;
ALTER TABLE dbo.TransactionTypeAdjustments WITH CHECK CHECK CONSTRAINT FK_TransactionTypeAdjustments_DocumentAdjustments;
ALTER TABLE dbo.TransactionTypeAdjustments WITH CHECK CHECK CONSTRAINT FK_TransactionTypeAdjustments_TransactionTypes;
```

---

## 7. الفهارس: الأعمدة غير المفهرسة (44 FK) والفهارس المكررة/الناقصة

### 7.1 القائمة الكاملة لأعمدة FK بدون فهرس بادئ (44 عمودًا)
- **الجداول التشغيلية الأعلى أولوية (10,000 فاتورة/يوم):**
  - `DocumentHeaders`: `CashBankAccountId`, `CurrencyId`, `FiscalYearId`, `JournalEntryHeaderId`, `TransactionTypeId`, `WarehouseId`
  - `DocumentLines`: `CostCenterId`, `UnitId`, `WarehouseId`
  - `DocumentAdjustmentLines`: `DocumentAdjustmentId`, `GLAccountId`
  - `DocumentConversionLinks`: `TargetDocumentId`
  - `DocumentLineLinks`: `ItemId`, `TargetDocumentLineId`
  - `DocumentLineSerials`: `ItemSerialNumberId`
  - `ItemSerialNumbers`: `WarehouseId` (+ عمودا البحث الحرجان غير الـ FK: `InDocId`, `OutDocId`)
  - `ItemSerialMovements`: `FromBranchId`, `FromWarehouseId`, `ToBranchId`, `ToWarehouseId`
- **بقية الجداول:**
  - `Cities.GovernorateId`, `CodeSequences.BranchId`, `Customers` (`CityId`, `CurrencyId`, `CustomerCategoryId`, `GovernorateId`, `SalesmanId`), `Vendors` (`CityId`, `CurrencyId`, `GovernorateId`, `VendorCategoryId`), `DocumentAdjustments.GLAccountId`, `ItemGroups.ParentId`, `Items.ItemGroupId`, `ItemUnits.UnitId`, `PartyGroups.BranchId`, `TransactionTypeAdjustments.DocumentAdjustmentId`, `TransactionTypeConversions.TargetTransactionTypeId`, `TransactionTypes` (`BranchId`, `DefaultCreditAccountId`, `DefaultDebitAccountId`, `DefaultTaxAccountId`, `DefaultWarehouseId`), `UserTransactionTypePermissions.TransactionTypeId`.

### 7.2 فهارس مكررة / زائدة تبطئ الكتابة (Write Amplification)
- **`JournalEntryLines`**:
  - `IX_JournalEntryLines_Currency` `(CurrencyId)` و`IX_JournalEntryLines_CurrencyId` `(CurrencyId)` — **تكرار مطابق 100%**.
  - `IX_JournalEntryLines_AccountId` `(AccountId)` — مغطى كبادئ في `IX_JournalEntryLines_Account_Currency` و`IX_JournalEntryLines_Account_SubLedger`.
  - `IX_JournalEntryLines_SubLedger` `(SubLedgerType, SubLedgerId)` — مغطى كبادئ في `IX_JournalEntryLines_SubLedger_Currency`.
- **`AuditLogs`**:
  - `IX_AuditLogs_UserId` `(UserId)` — مغطى بـ `IX_AuditLogs_User_Timestamp`.
  - `IX_AuditLogs_Action` `(Action)` — مغطى بـ `IX_AuditLogs_Action_Success_Timestamp`.
  - `IX_AuditLogs_Success` `(Success)` — انتقائية منخفضة (`bit`) وتكلفة صيانة عالية عند كثرة الإدراج.

---

## 8. الجداول بدون عمود `RowVersion` (33 جدولًا)

- **جداول رئيسية/إعدادات قابلة للتعديل (يوصى بإضافة `IConcurrencyAware` / `RowVersion`):**  
  `Banks`, `TaxRates`, `SystemSettings`, `PrintProfiles`, `PartyGroups`, `SystemFeedbacks`.
- **جداول سطور تابعة/روابط/سجلات تاريخية (مقبول بدون `RowVersion` لأن التعديل يتم عبر رأس المستند أو غير قابل للتعديل):**  
  `AccountPermissions`, `AssetDepreciationHistories`, `AssetTransactions`, `AuditLogs`, `ChequeDepositLines`, `ChequeHistories`, `CodeSequences`, `CostAdjustmentRecords`, `DocumentConversionLinks`, `DocumentLineLinks`, `DocumentLines`, `DocumentLineSerials`, `ImportShipmentPurchaseOrders`, `ImportShipmentReceipts`, `ItemCostHistories`, `ItemSerialMovements`, `JournalEntryLines`, `LandedCostAllocationDetails`, `LandedCostAllocationLines`, `Permissions`, `RevaluationLines`, `RolePermissions`, `RoleTransactionTypePermissions`, `TransactionTypeConversions`, `UserBranches`, `UserTransactionTypePermissions`, `VoucherLines`.

---

## 9. نتائج فحص سلامة البيانات الحية (Read-Only Integrity Checks)

| الفحص | القيمة | التفسير |
|---|---|---|
| `UnbalancedJournalEntries` | `0` | جميع القيود متوازنة بدقة `<= 0.0001` |
| `JournalLinesOnGroupAccounts` | `0` | لا توجد قيود مباشرة على حسابات تجميعية |
| `DuplicateSourceDocumentJVs` | `1` | الزوج الوحيد هو `Type=7, DocId=1`: `43:JV-3-2026-DEP-017a (St=2)` و`44:REV-JV-3-2026-DEP-017a (St=2)` — **قيد أصلي + قيد عكسي مشروع (ليس خطأ)** |
| `PostedDocs_AccountingEffectNotNone_NullJV` | `0` | جميع المستندات المرحّلة ذات الأثر المحاسبي مرتبطة بقيود |
| `DraftOrUnpostedDocs` / `Vouchers` / `JVs` | `0` / `0` / `0` | متوافق مع سياسة الترحيل التلقائي في البيانات الحالية |
| `PostedVouchersWithoutJV` | `0` | جميع السندات المرحّلة مرتبطة بقيود |
| `CustomersWithoutFinancialAccount` / `Vendors` | `0` / `0` | جميع العملاء والموردين مرتبطون بحسابات مراقبة |
| `BranchesWithoutValidCompany` | `0` | جميع الفروع الـ 76 مرتبطة بشركات شقيقة صالحة |
| `GroupAccountsWithBranchId` | `0` | شجرة الحسابات التجميعية موحدة |
| `NegativeItemWarehouseQty` / `MovingAverageCost` / `TotalCost` | `0` / `0` / `0` | لا توجد أرصدة أو تكاليف سالبة |
| `ChequesStuckInReceivedStatus` (`Status = 1`) | **`6`** | شيكات بالفرع `3` بإجمالي **`305,000.00`** (IDs: `24` [962، 110,000]، `25` [963، 55,000]، `28` [701، 20,000]، `29` [702، 30,000]، `30` [703، 40,000]، `31` [704، 50,000]، جميعها من `IncomingChequeReceiptId = 17, 19`). أصبحت قابلة للإيداع بعد إصلاح `F-01` في الكود. |
| `DuplicateChequeInSameBranch` | `0` | لا توجد شيكات مكررة في نفس الفرع والبنك |
| `DuplicateItemCostHistoryPerDocLine` | `0` | لا يوجد تكرار حالي (رغم وجود ثغرة في الكود عند تعديل التحويل المخزني `P6-H03`) |
| `OrphanJournalLines` | `0` | لا توجد سطور قيود يتيمة |
| `DocHeadersWithBranchMismatchJV` / `Vouchers` | `0` / `0` | تطابق كامل للفرع بين المستند/السند وقيده |
| `CheckConstraintsNotTrusted` | `0` | جميع قيود `CHECK` موثوقة |
