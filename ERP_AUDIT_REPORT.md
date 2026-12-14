# ERP 2026 – Comprehensive Technical & Business Audit Report (`ERP_AUDIT_REPORT.md`)

**تاريخ المراجعة:** 2026-12-13  
**نطاق المراجعة:** قراءة وفحص فعلي كامل للكود المصدري (`ERP.Domain`, `ERP.Application`, `ERP.Infrastructure`, `ERP.Web`, `ERP.Tests.Unit`, `ERP.Tests.E2E`)، وقاعدة بيانات SQL Server الحية (قراءة فقط)، وتشغيل اختبارات الوحدة الفعلية.  
**الضوابط:** لم يتم تعديل أي كود أو قاعدة بيانات، ولم يُدّعَ نجاح أي اختبار لم يُشغَّل فعلياً.

---

## 1. الملخص التنفيذي (Executive Summary)

| البند | النتيجة المرصودة | التصنيف |
|---|---|---|
| **حالة قاعدة البيانات الحية (SQL Server)** | 83 جدولاً، آخر Migration مطبّق `20261209142940_AddOutgoingVendorCheques`، 0 جداول بدون PK، 0 قيود غير متوازنة، 0 مستندات ذات أثر محاسبي بدون قيد | **PASS** |
| **اختبارات الوحدة (`ERP.Tests.Unit -c Release`)** | إجمالي `321`: **314 ناجح**، **4 فشل**، **3 متخطى** (المدة: 13 ثانية) | **FAIL** |
| **اختبارات E2E (`ERP.Tests.E2E`)** | توجد 4 ملفات (`ChequeLifecycleE2ETests`, `LandedCostE2ETests`, `TransactionNavigationE2ETests`, `UnitTest1`) ولم تُشغَّل في هذه المراجعة | **NOT TESTED** |
| **استكمال دورة الشيكات الواردة** | فجوة حرجة: `ReceiveIncomingChequesAsync` يحفظ الحالة `Received` بينما `DepositChequesAsync` يشترط `InPortfolio` | **FAIL** |
| **عزل الفروع (`BranchId` Tampering) وRBAC** | عزل قوي في الجداول والقيود والسندات، لكن توجد نقاط AJAX/Lookup/Reports تقبل `branchId` من الطلب دون تحقق كافٍ أو تفتقر إلى `[HasPermission]` و`[ValidateAntiForgeryToken]` | **FAIL** |
| **التزامن والترحيل في الفترات المغلقة** | `CashBankVouchersController` لا يتحقق من إغلاق الفترة الشهرية `FiscalPeriod.IsClosed` عند الترحيل/إلغاء الترحيل؛ و`InventoryCostingService` يعدل القيود التاريخية حتى في الفترات المغلقة | **FAIL** |

---

## 2. مراجعة الموديولات الـ 17 (Module-by-Module Audit)

