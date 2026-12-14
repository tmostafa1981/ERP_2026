# ERP 2026 – Post-Audit Analysis & Master Implementation Roadmap (`ERP_MASTER_IMPLEMENTATION_ROADMAP.md`)

**تاريخ الإعداد:** 2026-12-13  
**المرجع الأساسي:** [ERP_PROJECT_CONTEXT.md](file:///o:/Tamer/ERP_2026/ERP/ERP_PROJECT_CONTEXT.md) + تقارير الفحص الخمسة + التحقق المباشر من الكود وSQL Server.  
**الالتزام:** خطة تنفيذ مرحلية واقعية **دون أي تعديل على الكود أو قاعدة البيانات** بانتظار الموافقة على المرحلة الأولى.

---

## 1. التحقق المباشر من نتائج الفحص (Confirmed vs. Potential / Test Drift)

تم فحص كل نتيجة مرصودة مباشرة في الكود المصدري وقاعدة البيانات الحية لتجنب الاعتماد الأعمى أو اعتبار `NOT TESTED` مشكلة مؤكدة:

| المعرف | المشكلة | حالة التحقق من الكود وDB | التصنيف الواقعي | الأولوية |
|---|---|---|---|---|
| **M-01** | انقطاع دورة الشيك المستلم عن الإيداع (`Received = 1` مقابل `InPortfolio = 2`) | **مؤكدة 100%:** `ChequeService.cs:1647` ينشئ الشيك بحالة `Received`، و`DepositChequesAsync` (`L449`) يشترط `InPortfolio`، وتوجد فعلاً شيكات بحالة `Status = 1` في جدول `Cheques` بقاعدة البيانات الحية. | **مشكلة مؤكدة** | **P0** |
| **M-02** | ثغرات عزل الفروع (`BranchId` Tampering) في نقاط البحث والتقارير وAPI | **مؤكدة 100%:** `LookupController.cs:41-45, 104-108`، `LookupService.cs:810+`، `AccountsController.cs:1116`، `CustomerController.cs:1554`، `VendorController.cs:1412`، `ReportsController.cs:94,137` (`IgnoreQueryFilters`)، `DocumentsController.cs:915` تقبل `branchId` من الطلب دون تحقق `CanAccessBranch` أو تتجاوز فرع الجلسة النشطة. | **مشكلة مؤكدة** | **P0** |
| **M-03** | تجاوز إغلاق الفترة الشهرية (`FiscalPeriod.IsClosed`) في السندات وإعادة احتساب التكلفة | **مؤكدة 100%:** `CashBankVouchersController.cs:1301, 1544` يفحص `FiscalYear.IsClosed` فقط دون `ValidateDatePeriodAsync`؛ و`InventoryCostingService.cs:777, 1140` يعدل `JournalEntryHeader` في الفترات المغلقة؛ و`LandedCostService.cs:1005-1014` لا يوقف التنفيذ إذا كانت كل الفترات مغلقة. | **مشكلة مؤكدة** | **P0** |
| **M-04** | فقدان التكلفة التاريخية عند تحويل فاتورة البيع إلى مرتجع | **مؤكدة 100%:** `DocumentConversionService.cs:409` يستدعي `CreateDocumentAsync(..., postImmediately: false)` والتي ترحّل فوراً قبل إنشاء `DocumentLineLinks` في `L444`. | **مشكلة مؤكدة** | **P1** |
| **M-05** | غياب `[HasPermission]` و`[ValidateAntiForgeryToken]` في عدة نقاط Controller/AJAX | **مؤكدة 100%:** `DocumentsController` (كل الإجراءات عدا `QuickFullReturn`)، `LookupController`، `LookupsController`، `SerialNumbersController`، `SystemFeedbackController` تفتقر لـ `[HasPermission]`؛ ونقاط `LoadTableData` وAPI POST تفتقر لـ `[ValidateAntiForgeryToken]`. *(ملاحظة: بعضها يتحقق داخلياً في الخدمة، وبعضها لا يتحقق إطلاقاً)*. | **مشكلة مؤكدة** | **P1** (أو **P2** لنقاط الـ Lookup المقيدة بالفرع) |
| **M-06** | مخاطر التزامن وفروق التقريب المحاسبي (`0.005m` / `0.0001m`) | **احتمال / خلل شروط حدية مؤكد كودياً:** `UniversalDocumentService.PostDocumentAsync` (`L1460-1623`) بلا `BeginTransactionAsync`/`UPDLOCK`، وتسامح `0.005m` (`L3522`) بلا سطر تسوية؛ و`CashBankVouchersController` قد يولد فرق `0.0001` في تعدد العملات. في قاعدة البيانات الحية حالياً **0 قيود غير متوازنة**. | **احتمال مرتفع / يحتاج تحصين** | **P1** |
| **M-07** | فشل 4 اختبارات وحدة في `ERP.Tests.Unit` (`314/321` ناجح) | **مؤكدة:** `PaymentMethodPermissionTests` (توقع 4 وسائل بدل 5 بعد `BankDeposit`) و`MasterDataTests.Branch_BranchCode` (الكنترولر أصبح يولد الكود تلقائياً) هي **اختبارات قديمة**؛ أما `SerialNumberManagementTests:699` فسببها فلتر الفرع عند إعادة شراء سيريال في فرع آخر. | **مؤكدة (انحراف اختبار + خلل فلتر فرع)** | **P1** |
| **M-08** | قصور `OutgoingChequeService.ClearChequeAsync` و`LandedCostService.SaveExpenseAsync` | **احتمال / نقص تحقق:** `ClearChequeAsync` لا يفحص عملة حساب أوراق الدفع المقيدة؛ و`SaveExpenseAsync` لا تمنع التعديل بعد الاعتماد. | **مشكلة مؤكدة بالمنطق** | **P2** |
| **M-09** | 5 كيانات بها `BranchId` بدون `IMustHaveBranch`/Filter + 6 علاقات `Cascade Delete` خطرة | **مؤكدة في `ErpDbContext`:** منها `RevaluationHeader`/`AssetDepreciationRun` (مقصودة أحياناً على مستوى الشركة/الفرع) و6 علاقات `Cascade` (`ItemUnit`, `OutgoingCheque`, `ItemSerialMovement`, `FiscalPeriod`, `AssetTransaction`, `LandedCostAllocation`). | **تحصين معماري** | **P2** |
| **M-10** | ترقيم غير ذري في الأصول والإهلاك + استعلامات N+1 + تحميل `ViewBag` كامل بدل `erp-lookup.js` | **مؤكدة في الكود:** `AssetDepreciationService:755`، `FixedAssetService:1109`، `DocumentConversionService:110,288,458,490`، `UniversalDocumentService:254`، و`DocumentsController.Edit` / `FixedAssetsController`. | **تحسين أداء وجودة** | **P3** |
| **M-11** | اختبارات Playwright E2E (`ERP.Tests.E2E`) | **لم تُشغَّل (`NOT TESTED`)** — لا تُصنَّف كمشكلة مؤكدة حتى تشغيلها فعلياً. | **NOT TESTED** | **—** |

---

## 2. تحليل الترابط والتأثير المتبادل (Cross-Module Dependency Analysis)

| المشكلة | الموديول الأساسي | الموديولات المتأثرة | الجداول / العلاقات المرتبطة | الخدمات / Controllers / Views | الأثر على البيانات الحالية | الأثر المحاسبي والمخزني | الاختبارات المطلوبة |
|---|---|---|---|---|---|---|---|
| **M-01** | `Cheques` | `Reports`, `CashBankVouchers` | `Cheques`, `ChequeHistories`, `IncomingChequeReceipts`, `ChequeDeposits` | `ChequeService.cs`, `ChequesController.cs` | وجود شيك واحد (`Status=1`) يحتاج معالجة/تحديث أو إيداع | تمكين الترحيل من حافظة الشيكات `11010301` إلى `11010302` | `ChequeLifecycleTests`, `ChequeLifecycleE2ETests` |
| **M-02** | `Lookups`, `Reports` | `Documents`, `JournalEntries`, `CashBankVouchers`, `Customer`, `Vendor` | `Customers`, `Vendors`, `GLAccounts`, `Warehouses`, `Salesmen`, `Cheques` | `LookupController`, `LookupsController`, `LookupService`, `ReportsController`, `Sales/Purchase/InventoryReportsController`, `erp-lookup.js` | لا يغير البيانات المخزنة | يمنع تسريب أرصدة وبيانات فروع أخرى | `BranchIsolationTests` + E2E تبديل الفرع |
| **M-03** | `FiscalYears`, `CashBankVouchers`, `InventoryCosting`, `LandedCost` | `Accounting`, `Documents` | `FiscalPeriods`, `VoucherHeaders`, `JournalEntryHeaders`, `CostAdjustmentRecords`, `LandedCostAllocations` | `CashBankVouchersController`, `FiscalPeriodService`, `InventoryCostingService`, `LandedCostService` | يحافظ على ثبات قيود الفترات المغلقة التاريخية | يمنع تغيير ميزان المراجعة والقوائم المالية المعتمدة | `FiscalPeriodAndDocumentDeletionTests` + E2E |
| **M-04** | `DocumentConversion`, `Documents` | `InventoryCosting`, `Sales`, `Accounting` | `DocumentHeaders`, `DocumentLines`, `DocumentLineLinks`, `ItemCostHistories` | `DocumentConversionService`, `UniversalDocumentService`, `InventoryCostingService` | لا يمس المرتجعات القديمة تلقائياً | يصحح تكلفة المرتجع (Inventory/COGS) عند التحويل | اختبار وحدة وتكامل لتحويل الفاتورة لمرتجع |
| **M-05** | جميع الـ Controllers | واجهات AJAX وDataTables | `Permissions`, `RolePermissions`, `UserTransactionTypePermissions` | `DocumentsController`, `LookupController`, `LookupsController`, `SerialNumbersController`, `SystemFeedbackController`, Razor JS | لا يمس البيانات | حماية الخادم من CSRF وتجاوز الصلاحيات | `PermissionAttributeTests` + E2E صلاحيات |
| **M-06** | `Documents`, `CashBankVouchers`, `CurrencyRevaluations` | `Accounting` | `JournalEntryHeaders`, `JournalEntryLines`, `DocumentHeaders`, `VoucherHeaders` | `UniversalDocumentService`, `CashBankVouchersController`, `ForeignCurrencyRevaluationService` | لا يمس القيود المتوازنة الحالية | يضمن `DebitLocal == CreditLocal` تماماً ومنع القيد المزدوج | `ConcurrencyTests` + `CurrencyRateServiceTests` |
| **M-07** | `ERP.Tests.Unit`, `SerialNumbers`, `Branches` | `PaymentMethodPermissions` | `ItemSerialNumbers`, `Branches`, `UserPaymentMethodPermissions` | `SerialNumberService`, `BranchController`, `PaymentMethodPermissionService` | لا يمس بيانات الإنتاج | التحقق من إعادة شراء سيريال عبر الفروع | `dotnet test ERP.Tests.Unit -c Release` |
| **M-08** | `OutgoingCheques`, `LandedCost` | `Accounting`, `InventoryCosting` | `OutgoingCheques`, `ImportShipmentExpenses`, `LandedCostAllocations` | `OutgoingChequeService`, `LandedCostService` | يمنع تعديل مصاريف شحنة معتمدة | يمنع فشل ترحيل شيك صادر بعملة أجنبية | `OutgoingChequeTests`, `LandedCostE2ETests` |
| **M-09 / M-10** | `ErpDbContext`, `FixedAssets`, `DocumentConversion` | `Documents`, `Reports` | `ErpDbContext`, `CodeSequences`, `DocumentConversionLinks`, `ItemSerialNumbers` | `ErpDbContext`, `FixedAssetService`, `AssetDepreciationService`, `DocumentConversionService`, `DocumentsController.Edit` | يحتاج Migration مستقبلية فقط لعلاقات `Restrict` (دون حذف جداول) | حماية التاريخ المحاسبي ومنع بطء القوائم الكبيرة | `ConcurrencyTests` + اختبارات أداء البحث |

---

## 3. خارطة التنفيذ المرحلية (Phased Implementation Roadmap)

### المرحلة 1 (Phase 1 – P0): تأمين عزل الفروع والفترات المغلقة ودورة الشيكات *(المرحلة المرشحة للبدء)*
- **المشاكل المجمّعة معاً:** `M-01` (حالة الشيك عند الاستلام)، `M-02` (عزل الفروع في البحث والتقارير وAPI)، `M-03` (فحص `FiscalPeriod.IsClosed` في السندات وتكلفة المخزون والاستيراد).
- **التبعيات:** مستقلة ولا تتطلب تغيير بنية الجداول (Schema) أو Migrations.
- **المخاطر المحتملة:**
  - إذا كانت شاشات التقارير تسمح لمدير النظام باختيار فرع آخر عند `HasAllBranches`، يجب التمييز بدقة بين شاشات الحركات/البحث (ملزمة بفرع الجلسة النشطة) والتقارير (تتحقق من `CanAccessBranch`).
  - منع `InventoryCostingService` من تعديل قيود الفترات المغلقة يتطلب توجيه فروق التكلفة إلى قيد تسوية في أول فترة مفتوحة (وهو ما تدعمه البنية الحالية عبر `CostAdjustmentRecords`).
- **معايير القبول:**
  1. إمكانية استلام شيك وارد ثم إيداعه بالبنك وتحصيله دون توقف.
  2. فشل أي محاولة لتمرير `branchId` غير مصرح به في `LookupController` / `LookupService` / `ReportsController` / `DocumentsController`.
  3. رفض ترحيل/إلغاء ترحيل أي سند في فترة شهرية مغلقة (`FiscalPeriod.IsClosed`).
- **الاختبارات المطلوبة:** `ChequeLifecycleTests`, `BranchIsolationTests`, `FiscalPeriodAndDocumentDeletionTests` + Playwright Headed E2E للشيكات والفروع والفترات المغلقة.

### المرحلة 2 (Phase 2 – P1): إصلاح اختبارات الوحدة المرجعية، تكلفة المرتجعات، والتزامن والتقريب
- **المشاكل المجمّعة معاً:** `M-07` (إصلاح الاختبارات الأربعة الفاشلة للوصول إلى خط أساس `100% Pass`)، `M-04` (حفظ `DocumentLineLinks` قبل ترحيل المرتجع)، `M-06` (أقفال التزامن `UPDLOCK`/Transaction وتسوية فروق التقريب في المستندات والسندات وفروق العملة).
- **التبعيات:** تعتمد على استقرار المرحلة 1 في قواعد الفترات المغلقة.
- **المخاطر المحتملة:** تعديل `CreateDocumentAsync` / `PostDocumentAsync` يمس مسار الفواتير بالكامل؛ لذا يجب وجود خط أساس أخضر في `ERP.Tests.Unit` أولاً قبل أي تعديل.
- **معايير القبول:** نجاح `321/321` في `ERP.Tests.Unit`، ومطابقة تكلفة مرتجع المبيعات المحول لتكلفة الفاتورة الأصلية، وتوازن 100% للقيود متعددة العملات.

### المرحلة 3 (Phase 3 – P1/P2): استكمال `[HasPermission]` و`[ValidateAntiForgeryToken]` وتكامل الشيكات الصادرة وتكلفة الاستيراد
- **المشاكل المجمّعة معاً:** `M-05` (تغطية `[HasPermission]` و`[ValidateAntiForgeryToken]` مع تمرير التوكن في كافة طلبات AJAX)، `M-08` (تحقق عملة حساب أوراق الدفع في `ClearChequeAsync` ومنع تعديل مصاريف شحنة `LandedCost` المعتمدة).
- **التبعيات:** تعتمد على المرحلة 2 حتى لا تتعطل اختبارات التكامل أثناء إضافة فلاتر الصلاحيات وCSRF.
- **المخاطر المحتملة:** نسيان تمرير `__RequestVerificationToken` في أحد طلبات `fetch` أو DataTables `LoadTableData` سيسبب `400 Bad Request` — يجب فحص كل شاشة بـ Playwright Headed E2E.
- **معايير القبول:** عدم وجود أي `[HttpPost]` حساس أو `LoadTableData` بدون توكن، وعدم وجود endpoint بيانات حساس بدون `[HasPermission]`.

### المرحلة 4 (Phase 4 – P2/P3): تحصين قاعدة البيانات (`ErpDbContext`)، الترقيم الذري، وإزالة N+1 والـ Dropdowns الكاملة
- **المشاكل المجمّعة معاً:** `M-09` (تحويل 6 علاقات `Cascade` إلى `Restrict`، ومراجعة Query Filters)، `M-10` (توحيد `CodeSequenceService` في الأصول والإهلاك، إصلاح N+1 في `DocumentConversionService` و`UniversalDocumentService`، واستبدال القوائم الكاملة في `DocumentsController.Edit` و`FixedAssetsController` بـ `erp-lookup.js`).
- **التبعيات:** تتطلب **Migration واحدة مضبوطة** لعلاقات `Restrict` (تُنفذ فقط بعد موافقتك في هذه المرحلة).
- **المخاطر المحتملة:** تفعيل `Restrict` قد يُظهر أخطاء إذا كانت هناك واجهات تحذف أباً قبل أبنائه؛ لذا يجب فحص خدمات الحذف قبل تطبيق Migration.
- **معايير القبول:** 0 استعلامات N+1 في التحويل والتسلسل، 0 قوائم عملاء/موردين/حسابات كاملة محمّلة في `ViewBag` لشاشات الإدخال، واجتياز `ConcurrencyTests`.

### المرحلة 5 (Phase 5 – Verification): التنفيذ الشامل لاختبارات Playwright .NET Headed E2E
- تشغيل حزمة `ERP.Tests.E2E` كاملة بوضع ظاهر (`Headed`) لتغطية المحاور التسعة في [ERP_TEST_PLAN.md](file:///o:/Tamer/ERP_2026/ERP/ERP_TEST_PLAN.md) وإصدار شهادة الجاهزية النهائية.

---

## 4. توصية المرحلة الأولى (Phase 1)

**نرشح البدء بـ المرحلة 1 (P0):**
1. **لماذا أولاً؟** لأنها تعالج أخطر 3 مشاكل **مؤكدة فعلياً** تمس سلامة التشغيل اليومي (الشيكات المستلمة لا يمكن إيداعها بالبنك)، وأمان عزل الفروع في البحث والتقارير، وحماية الفترات المالية المغلقة من التعديل.
2. **لماذا هي آمنة كبداية؟** لأنها لا تحتاج أي تعديل في جداول SQL Server أو Migrations، ولا تغير معمارية النظام أو سياسة الترحيل التلقائي، وتأثيرها محصور وقابل للتحقق الفوري باختبارات الوحدة وPlaywright.

*في انتظار موافقتك الصريحة للبدء في تنفيذ **المرحلة 1 (P0)**.*
