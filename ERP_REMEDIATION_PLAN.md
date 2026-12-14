# ERP 2026 – Prioritized Remediation Plan (`ERP_REMEDIATION_PLAN.md`)

**الحالة:** خطة إصلاح مقترحة فقط (لم يتم تنفيذ أي تعديل على الكود أو قاعدة البيانات بانتظار موافقة المالك).

---

## المرحلة P0 – حرج وعاجل (Critical: إيقاف أخطاء تشغيلية وأمنية ومحاسبية)

1. **إصلاح انقطاع دورة الشيك المستلم عن الإيداع (`[F-01]`)**
   - **الملف:** `ERP.Infrastructure/Services/ChequeService.cs:1647`
   - **الإجراء:** تعيين `Status = ChequeStatus.InPortfolio` عند إنشاء الشيك في `ReceiveIncomingChequesAsync` (لأن القيد يُرحّل مباشرة لحساب الحافظة `11010301`)، أو إضافة انتقال صريح.
   - **التحقق:** `ChequeLifecycleTests` + `ChequeLifecycleE2ETests`.

2. **سد ثغرات عزل الفروع (`BranchId` Tampering) (`[F-04]`)**
   - **الملفات:** `LookupController.cs`, `LookupService.cs`, `AccountsController.cs:1116`, `CustomerController.cs:1554`, `VendorController.cs:1412`, `ReportsController.cs:94,137`, `SalesReportsController.cs`, `PurchaseReportsController.cs`, `InventoryReportsController.cs`, `DocumentsController.cs:915`.
   - **الإجراء:** إجبار نقاط البحث على `_currentUser.BranchId` للجلسة النشطة، وإلزام `CanAccessBranch` في التقارير متعددة الفروع، وإزالة تجاهل `HasAllBranches` في `PermissionAuthorizationFilter` عند غياب سياق الجلسة.
   - **التحقق:** `BranchIsolationTests` + اختبارات E2E لتمرير `branchId` غير مصرح به.

3. **تفعيل التحقق من إغلاق الفترة الشهرية `FiscalPeriod.IsClosed` (`[F-06]`)**
   - **الملفات:** `CashBankVouchersController.cs:1301, 1544`, `InventoryCostingService.cs:777, 1140, 1432, 1569`, `LandedCostService.cs:1005-1014`.
   - **الإجراء:** استدعاء `_fiscalPeriodService.ValidateDatePeriodAsync` في السندات، ومنع تعديل القيود التاريخية في الفترات المغلقة عند إعادة احتساب التكلفة (ترحيل فروق التكلفة كقيد تسوية في أول فترة مفتوحة فقط)، وإيقاف اعتماد `LandedCost` إذا كانت جميع فترات السنة مغلقة.
   - **التحقق:** `FiscalPeriodAndDocumentDeletionTests`.

---

## المرحلة P1 – عالي الأولوية (High: إصلاح الاختبارات الفاشلة والترحيل والأمان)

4. **إصلاح الاختبارات الأربعة الفاشلة في `ERP.Tests.Unit` (`[F-03]`)**
   - **الملفات:** `PaymentMethodPermissionTests.cs` (تحديث العدد المتوقع إلى 5 وسائل دفع)، وفحص سبب فشل `SerialNumberManagementTests.cs:699` و`MasterDataTests.cs:699`.
   - **التحقق:** `dotnet test ERP.Tests.Unit -c Release` ← `0 Failed`.

5. **حفظ `DocumentLineLinks` قبل ترحيل المرتجع + احترام `postImmediately` (`[F-02]`)**
   - **الملفات:** `DocumentConversionService.cs:409, 444`، `UniversalDocumentService.cs:64, 193`.
   - **الإجراء:** تمرير `SourceDocumentLineId` داخل `DocumentLineDto` أو إنشاء `DocumentLineLinks` قبل الترحيل حتى يقرأ المرتجع التكلفة التاريخية للفاتورة الأصلية.

6. **استكمال `[HasPermission]` و`[ValidateAntiForgeryToken]` على كافة نقاط الـ Controllers (`[F-05]`)**
   - **الملفات:** `DocumentsController.cs`, `LookupController.cs`, `LookupsController.cs`, `SerialNumbersController.cs`, `SystemFeedbackController.cs`, ونقاط `LoadTableData` وAPI POST.
   - **الإجراء:** إضافة `[HasPermission]` لكل إجراء و`[ValidateAntiForgeryToken]` لكل `[HttpPost]` مع التأكد من إرسال التوكن في `fetch`/DataTables AJAX.

7. **معالجة مخاطر التزامن وتقريب العملات (`[F-07]`)**
   - **الملفات:** `UniversalDocumentService.cs` (Transaction + `UPDLOCK` في `PostDocumentAsync` + سطر تسوية فروق التقريب عند `<= 0.005m`)، `CashBankVouchersController.cs` (ضبط فرق التقريب بين `Sum(line.AmountLocal)` و`TotalAmountLocal`)، `ForeignCurrencyRevaluationService.cs` (قفل `ApproveAndPostAsync`)، `OutgoingChequeService.cs` (فحص عملة حساب أوراق الدفع في `ClearChequeAsync`)، `LandedCostService.cs` (منع تعديل/حذف مصاريف شحنة معتمدة).

---

## المرحلة P2 – متوسط الأولوية (Medium: جودة قاعدة البيانات والأداء)

8. **تأمين علاقات `ErpDbContext` وإلغاء `Cascade Delete` الخطرة (`[F-08]`)**
   - **الملف:** `ERP.Infrastructure/Data/ErpDbContext.cs` + Migration جديدة.
   - **الإجراء:** تحويل 6 علاقات (`ItemUnit`, `OutgoingCheque`, `ItemSerialMovement`, `FiscalPeriod`, `AssetTransaction`, `LandedCostAllocation`) إلى `DeleteBehavior.Restrict`، وإضافة `IMustHaveBranch` / Query Filters للكيانات ذات `BranchId` الناقصة حيث يلزم.

9. **توحيد الترقيم الذري في الأصول والإهلاك (`[F-08]`)**
   - **الملفات:** `AssetDepreciationService.cs:755-783`, `FixedAssetService.cs:1109-1138`.
   - **الإجراء:** استبدال الترقيم اليدوي في الذاكرة بخدمة `ICodeSequenceService` (`UPDLOCK, ROWLOCK`).

10. **إصلاح استعلامات N+1 وتحميل القوائم الكبيرة (`[F-08]`)**
    - **الملفات:** `DocumentConversionService.cs` (تصفية `DocumentConversionLinks` بـ `Where` في SQL بدلاً من تحميل الجدول كاملاً، وتجميع استعلامات العملاء/الموردين والسطور)، `UniversalDocumentService.cs` (فحص السيريالات بدفعة واحدة)، واستبدال `ViewBag.Customers/Vendors/GLAccounts` الكاملة في `DocumentsController.Edit` و`FixedAssetsController` بمكون `erp-lookup.js`.