| # | الموديول | الملفات الرئيسية | الحالة الفعلية المرصودة | التصنيف |
|---|---|---|---|---|
| 1 | الشركات والشركات الشقيقة والفروع | `CompanyController.cs`, `BranchController.cs`, `UserBranchController.cs` | مطبّق بالكامل مع عزل الفروع عبر `IMustHaveBranch` و`ApplyBranchSecurity` | **PASS** |
| 2 | المستخدمون والأدوار والصلاحيات | `UserController.cs`, `RoleController.cs`, `PermissionController.cs`, `PaymentMethodPermissionsController.cs` | مطبّق؛ لكن عدة نقاط API/Lookup داخل الكنترولرز تفتقر إلى `[HasPermission]` أو `[ValidateAntiForgeryToken]` | **NEEDS REVIEW** |
| 3 | السنوات المالية والفترات | `FiscalYearController.cs`, `FiscalPeriodService.cs` | مطبّق مع توليد 12 فترة شهرية تلقائياً، لكن ترحيل السندات لا يفحص `FiscalPeriod.IsClosed` | **NEEDS REVIEW** |
| 4 | شجرة الحسابات والقيود | `AccountsController.cs`, `JournalEntriesController.cs`, `JournalEntryValidationService.cs` | مطبّق مع منع الترحيل على الحسابات التجميعية (`IsGroup`) ومطابقة مراكز التكلفة والأستاذ المساعد | **PASS** |
| 5 | العملاء والموردون | `CustomerController.cs`, `VendorController.cs`, `PartyGroupService.cs` | مطبّق مع ربط حسابات المراقبة وقفل العملة، باستثناء `SearchPartiesForLink` التي تقبل `branchId` بدون تحقق | **NEEDS REVIEW** |
| 6 | الأصناف ومجموعات الأصناف والسيريالات | `ItemController.cs`, `ItemGroupController.cs`, `ItemUnitController.cs`, `SerialNumberService.cs` | مطبّق؛ لكن اختبار `SerialNumberManagementTests.RepurchaseSoldSerial_AllowsPurchaseAndPreservesFullMovementHistory` فشل | **FAIL** |
| 7 | المخازن والأرصدة | `WarehouseController.cs`, `InventoryAvailabilityService.cs`, `InventoryCostingService.cs` | مطبّق مع فحص الرصيد المتاح على الخادم وحساب التكلفة | **PASS** |
| 8 | المشتريات وأوامر الشراء وأذون الاستلام | `DocumentsController.cs`, `UniversalDocumentService.cs`, `DocumentConversionService.cs` | مطبّق عبر محرك المستندات الموحد وتسوية GRNI | **PASS** |
| 9 | المبيعات وفواتير البيع | `DocumentsController.cs`, `UniversalDocumentService.cs`, `DocumentConversionService.cs` | مطبّق مع ترحيل الإيراد وتكلفة المبيعات وتسوية GDNI | **PASS** |
| 10 | سندات القبض والصرف | `CashBankVouchersController.cs`, `PaymentMethodPermissionService.cs` | مطبّق، لكن: فشل اختباري `PaymentMethodPermissionTests`، وتجاهل `FiscalPeriod.IsClosed` و`AllowVoucherDraft` وفرق تقريب السطور متعددة العملات | **FAIL** |
| 11 | دورة الشيكات المستقلة (واردة وصادرة) | `ChequesController.cs`, `ChequeService.cs`, `OutgoingChequesController.cs`, `OutgoingChequeService.cs` | الشيك المستلم عبر `ReceiveIncomingChequesAsync` يأخذ حالة `Received` ولا يوجد مسار لنقله إلى `InPortfolio` المطلوبة للإيداع بالبنك | **FAIL** |
| 12 | التحويلات المخزنية | `UniversalDocumentService.cs`, `InventoryCostingService.cs:462-599` | مطبّق وينقل بتكلفة المتوسط المرجح، لكن `ProcessTransferCostAsync` يفتقر لمنع تكرار `ItemCostHistories` لنفس المستند | **NEEDS REVIEW** |
| 13 | المرتجعات (مبيعات ومشتريات) | `DocumentsController.cs`, `DocumentConversionService.cs`, `UniversalDocumentService.cs` | التحويل إلى مرتجع يرحّل المستند ويحسب تكلفته في `CreateDocumentAsync` قبل إدراج `DocumentLineLinks` في السطر 444 | **FAIL** |
| 14 | العملات وأسعار الصرف | `CurrencyController.cs`, `CurrencyRatesController.cs`, `CurrencyRateService.cs`, `ForeignCurrencyRevaluationService.cs` | مطبّق بالكامل مع فروق العملة وعكسها، لكن `ApproveAndPostAsync` تفتقر لقفل تزامن `UPDLOCK` | **NEEDS REVIEW** |
| 15 | متوسط التكلفة المتحرك | `InventoryCostingController.cs`, `InventoryCostingService.cs` | مطبّق مع إعادة احتساب التسلسل الزمني، لكنه يعدل قيود الفترات المغلقة عند إعادة التقييم | **NEEDS REVIEW** |
| 16 | المصروفات الإضافية وتكاليف الاستيراد | `DocumentAdjustmentsController.cs`, `LandedCostController.cs`, `LandedCostService.cs` | مطبّق بالكامل مع التعديل المتكرر (`Revision`)، لكن `SaveExpenseAsync`/`DeleteExpenseAsync` لا تمنع التعديل بعد الاعتماد | **NEEDS REVIEW** |
| 17 | التقارير | `ReportsController.cs`, `SalesReportsController.cs`, `PurchaseReportsController.cs`, `InventoryReportsController.cs`, `FixedAssetReportsController.cs` | مطبّق مع ترصيد شجري لأسفل لأعلى، لكن فلاتر الفروع و`GetWarehousesByBranch` تفتقر للتحقق من `CanAccessBranch` | **NEEDS REVIEW** |

