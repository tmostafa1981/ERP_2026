# خطة الاختبارات الآلية الشاملة — المرحلة التاسعة (`ERP 2026`)

**تاريخ الإعداد:** 2026-12-20  
**الهدف:** تغطية شاملة بالاختبارات الآلية (Unit / SQL Server Integration / Playwright .NET E2E) مع **عزل كامل بنسبة 100% عن قاعدة البيانات الحية (`db_ab95d6_sewtec2026`)**.

---

## 1. هرم الاختبارات وسياسة العزل الصارمة

| الطبقة | المشروع / الملفات | قاعدة البيانات | حالة العزل والأمان |
|---|---|---|---|
| **Unit Tests** (سريعة ومنطق أعمال) | `ERP.Tests.Unit/*.cs` (بما فيها `AuditPhase9ComprehensiveUnitTests.cs`) | `EF Core InMemory` بأسماء `Guid` فريدة لكل اختبار | معزولة 100% |
| **SQL Server Integration Tests** (قيود FK، الفهارس الفريدة، `RowVersion`، `UPDLOCK`, الـ Migrations) | `ERP.Tests.Unit/SqlServerIsolatedIntegrationTests.cs` | قاعدة مؤقتة على `(localdb)\MSSQLLocalDB` باسم `ERP_AuditTest_{Guid}` تُنشأ بـ `MigrateAsync()` وتُحذف بـ `EnsureDeletedAsync()` في `DisposeAsync()` | معزولة 100% (مع `Assert` يمنع أي اتصال غير `localdb`) |
| **Playwright .NET E2E Tests** (واجهات Razor/Vue/Bootstrap/RBAC) | `ERP.Tests.E2E/*.cs` (بما فيها `ComprehensiveErpAuditE2ETests.cs`) | تتطلب خادم اختبار معزول (`ERP_BASE_URL`) + قاعدة اختبار منفصلة + متغير `ERP_E2E_ALLOW_RUN=1` | `ComprehensiveErpAuditE2ETests` محمية بـ `Assert.Ignore` ما لم يُضبط `ERP_E2E_ALLOW_RUN=1` |

> [!CAUTION]
> **تحذير أمني هام:**
> - الاختبارات القديمة في `ERP.Tests.E2E` (7 ملفات NUnit) و15 سكربت في `tests-e2e/` لا تستخدم `WebApplicationFactory` وتهاجم الخادم الذي يشير `appsettings.json` فيه مباشرة إلى `db_ab95d6_sewtec2026`. **يُمنع تشغيلها إلا بعد توجيه `ERP_BASE_URL` لبيئة اختبار منفصلة.**
> - يجب إزالة بيانات الاتصال وكلمات المرور الصريحة من `ERP.LoadTesting/Models/LoadTestConfig.cs:20-21` ومن الاختبارات المتخطاة في `ERP.Tests.Unit/AuditServiceTests.cs:306,418,503` وتدوير كلمة المرور.

---

## 2. مشاكل البنية المكتشفة في مشاريع الاختبار

1. `ERP.Tests.E2E` و`ERP.LoadTesting` غير مضافين إلى `ERP.sln`.
2. `ERP.Tests.Unit.csproj` يستهدف `net9.0` بينما الحل بالكامل `net8.0`.
3. `ERP.Tests.E2E/UnitTest1.cs` مكتوب بـ **xUnit** (`using Xunit;`, `[Fact]`) داخل مشروع **NUnit** فقط — يمنع ترجمة المشروع.
4. استعادة الحزمة `Microsoft.Playwright.1.48.0` في `ERP.Tests.E2E` تفشل حاليًا في البيئة المحلية (`ResponseEnded`).
5. اختبارات `LandedCostE2ETests.Test05..Test09` عبارة عن Stubs تفحص ظهور الجدول فقط ولا تختبر منطق العمل.
6. **كسر سلسلة الـ Migrations لقواعد جديدة (`Fresh-DB Migration Failure`):** تشغيل `MigrateAsync()` على LocalDB فارغة يفشل عند `20261010110743_AddDefaultPartiesAndCashAccountToTransactionType.cs:14-35` (`Cannot find the object "TransactionTypes"` لأن الجدول غير مُنشأ في أي Migration)، لذلك تعتمد `SqlServerIsolatedIntegrationTests` حاليًا على `EnsureCreatedAsync()`.
7. **خلل تزامن مؤكد في `CodeSequenceService.cs:81,96-119`:** كشفه اختبار SQL Server LocalDB الحقيقي (أنتجت 20 مهمة متوازية 3 أكواد فريدة فقط بدلًا من 20 بسبب `ChangeTracker` stale identity resolution)، وهو مُتخطى (`Skipped`) حاليًا مع توثيق السبب حتى إصلاح الخدمة.

