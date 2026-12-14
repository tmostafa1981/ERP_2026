# ERP 2026 – Comprehensive Test Plan (`ERP_TEST_PLAN.md`)

**الحالة المرجعية الحالية (تم تشغيلها فعلياً بتاريخ 2026-12-13):**
- **`ERP.Tests.Unit` (`dotnet test ERP.Tests.Unit/ERP.Tests.Unit.csproj -c Release`):**
  - الإجمالي: **321** اختباراً | **314 ناجح** | **4 فشل** | **3 متخطى** (التصنيف: **FAIL**).
  - الاختبارات الفاشلة فعلياً:
    1. `PaymentMethodPermissionTests.SavePermissionsAsync_UpdatesDatabaseAndInvalidatesCache` (`Expected: 4, Actual: 5`)
    2. `PaymentMethodPermissionTests.GetPermissionsAsync_UnconfiguredUser_ReturnsAllAllowed` (`Expected: 4, Actual: 5`)
    3. `SerialNumberManagementTests.RepurchaseSoldSerial_AllowsPurchaseAndPreservesFullMovementHistory` (`Sequence contains no elements`)
    4. `MasterDataTests.Branch_BranchCode_IsRequiredAndMustBeUnique` (`Assert.False() Failure`)
- **`ERP.Tests.E2E` (`Playwright .NET`):**
  - تحتوي على 4 ملفات: `ChequeLifecycleE2ETests.cs`، `LandedCostE2ETests.cs`، `TransactionNavigationE2ETests.cs`، `UnitTest1.cs`.
  - **الحالة:** **NOT TESTED** (لم تُشغَّل في هذه المراجعة).

---

## 1. استراتيجية الاختبارات (Unit / Integration / Playwright .NET Headed E2E)

### أ. اختبارات الوحدة والتكامل (`ERP.Tests.Unit`)
- تغطي قواعد المحاسبة، التحقق من القيود، تعدد العملات، عزل الفروع، التزامن، الفترات المغلقة، وحساب التكلفة (In-Memory + SQL Server Integration).
- **الأمر:** `dotnet test ERP.Tests.Unit/ERP.Tests.Unit.csproj -c Release`

### ب. اختبارات المتصفح الظاهرة (`Playwright .NET Headed E2E` في `ERP.Tests.E2E`)
- **تشغيل المتصفح بشكل ظاهر (Headed):**
  - ضبط `Headless = false` و`SlowMo = 150` عبر متغير البيئة أو `BrowserTypeLaunchOptions` في `ERP.Tests.E2E`:
    ```powershell
    $env:HEADED="1"; dotnet test ERP.Tests.E2E/ERP.Tests.E2E.csproj -c Release
    ```
  - الالتزام بمهارة `playwright-dotnet-e2e`: استخدام `Expect(...).ToBeVisibleAsync()` و`WaitForResponseAsync` بدون `Thread.Sleep`، وعزل كل سيناريو في `IBrowserContext` مستقل.

---

## 2. مصفوفة تغطية الاختبارات المطلوبة للمحاور الـ 9

| # | المحور | الحالة الحالية | اختبارات Unit / Integration المطلوبة | سيناريوهات Playwright .NET Headed E2E المطلوبة |
|---|---|---|---|---|
| 1 | **المستخدمون والصلاحيات** | **FAIL / NOT TESTED** | إصلاح `PaymentMethodPermissionTests` (5 وسائل دفع) + اختبار `[HasPermission]` على `DocumentsController`, `LookupController`, `SerialNumbersController` | دخول مستخدم بصلاحية محدودة: التحقق من إخفاء الأزرار في Razor + رفض `403` عند استدعاء API/POST مباشر بدون صلاحية + اختبار CSRF (`ValidateAntiForgeryToken`) |
| 2 | **الفروع وتغيير الفرع** | **FAIL / NOT TESTED** | إصلاح `Branch_BranchCode_IsRequiredAndMustBeUnique` + اختبار تمرير `branchId` غير مصرح به في `LookupController`, `LookupService`, `ReportsController` | تسجيل الدخول في فرع (أ) ثم التبديل إلى فرع (ب) عبر Topbar + محاولة فتح/تعديل مستند أو عميل من فرع (أ) والتحقق من المنع |
| 3 | **العملاء والموردون والأصناف** | **FAIL / NOT TESTED** | إصلاح `RepurchaseSoldSerial` + اختبار قفل العملة وحساب المراقبة في العملاء/الموردين | إضافة عميل متعدد العملات، إضافة صنف بسيريال، التحقق من ظهورهم عبر `erp-lookup.js` فقط في نفس الفرع |
| 4 | **المبيعات والمشتريات** | **PASS (Unit) / NOT TESTED (E2E)** | اختبار تحويل فاتورة بيع لمرتجع والتحقق من حفظ `DocumentLineLinks` قبل حساب التكلفة (`F-02`) | دورة كاملة ظاهر بالمتصفح: أمر شراء ← إذن استلام ← فاتورة مشتريات، ثم فاتورة مبيعات ← مرتجع مبيعات |
| 5 | **المخزون والتكلفة** | **PASS (Unit) / NOT TESTED (E2E)** | اختبار منع تكرار `ItemCostHistories` في `ProcessTransferCostAsync` + اختبار توزيع تكلفة الاستيراد | تحويل مخزني بين مستودعين + شحنة استيراد وتوزيع `LandedCost` والتحقق من تحديث تكلفة الصنف |
| 6 | **القيود وكشوف الحساب** | **PASS (Unit) / NOT TESTED (E2E)** | اختبار تقريب السطور متعددة العملات في السندات والفواتير (`0.0001` rounding) | إنشاء وترحيل قيد يدوي، مراجعة كشف حساب عميل/مورد وميزان المراجعة التجميعي |
| 7 | **الشيكات (الواردة والصادرة)** | **NOT TESTED / BROKEN FLOW** | اختبار انتقال الشيك المستلم إلى `InPortfolio` ثم `DepositChequesAsync` + اختبار `ClearChequeAsync` بعملة أجنبية | استلام شيك وارد ← إيداعه بالبنك ← تحصيله جزئياً ثم كلياً ← ارتجاع شيك برسوم بنكية + صرف شيك مورد |
| 8 | **الفترات المغلقة** | **FAIL (Gaps)** | اختبار منع ترحيل/إلغاء ترحيل السندات عند `FiscalPeriod.IsClosed == true` + منع تعديل القيود التاريخية في الفترات المغلقة | إغلاق فترة شهرية، محاولة إنشاء/ترحيل/حذف سند أو فاتورة أو قيد داخلها، والتحقق من ظهور رسالة المنع |
| 9 | **البحث والأداء** | **NOT TESTED** | اختبار أداء `DocumentConversionService.GetDocumentRelationshipMapAsync` (بدون تحميل الجدول كاملاً) واختبار `ConcurrencyTests` للأصول والإهلاك | فتح نافذة البحث الموحد `#erpGlobalLookupModal` والتحقق من Pagination وسرعة الاستجابة (< 500ms) وتمرير `erp-grid-paste.js` بـ 50 سطراً |