---

## 3. فحص دورات التكامل الـ 8 (End-to-End Integration Cycles)

| # | الدورة | الحالة والتفاصيل | التصنيف |
|---|---|---|---|
| 1 | أمر شراء ← إذن استلام ← المخزون والتكلفة ← فاتورة المورد ← حساب المورد | مسار `DocumentConversionService.ConvertDocumentsAsync` و`ComputeReceiptLineAcquisitionCostsAsync` وتسوية GRNI يعمل بتكامل سليم | **PASS** |
| 2 | فاتورة بيع ← المخزون ← تكلفة المبيعات ← حساب العميل ← الأستاذ العام | التحقق من الرصيد، خصم السيريالات، ترحيل COGS والعميل والإيراد والضريبة يعمل، مع ملاحظة غياب `BeginTransactionAsync` في `PostDocumentAsync` | **PASS** |
| 3 | سند قبض ← الخزينة أو البنك ← حساب العميل | يعمل، لكن مع تعدد سطور العملات الأجنبية قد يختلف مجموع `line.AmountLocal` عن `TotalAmountLocal` بمقدار `0.0001` | **NEEDS REVIEW** |
| 4 | استلام شيك ← إيداع ← تحصيل جزئي أو كامل ← مرتجع شيك | **مكسور عند خطوة الإيداع:** `ReceiveIncomingChequesAsync` (`ChequeService.cs:1647`) يضع الحالة `Received` بينما `DepositChequesAsync` (`L449`) يشترط `InPortfolio` | **FAIL** |
| 5 | مرتجع مبيعات ← المخزون ← التكلفة ← الحسابات | `DocumentConversionService.cs:409` ينادي `CreateDocumentAsync` (التي ترحّل فوراً وتقرأ `DocumentLineLinks`) قبل حفظ `DocumentLineLinks` في `L444`، فيفقد التكلفة التاريخية للفاتورة | **FAIL** |
| 6 | تحويل مخزني ← خصم من المصدر ← إضافة للمستلم | يخصم من المصدر ويضيف للمستلم بتكلفة المتوسط المرجح، مع الحاجة لمنع تكرار `ItemCostHistories` عند إعادة التنفيذ | **NEEDS REVIEW** |
| 7 | توزيع مصاريف الاستيراد ← تحديث تكلفة أذون الاستلام ← الأثر على المباع والمتبقي | `LandedCostService.ApproveAllocationAsync` يعكس القيد السابق ويحدث `UnitCost` ويعيد تشغيل `RecalculateCostsAfterPurchaseModificationAsync` بدقة | **PASS** |
| 8 | فروق العملة ← أرصدة العملاء والموردين والحسابات | `ForeignCurrencyRevaluationService` يستبعد حسابات المراقبة من الحساب العام لمنع الازدواج ويرحّل فروق غير محققة متوازنة لكل بند | **PASS** |

---

## 4. المشاكل المرصودة التفصيلية (Detailed Findings)

### [F-01] انقطاع دورة الشيك المستلم عن الإيداع بالبنك (`Received` vs `InPortfolio`)
- **التصنيف:** `FAIL` | **الخطورة:** حرجة (`Critical`)
- **المكان:** `ERP.Infrastructure/Services/ChequeService.cs:306, 449, 1647`
- **الوصف:** بعد فصل استلام الشيكات عن سندات القبض، تنشئ `ReceiveIncomingChequesAsync` الشيك بحالة `ChequeStatus.Received` (`L1647`)، بينما تشترط `GetDepositableChequesAsync` (`L306`) و`DepositChequesAsync` (`L449`) حالة `ChequeStatus.InPortfolio`، ولا توجد دالة تنقل الشيك من `Received` إلى `InPortfolio`.
- **التأثير:** توقف عملي لدورة إيداع الشيكات الواردة بالبنك بعد الاستلام.
- **الحل المقترح:** تعيين حالة الشيك إلى `ChequeStatus.InPortfolio` مباشرة عند ترحيل إيصال استلام الشيك (`IncomingChequeReceipt`) طالما أنه رحّل فعلياً لحساب الحافظة `11010301`، أو إضافة خطوة اعتماد صريحة.
- **الموديولات المتأثرة:** `Cheques`, `Reports`.
- **الاختبارات المطلوبة:** `ChequeLifecycleTests` + `ChequeLifecycleE2ETests.Scenario_01_Full_Collection_After_Bank_Deposit`.