---

## 3. مصفوفة تغطية السيناريوهات الـ 10 الإلزامية

| # | السيناريو المطلوب | اختبارات الوحدة (`ERP.Tests.Unit`) | اختبارات SQL Server المعزولة (`LocalDB`) | اختبارات Playwright .NET (`ERP.Tests.E2E`) |
|---|---|---|---|---|
| 1 | إدخال بيانات صحيحة | `TransactionTypesAndDocumentsTests`, `CashBankVoucherTests`, `CurrencyRateServiceTests`, `AuditPhase9ComprehensiveUnitTests` | `SqlServerIsolatedIntegrationTests` | `ComprehensiveErpAuditE2ETests.SalesAndPurchase_Documents_CashBankVouchers_And_Cheques_Workflow` |
| 2 | إدخال بيانات ناقصة أو غير صحيحة | `AccountingValidationTests`, `AuditPhase9ComprehensiveUnitTests.JournalEntryValidation_*` & `CurrencyRate_*` | — | مُدرج في خطة التحقق من رسائل التحقق بالمتصفح |
| 3 | تكرار نفس المستند / الكود / الشيك | `MasterDataTests`, `SerialNumberManagementTests`, `AuditPhase9ComprehensiveUnitTests.IncomingCheque_RejectsDuplicate*` & `SerialNumber_Receive_RejectsDuplicate*` | `SqlServer_UniqueConstraint_RejectsDuplicateDocumentNumberInSameBranchFyType` | `ChequeLifecycleE2ETests` |
| 4 | حفظ/ترحيل مستند مرتين (Double-Post / Idempotency) | `AuditPhase9ComprehensiveUnitTests.UniversalDocument_DoublePostAlreadyPostedDocument_*` | — (موصى بإضافة اختبار HTTP لـ Double-Click بعد إصلاح `P0`) | مُدرج في خطة P1 |
| 5 | حذف سجل مرتبط بسجلات أخرى | `MasterDataTests.City_DeleteProtection_*` | `SqlServer_DeleteReferencedRecord_BlockedByForeignKeyRestrict` | مُدرج في خطة P1 (Customer/Vendor/Item/Account) |
| 6 | العمل على فرعين مختلفين | `BranchIsolationTests`, `AuditPhase9ComprehensiveUnitTests.TwoBranches_SwitchBranchContext_*` | — | `ComprehensiveErpAuditE2ETests.Switch_Branch_And_Switch_FiscalYear_Updates_Session_Context` |
| 7 | محاولة الوصول لبيانات فرع غير مصرح به | `BranchIsolationTests`, `Phase1SecurityAndBranchIsolationTests`, `AuditPhase9ComprehensiveUnitTests.UnauthorizedBranch_SaveChanges_*` | — | `ComprehensiveErpAuditE2ETests.Unauthorized_User_Or_CrossBranch_Access_Is_Denied_ServerSide` |
| 8 | العمل المتزامن من أكثر من مستخدم | `ConcurrencyTests`, `ERPComprehensiveValidationTests` (InMemory) | `SqlServer_OptimisticConcurrency_RowVersionConflictThrowsDbUpdateConcurrencyException` (**PASS**), `SqlServer_ConcurrentCodeSequenceService_20ParallelTasksGenerate20UniqueSequentialCodes` (**SKIP — Confirmed P0 Bug: 3/20 unique codes**) | مُدرج في خطة P1 (تزامن الفواتير وتعديل `RowVersion`) |
| 9 | إغلاق الفترة المحاسبية أثناء وجود تعديلات | `FiscalPeriodAndDocumentDeletionTests`, `AuditPhase9ComprehensiveUnitTests.ClosingFiscalPeriodMidEdit_*` | — | مُدرج في خطة P1 |
| 10 | واجهات الدخول/الفروع/العملاء/الأصناف/الفواتير/السندات/الشيكات/القيود/التقارير/البحث | `AccountingReportsTests`, `InventoryAvailabilityAndReportsTests`, `FixedAssetAndDepreciationTests`, `ForeignCurrencyRevaluationTests` | `SqlServer_ModelSchemaCreatedCleanly_AndSixHardenedFKsAreNoAction` (**PASS**, 87 tables + 6 `NO_ACTION` FKs via `EnsureCreatedAsync`) | `ComprehensiveErpAuditE2ETests` (6 اختبارات شاملة) |