### [F-02] فقدان التكلفة التاريخية عند تحويل فاتورة البيع إلى مرتجع مبيعات
- **التصنيف:** `FAIL` | **الخطورة:** عالية (`High`)
- **المكان:** `ERP.Infrastructure/Services/DocumentConversionService.cs:409, 444` و`ERP.Infrastructure/Services/UniversalDocumentService.cs:64, 193`
- **الوصف:** تستدعي `ConvertDocumentsAsync` الدالة `CreateDocumentAsync(..., postImmediately: false)` في السطر `409`، لكن `CreateDocumentAsync` تتجاهل `postImmediately` وترحّل المستند وتستدعي `ComputeReceiptLineAcquisitionCostsAsync` فوراً قبل إنشاء `DocumentLineLinks` في السطر `444`.
- **التأثير:** احتساب تكلفة المرتجع بالمتوسط المرجح الحالي بدلاً من التكلفة التاريخية الفعلية للفاتورة الأصلية.
- **الحل المقترح:** تمرير `SourceDocumentLineId` داخل `DocumentLineDto` أو إنشاء `DocumentLineLinks` قبل الترحيل، وتفعيل احترام معامل `postImmediately` في `CreateDocumentAsync`.
- **الموديولات المتأثرة:** `Documents`, `InventoryCosting`, `Accounting`.
- **الاختبارات المطلوبة:** اختبار وحدة وتكامل لتحويل فاتورة بيع إلى مرتجع والتحقق من مطابقة `UnitCost` وCOGS للتكلفة التاريخية.

### [F-03] فشل 4 اختبارات وحدة حالية في `ERP.Tests.Unit`
- **التصنيف:** `FAIL` | **الخطورة:** عالية (`High`)
- **المكان:**
  - `ERP.Tests.Unit/PaymentMethodPermissionTests.cs:60, 221` (يتوقع 4 وسائل دفع بدلاً من 5 بعد إضافة `BankDeposit = 5`).
  - `ERP.Tests.Unit/SerialNumberManagementTests.cs:699` (`InvalidOperationException: Sequence contains no elements`).
  - `ERP.Tests.Unit/MasterDataTests.cs:699` (`Branch_BranchCode_IsRequiredAndMustBeUnique`).
- **التأثير:** كسر خط الأساس للاختبارات (CI/Regression Blindspot).
- **الحل المقترح:** تحديث اختبارات `PaymentMethodPermissionTests` لتعكس القيم الخمس في `VoucherPaymentMethod`، ومراجعة سبب تغير سلوك `RepurchaseSoldSerial` و`BranchCode` في `BranchController`/`MasterDataTests`.
- **الموديولات المتأثرة:** `CashBankVouchers`, `SerialNumbers`, `Branches`.
- **الاختبارات المطلوبة:** إعادة تشغيل `dotnet test ERP.Tests.Unit -c Release` حتى نجاح `321/321` (أو تخطي اختبارات DB الحية المقصودة فقط).

### [F-04] ثغرات عزل الفروع (`BranchId` Tampering) في نقاط البحث والتقارير والـ APIs
- **التصنيف:** `FAIL` | **الخطورة:** حرجة (`Critical`)
- **المكان:**
  - `ERP.Web/Controllers/LookupController.cs:41-45, 104-108` (`Customers`, `Vendors` تقبل `?branchId=X` بدون `CanAccessBranch`).
  - `ERP.Infrastructure/Services/LookupService.cs:810-818, 1282-1288, 1333-1339, 1510, 1557, 1730` (`filters["branchId"]` يتجاوز `activeBranchId` بدون `CanAccessBranch`).
  - `ERP.Web/Controllers/AccountsController.cs:1116-1131`, `CustomerController.cs:1554-1569`, `VendorController.cs:1412-1427`.
  - `ERP.Web/Controllers/ReportsController.cs:94-96, 137-139` (`IgnoreQueryFilters()` مع `filter.BranchId` بدون `CanAccessBranch`).
  - `ERP.Web/Controllers/SalesReportsController.cs:122-128`, `PurchaseReportsController.cs:118-124`, `InventoryReportsController.cs:99-105`.
  - `ERP.Web/Controllers/DocumentsController.cs:915-918` (`ValidateSerialsBatchApi` يقبل `req.BranchId > 0` من جسم JSON).
- **التأثير:** إمكانية اطلاع مستخدم فرع (أ) على قوائم عملاء/موردين/مستودعات/حسابات فرع (ب) عبر تعديل `BranchId` في الطلب.
- **الحل المقترح:** فرض `_currentUser.BranchId` للجلسة النشطة في كافة الشاشات والـ Lookups، وإلزام التحقق بـ `CanAccessBranch` في التقارير متعددة الفروع.
- **الموديولات المتأثرة:** `Lookups`, `Reports`, `Documents`, `MasterData`.
- **الاختبارات المطلوبة:** اختبارات Authorization وPlaywright E2E لتمرير `branchId` غير مصرح به والتحقق من الرفض (`403`/تجاهل).

### [F-05] إجراءات Controllers تفتقر إلى `[HasPermission]` أو `[ValidateAntiForgeryToken]`
- **التصنيف:** `FAIL` | **الخطورة:** عالية (`High`)
- **المكان:**
  - غياب `[HasPermission]`: `DocumentsController.cs` (كافة الإجراءات عدا `QuickFullReturn`)، `LookupController.cs` (21 endpoint)، `LookupsController.cs` (4 endpoints)، `SerialNumbersController.cs` (6 APIs)، `SystemFeedbackController.cs` (5 actions)، `AccountsController.SearchAccounts`، `CurrencyRatesController` (`GetRate`, `GetPartyCurrency`, `GetAccountCurrency`)، `TransactionNavigationController`، `CodeSequenceApiController`، `DocumentAdjustmentsController` (`GetConfig`, `GetAllowed`).
  - غياب `[ValidateAntiForgeryToken]` على `[HttpPost]`: `LoadTableData` في `Accounts`, `CashBankVouchers`, `Cheques`, `JournalEntries`, `OutgoingCheques`؛ و`AssetDepreciation.Preview`؛ و`DocumentsController.ValidateSerialsBatchApi`/`ValidateSerialForIssueApi`؛ و`SerialNumbersController.Search`/`ValidateBatchForReceive`؛ و`LookupsController.ResolveBatch`.
- **التأثير:** تعرض نقاط POST لـ CSRF وإمكانية استدعاء نقاط بيانات من مستخدم مصادق عليه دون صلاحية الشاشة.
- **الحل المقترح:** إضافة `[HasPermission]` المناسب لكل endpoint وإضافة `[ValidateAntiForgeryToken]` (أو تفعيل `AutoValidateAntiforgeryTokenAttribute` مع تمرير التوكن في طلبات AJAX).
- **الموديولات المتأثرة:** جميع الموديولات.
- **الاختبارات المطلوبة:** `PermissionAttributeTests` + اختبارات CSRF على طلبات POST.

### [F-06] تجاوز إغلاق الفترة الشهرية (`FiscalPeriod.IsClosed`) في السندات وإعادة احتساب التكلفة
- **التصنيف:** `FAIL` | **الخطورة:** حرجة (`Critical`)
- **المكان:**
  - `ERP.Web/Controllers/CashBankVouchersController.cs:1301, 1544` (يفحص `FiscalYear.IsClosed` فقط دون `ValidateDatePeriodAsync`).
  - `ERP.Infrastructure/Services/InventoryCostingService.cs:777, 1140, 1432, 1569` (يعدّل `JournalEntryHeader` الأصلي في الفترات المغلقة عبر `SyncDocumentCostJournalEntryAsync`).
  - `ERP.Infrastructure/Services/LandedCostService.cs:1005-1014` (لا يمنع التنفيذ إذا كانت كل فترات السنة مغلقة).
- **التأثير:** تعديل أرصدة فترات مالية مغلقة ومعتمدة بالمخالفة لقواعد الإقفال في `ERP_PROJECT_CONTEXT.md`.
- **الحل المقترح:** استدعاء `_fiscalPeriodService.ValidateDatePeriodAsync` في ترحيل/إلغاء ترحيل السندات، ومنع تعديل القيود التاريخية في الفترات المغلقة (الاعتماد على قيد تسوية في أول فترة مفتوحة فقط).
- **الموديولات المتأثرة:** `CashBankVouchers`, `InventoryCosting`, `LandedCost`, `FiscalYears`.
- **الاختبارات المطلوبة:** `FiscalPeriodAndDocumentDeletionTests` + Playwright E2E على فترة شهرية مغلقة.