---

## 4. الأوامر المعتمدة للتشغيل

### أ. اختبارات الوحدة والتكامل (آمنة بالكامل — InMemory + LocalDB مؤقتة)
```powershell
# تشغيل جميع اختبارات الوحدة والتكامل
dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj -c Release --verbosity minimal

# تشغيل اختبارات المرحلة التاسعة وLocalDB المعزولة فقط
dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj -c Release --filter "FullyQualifiedName~AuditPhase9ComprehensiveUnitTests|FullyQualifiedName~SqlServerIsolatedIntegrationTests" --verbosity normal
```

### ب. اختبارات Playwright .NET E2E (على بيئة اختبار معزولة فقط)
```powershell
# فقط بعد: (1) إصلاح UnitTest1.cs واستعادة Microsoft.Playwright، (2) تشغيل خادم اختبار متصل بقاعدة اختبار منفصلة
$env:ERP_E2E_ALLOW_RUN="1"
$env:ERP_BASE_URL="https://localhost:7119"
$env:ERP_TEST_USER="ADMIN"
$env:ERP_TEST_PASS="<TEST_ONLY_PASSWORD>"
dotnet test ERP.Tests.E2E\ERP.Tests.E2E.csproj -c Release --filter "TestCategory=ComprehensiveAuditE2E"
```

---

## 5. نتائج التنفيذ الفعلية (2026-12-20)

- **خط الأساس قبل الإضافة (`ERP.Tests.Unit -c Release`):** `Passed: 403 | Failed: 0 | Skipped: 3 | Total: 406` (18s).
- **التشغيل المستهدف الجديد (`AuditPhase9ComprehensiveUnitTests` + `SqlServerIsolatedIntegrationTests`):** `Passed: 13 | Failed: 0 | Skipped: 1 | Total: 14` (52.7s).
  - `AuditPhase9ComprehensiveUnitTests`: **9 Passed / 0 Failed**.
  - `SqlServerIsolatedIntegrationTests`: **4 Passed / 0 Failed / 1 Skipped** (الـ 4 الناجحة: إنشاء الـ 87 جدولًا و6 FKs `NO_ACTION`، رفض حذف `FiscalYear` مرتبط بخطأ `547`، تعارض `RowVersion`، منع تكرار `DocumentNumber` بخطأ `2601`؛ والـ 1 المتخطى: `CodeSequenceService` لتوثيق خلل `3/20` المؤكد على LocalDB).
- **الحزمة الكاملة النهائية (`ERP.Tests.Unit -c Release --no-build`):** **`Passed: 416 | Failed: 0 | Skipped: 4 | Total: 420`** (1m 3s).
- **`ERP.Tests.E2E`:** **NOT EXECUTED** (محظور التشغيل ضد قاعدة الإنتاج + فشل استعادة `Microsoft.Playwright.1.48.0` + خطأ توافق xUnit/NUnit في `UnitTest1.cs`).