### [F-07] مخاطر عدم توازن القيود والتزامن في المستندات والسندات وفروق العملة
- **التصنيف:** `FAIL` | **الخطورة:** عالية (`High`)
- **المكان:**
  - `ERP.Infrastructure/Services/UniversalDocumentService.cs:1460-1623` (`PostDocumentAsync` بدون `BeginTransactionAsync` وبدون `UPDLOCK`)، و`L3522` (تسامح `0.005m` دون سطر تسوية فروق تقريب)، و`L2103` (`Math.Max(0, discountLocal - headerDiscountsLocal)`).
  - `ERP.Web/Controllers/CashBankVouchersController.cs:482, 916, 983` (فرق تقريب `0.0001` بين مجموع `line.AmountLocal` و`TotalAmountLocal` في السطور متعددة العملات).
  - `ERP.Infrastructure/Services/ForeignCurrencyRevaluationService.cs:953` (`ApproveAndPostAsync` بدون قفل تزامن).
  - `ERP.Infrastructure/Services/OutgoingChequeService.cs:533-536` (`ClearChequeAsync` لا يفحص عملة حساب أوراق الدفع المقيدة).
  - `ERP.Infrastructure/Services/LandedCostService.cs:575, 714` (السماح بتعديل/حذف مصاريف الشحنة بعد اعتماد التوزيع).
- **التأثير:** احتمالية رفض قيود بسبب فروق التقريب أو حدوث سباق تزامن (Race Condition) أو حفظ جزئي.
- **الحل المقترح:** توحيد حساب `AmountLocal` مع إقفال فرق التقريب تلقائياً، وإحاطة `PostDocumentAsync` بـ Transaction + `UPDLOCK`، ومنع تعديل مصاريف الشحنة المعتمدة.
- **الموديولات المتأثرة:** `Documents`, `CashBankVouchers`, `CurrencyRevaluations`, `OutgoingCheques`, `LandedCost`.
- **الاختبارات المطلوبة:** `ConcurrencyTests` + اختبارات تقريب متعددة العملات.

### [F-08] قصور في جودة قاعدة البيانات وعلاقات `Cascade Delete` والـ N+1
- **التصنيف:** `NEEDS REVIEW` | **الخطورة:** متوسطة (`Medium`)
- **المكان:**
  - `ERP.Infrastructure/Data/ErpDbContext.cs`: 5 كيانات لها `BranchId` بدون `IMustHaveBranch` أو Query Filter (`AssetDepreciationRun`, `AssetDepreciationHistory`, `RevaluationHeader`, `RevaluationLine`, `PartyGroup`)؛ و6 علاقات `DeleteBehavior.Cascade` خطرة على بيانات مالية/تاريخية (`ItemUnit -> Item`, `OutgoingCheque -> OutgoingChequeIssue`, `ItemSerialMovement -> ItemSerialNumber`, `FiscalPeriod -> FiscalYear`, `AssetTransaction -> FixedAsset`, `LandedCostAllocation -> ImportShipment`).
  - `AssetDepreciationService.cs:755-783` و`FixedAssetService.cs:1109-1138`: تجاوز `CodeSequenceService` (`UPDLOCK, ROWLOCK`) واستخدام ترقيم يدوي في الذاكرة.
  - `DocumentConversionService.cs:110-122, 288-335, 458-468, 490-499` و`UniversalDocumentService.cs:254-280`: استعلامات N+1 وتحميل كامل جدول `DocumentConversionLinks` في الذاكرة.
  - تحميل قوائم رئيسية كاملة في `ViewBag` / `SelectList` (`DocumentsController.Edit`, `FixedAssetsController`, `ReportsController`, إلخ) بدلاً من `erp-lookup.js`.
- **التأثير:** خطر فقدان بيانات تاريخية عند الحذف، تضارب أرقام الأصول/الإهلاك تحت التزامن، وبطء الأداء مع نمو البيانات.
- **الحل المقترح:** تحويل الـ 6 علاقات إلى `DeleteBehavior.Restrict`، واستخدام `CodeSequenceService` في الأصول والإهلاك، وإصلاح استعلامات N+1، واستبدال القوائم الكاملة بـ `erp-lookup.js`.
- **الموديولات المتأثرة:** `ErpDbContext`, `FixedAssets`, `DocumentConversion`, `Reports`.
- **الاختبارات المطلوبة:** `ConcurrencyTests` + اختبارات أداء استعلامات التحويل والتقارير.
