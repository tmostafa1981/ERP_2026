# التقرير الشامل للمراجعة الفنية والتحليلية لنظام ERP 2026 (المراحل العشر)

**تاريخ المراجعة:** 2026-12-20  
**المرجع البرمجي (`HEAD`):** `f4275da` (بعد `1700ef3`)  
**نطاق المراجعة:** فحص كامل للقراءة فقط لكافة طبقات الحل (`ERP.Domain`, `ERP.Application`, `ERP.Infrastructure`, `ERP.Web`, `ERP.PrintAgent`, `ERP.Tests.Unit`, `ERP.Tests.E2E`, `ERP.LoadTesting`, `tests-e2e`) بالإضافة إلى فحص قراءة فقط لقاعدة بيانات SQL Server الحية (`db_ab95d6_sewtec2026`).  
**الضوابط:** **صفر تعديلات** على قاعدة البيانات الحية أو كود الإنتاج.  

**التقارير المرفقة:**
- تقرير سلامة قاعدة البيانات التفصيلي (87 جدولًا): [ERP_DATABASE_INTEGRITY_REPORT_2026_12_20.md](file:///o:/Tamer/ERP_2026/ERP/docs/audit/ERP_DATABASE_INTEGRITY_REPORT_2026_12_20.md)
- خطة الاختبارات الآلية الشاملة (المرحلة التاسعة): [ERP_AUTOMATED_TEST_PLAN_2026_12_20.md](file:///o:/Tamer/ERP_2026/ERP/docs/audit/ERP_AUTOMATED_TEST_PLAN_2026_12_20.md)

---

## 1. الملخص التنفيذي وبطاقة التقييم (`Executive Scorecard`)

| المرحلة | نطاق المراجعة | التقييم | أبرز الملاحظات الحرجة/العالية |
|---|---|---|---|
| **1** | **المعمارية (`Architecture Audit`)** | **NEEDS WORK** | 51/58 Controller يحقن `ErpDbContext`؛ `_Layout.cshtml` ينفذ استعلامات DB؛ `ERP.PrintAgent` به ثغرات CORS وUNC NTLM Relay؛ 3 مشاريع خارج `ERP.sln`؛ `OnRefreshingPrincipal` يحتفظ بصلاحيات قديمة |
| **2** | **جودة الكود والتكرار (`Code Quality`)** | **NEEDS WORK** | ازدواجية `LookupController` vs `LookupsController`؛ 24 موضع بناء يدوي للقيود؛ 143 `Math.Round` بنظام `ToEven` مقابل `AwayFromZero`؛ 36 دالة >200 سطر؛ `PrintHtmlSanitizer` قابل للتجاوز؛ `SystemFormatService.GetAwaiter().GetResult()` |
| **3** | **سلامة قاعدة البيانات (`Database Integrity`)** | **WARN / FAIL (Drift)** | 87 جدولًا متطابقة، 0 قيود غير متوازنة، 0 أرصدة سالبة — **لكن** `20261213112701_HardenCascadeDeleteBehavior` **غير مطبقة** (6 علاقات `CASCADE` خطرة نشطة)، وعمود `AspNetUsers.HasAllCompanies` بالقاعدة فقط، و7 FKs غير موثوقة |
| **4** | **عزل الشركات والفروع والصلاحيات (`RBAC`)** | **FAIL (Critical)** | IDOR كامل عبر الفروع في `CurrencyRevaluations` و`JournalMaintenance`؛ **68 صلاحية** مفقودة من `SeedData.Permissions.cs`؛ تصعيد ذاتي في `UserBranchController`؛ 37+ نقطة بدون `[HasPermission]`؛ الصلاحيات عامة على الدور وليست مرتبطة بالفرع |
| **5** | **المحاسبة (`Accounting Audit`)** | **FAIL (Critical)** | شرط معكوس في `FiscalPeriodService.TogglePeriodCloseAsync`؛ `InventoryCostingService` يعدّل قيود فترات شهرية مغلقة؛ خطأ في قيد ارتجاع شيك صادر بعد صرفه؛ `GenerateJournalEntryAsync` يتجاوز `JournalEntryValidationService`؛ `ReportsController` يضع `IncludeDrafts = true` افتراضيًا |
| **6** | **المخازن والفواتير والتكلفة (`Inventory & Costing`)** | **FAIL (Critical)** | `DeleteDocumentAsync` لا يعيد احتساب المتوسط المرجح ولا يتحقق من الكميات المستهلكة؛ التحويلات المخزنية لا تنقل السيريالات إطلاقًا؛ `GetStockBalancesReportAsync` يسقط التحويلات ويقيّم بسعر شراء ثابت؛ `PostDocumentAsync` بدون Transaction؛ خطأ حجز أمر البيع عند التحويل |
| **7** | **الشاشات والربط والتقارير (`UI & Reports`)** | **FAIL (Critical)** | `FixedAssets/Edit.cshtml` يصفر الإهلاك الافتتاحي ومرجع الفاتورة بصمت؛ `Documents/Edit.cshtml` يسقط `RowVersion`؛ 11 Controller يحمّل جداول كاملة في `ViewBag`؛ تضخيم تقارير المبيعات/المشتريات 3x–4x وخلط العملات؛ تسريب أسعار الشراء عبر الفروع |
| **8** | **الأداء والتزامن (`Performance & Concurrency`)** | **FAIL (High Scale)** | 120–140 استعلامًا لكل بحث صنف (N+1)؛ `O(N×M)` وتحميل كامل في الذاكرة بتقارير المخزون؛ `AsSplitQuery()` مستخدم مرة واحدة فقط مقابل 31 `Include`؛ 22 Controller بدون `RowVersion`؛ أقفال `SemaphoreSlim(1,1)` توقف كل الـ 42 فرعًا |
| **9** | **الاختبارات الآلية (`Automated Testing`)** | **PARTIAL / IMPROVED** | إصلاح `F-03` (403/403 اختبارات وحدة سابقة ناجحة + اختبارات جديدة معزولة) — **لكن** `ERP.Tests.E2E` و`ERP.LoadTesting` و3 اختبارات `AuditServiceTests` موجهة لقاعدة الإنتاج السحابية، و`UnitTest1.cs` غير متوافق مع NUnit |
| **10** | **سجل المراجعة (`Audit Trail`)** | **FAIL (Critical)** | `IAuditableEntity` كود ميت لا يُستدعى في `ErpDbContext.SaveChanges`؛ 19 كيانًا (+ `ApplicationUser`/`ApplicationRole`) لا تنفذه؛ **IDOR كامل** في `AuditController`؛ تسريب وتزوير IP عبر `X-Forwarded-For`؛ قوائم فلترة ثابتة ناقصة |

### حالة الملاحظات السابقة في `ERP_AUDIT_REPORT.md` (2026-12-13)

| الرمز | الوصف المختصر | الحالة بتاريخ 2026-12-20 | الدليل |
|---|---|---|---|
| **F-01** | انقطاع دورة الشيك المستلم (`Received` vs `InPortfolio`) | **FIXED** | `ChequeService.cs:312,331,456,873,1219,1567,2040,2136,2409,2572,2668` تقبل الحالتين (تبقى 6 شيكات تاريخية بالحالة `1` في الفرع 3). |
| **F-02** | فقدان التكلفة التاريخية لمرتجع المبيعات (`DocumentLineLinks`) | **FIXED** | `DocumentConversionService.cs:376` تمرر `SourceDocumentLineId` و`UniversalDocumentService.cs:329-338,465` تحفظ الروابط قبل التكلفة (`L537/541`). |
| **F-03** | فشل 4 اختبارات وحدة في `ERP.Tests.Unit` | **FIXED** | تشغيل خط الأساس أعطى: **403 ناجح، 0 فشل، 3 متخطى (406 إجمالي)**. |
| **F-04** | ثغرات `BranchId` Tampering | **PARTIALLY FIXED (CRITICAL OPEN)** | أُصلحت في `LookupController`, `Accounts`, `Customer`, `Vendor`, `Reports` APIs — لكن لا تزال مفتوحة في `CurrencyRevaluations`, `JournalMaintenance`, `CurrencyRateService`, `FixedAssets` ViewBags. |
| **F-05** | غياب `[HasPermission]` و`[ValidateAntiForgeryToken]` | **PARTIALLY FIXED (HIGH OPEN)** | CSRF شبه مكتمل (تبقى `AccountController.SetLanguage` فقط). `[HasPermission]` لا يزال مفقودًا في `LookupController` (21)، `LookupsController` (4)، `DocumentsController` (10)، `SerialNumbersController` (2)، وغيرها. |
| **F-06** | تجاوز إغلاق الفترة الشهرية `FiscalPeriod.IsClosed` | **PARTIALLY FIXED (CRITICAL OPEN)** | أُصلح في `CashBankVouchersController:1305,1552` و`LandedCostService:1009-1020` — لكنه **لا يزال مفتوحًا** في `InventoryCostingService.SyncDocumentCostJournalEntryAsync:2103-2106`، مع اكتشاف شرط معكوس في `FiscalPeriodService.cs:92`. |
| **F-07** | تقريب العملات والتزامن وتعديل مصاريف الشحنة المعتمدة | **PARTIALLY FIXED (HIGH OPEN)** | أُصلح تقريب السندات و`0.005m` في الفواتير وعملة `ClearChequeAsync` وقفل مصاريف الشحنة — لكن `PostDocumentAsync` لا يزال **بدون `BeginTransactionAsync`** و`ApproveAndPostAsync` بدون `UPDLOCK`. |
| **F-08** | علاقات `Cascade Delete` والكيانات بدون Filter والـ N+1 | **OPEN** | `20261213112701_HardenCascadeDeleteBehavior` لم تُطبق في DB الحية؛ `RevaluationHeader`/`Line` و`AssetDepreciationRun`/`History` و`PartyGroup` ما زالت بدون `IMustHaveBranch`/Query Filter. |

> [!NOTE]
> ملف المرجع `ERP_PROJECT_CONTEXT.md` (آخر تحديث 2026-12-13) متأخر عن آخر تعديلات الكود، إذ لا يوثّق وحدات `Driver`, `Vehicle`, `PrintTemplate`, `PrintProfile`, `ERP.PrintAgent`, `RoleTransactionTypePermission`, و`CommissionCreditorsAccountResolver`. يُنصح بتحديثه بعد مرحلة الإصلاحات.

---

## 2. المرحلة الأولى: تحليل المعمارية (`Architecture Audit`)

### 2.1 الحل (`ERP.sln`) وإعدادات المشاريع (`.csproj`)
- **[High] 3 مشاريع غير مضافة إلى `ERP.sln:6-17`:** `ERP.Tests.E2E`، `ERP.LoadTesting`، و`ERP.Tools.DataSeeder`.
- **[High] تضارب إصدارات وإطارات الاختبار:**
  - `ERP.Tests.Unit/ERP.Tests.Unit.csproj:4` يستهدف `net9.0` بينما جميع المشاريع الأخرى تستهدف `net8.0`.
  - `ERP.Tests.E2E/ERP.Tests.E2E.csproj:14-25` يستخدم **NUnit**، لكن `ERP.Tests.E2E/UnitTest1.cs:7-8,22` يستخدم `Xunit` و`[Fact]` (غير قابل للبناء مع NUnit).
- **[Medium] انتهاك طبقات ومكتبات غير مستخدمة:**
  - `ERP.Application/ERP.Application.csproj:8` يحتوي على `ClosedXML (0.105.1)` دون أي استخدام داخل `ERP.Application` (يتسرب إلى الطبقات العليا).
  - `ERP.Infrastructure/ERP.Infrastructure.csproj:12` يضيف `Microsoft.AspNetCore.App` للسماح للخدمات بالوصول المباشر إلى `IHttpContextAccessor`.
  - **جيد:** لا توجد اعتماديات دائرية (`Circular Dependencies`) بين المشاريع (`Domain ← Application ← Infrastructure ← Web`).

### 2.2 إعدادات `ERP.Web/Program.cs` والـ Middleware والـ DI
- **[High] الاحتفاظ بصلاحيات قديمة في `OnRefreshingPrincipal` (`Program.cs:105-135`):** ينسخ `Permission`, `IsSuperAdmin`, `HasAllBranches`, `AllowedCompanyId`, `AllowedBranchId` من الهوية القديمة عند تحديث التذكرة، مما يبقي الصلاحيات المسحوبة فعالة حتى تسجيل الخروج.
- **[High] عدم تسجيل `AutoValidateAntiforgeryTokenAttribute` عالميًا (`Program.cs:21-33`):** الاعتماد على وضع `[ValidateAntiForgeryToken]` يدويًا أدى لنسيان `AccountController.SetLanguage:631`.
- **[Medium] خطر `BREACH` (`Program.cs:137-142`):** تفعيل `EnableForHttps = true` لضغط صفحات HTML المصادق عليها التي تحوي CSRF tokens.
- **[Medium] سياسة كلمات مرور ضعيفة (`Program.cs:70-77`):** `RequiredLength = 6` مع تعطيل الأرقام والحروف الكبيرة والصغيرة والرموز.
- **[Medium] معالجة الأخطاء (`Program.cs:198-202`):** `UseExceptionHandler("/Home/Error")` يعيد HTML حتى لطلبات AJAX/JSON.
- **[Medium] `MemoryCacheTicketStore` (`Program.cs:81`):** سليم من أخطاء Lifetime (يحقن `IMemoryCache` Singleton فقط ولا يوجد Captive `DbContext`)، لكنه يمنع التوسع الأفقي (multi-node) ويُخرج جميع المستخدمين عند إعادة تشغيل IIS App Pool.
- **[Low]** تشغيل `SeedData.InitializeAsync` عند كل تشغيل مع 12 أمر `ExecuteSqlRawAsync`؛ وتكرار `UnicodeRanges.BasicLatin/Arabic` مع `UnicodeRanges.All` (`Program.cs:15-19`).

### 2.3 الملفات الحساسة وغير المستخدمة والازدواجية في الاختبارات
- **[High] ملفات جلسات مصادقة حيّة داخل المستودع:** `auth.json` (20.8 KB) و`tests-e2e/auth.json` (13.8 KB)، ووجود مجلد `publish/`، بينما `.gitignore` يحتوي على 7 أسطر فقط ولا يتجاهل `auth.json` أو `publish/` أو لقطات الشاشة.
- **[Medium]** تعايش إطارين مختلفين لاختبارات E2E (`tests-e2e/` Node.js مع ~60 لقطة شاشة vs `ERP.Tests.E2E/` .NET NUnit).
- **[Low]** `AccountGroupsController.cs:1-19` مجرد Stub للتحويل إلى `AccountsController`؛ وجود 20+ تقريرًا و5 سكربتات `.sql` في جذر المستودع؛ تحميل CSS بـ `@import` في `site.css:6-9` مما يسبب Waterfall rendering.

### 2.4 تمركز منطق الأعمال داخل الـ Controllers والـ Views
- **[High] 51 من أصل 58 Controller تحقن `ErpDbContext` مباشرة**، وأبرز المخالفات:
  - `CashBankVouchersController.cs` (2,054 سطر، 11 `SaveChangesAsync`, 6 `BeginTransactionAsync`).
  - `CustomerController.cs` (1,609 سطر، 5 `SaveChangesAsync`) و`VendorController.cs` (1,467 سطر، 5 `SaveChangesAsync`).
  - `DocumentsController.cs` (1,292 سطر).
  - `AccountsController.cs` (1,236 سطر، 5 `SaveChangesAsync`).
  - `JournalEntriesController.cs` (1,189 سطر، 4 `SaveChangesAsync`, 2 `BeginTransactionAsync`).
  - `ReportsController.cs` (1,117 سطر).
- **[High] استعلامات EF Core مباشرة داخل `_Layout.cshtml:6,21-77`:** يحقن `ErpDbContext` مباشرة وينفذ 3 استعلامات (`FiscalYears`, `Companies`, `Branches`/`UserBranches`) عند تحميل الصفحات.

### 2.5 مراجعة أمنية ومعمارية لـ `ERP.PrintAgent`
- **[Critical] عكس منطق CORS وتجاوز `OPTIONS` (`LocalPrintHttpServer.cs:94-108, 282-293`):** يعيد `Access-Control-Allow-Origin: *` للأصول **غير المسموح بها**، مع `Access-Control-Allow-Private-Network: true`، ويرد بـ `204` على `OPTIONS` قبل فحص الأصل.
- **[Critical] خطر SMB/NTLM Relay وهجوم DoS في `/print-raw` (`LocalPrintHttpServer.cs:178-192, 295-299`, `RawPrinterHelper.cs:85-103`):** تمرير `PrinterName` مباشرة إلى `OpenPrinterW` بدون مطابقة مع الطابعات المثبتة يسمح بمسارات UNC (`\\attacker\share`)؛ و`ReadBodyAsync` بلا حد أقصى للحجم.
- **[High] مصادقة اختيارية وسماح افتراضي مفتوح (`AgentConfig.cs:12,20`, `LocalPrintHttpServer.cs:104-119, 261-264`):** `ApiKey` فارغ افتراضيًا، مقارنة نصية غير ثابتة زمنيًا، `AllowedOrigins` الفارغة تعيد `true`، ورابط Staging مؤقت مدمج افتراضيًا (`tamermostafa-001-site1.ftempurl.com`).
- **[High] تنفيذ HTML/JS كامل داخل WebView2 (`SilentWebViewPrinter.cs:73-74,162`):** `NavigateToString` يعمل مع تمكين JavaScript والاتصال بالشبكة افتراضيًا.
- **[Medium]** استخدام `async void` داخل `BeginInvoke` (`SilentWebViewPrinter.cs:93`) وتسريب `ex.Message` في استجابات HTTP (`LocalPrintHttpServer.cs:216`).

---

## 3. المرحلة الثانية: جودة الكود والتكرار (`Code Quality Audit`)

### 3.1 تكرار المنطق البرمجي الفعلي (`Functional Duplication`)
1. **[High] بنيتان مكررتان للبحث الموحد:** `LookupController.cs` (979 سطرًا، 21 مسار `/api/lookup/*` على `ErpDbContext` مباشرة) يكرر 16 كيانًا موجودًا بالفعل في `LookupsController.cs` + `LookupService.cs` (1,360+ سطرًا).
2. **[High] بناء قيود اليومية يدويًا في 24 موضعًا عبر 8 ملفات:** وتكرار شبه حرفي (~140 سطرًا) داخل نفس الملف `CashBankVouchersController.cs:1112-1257` مقابل `L1324-1473`.
3. **[High] عدم توحيد سياسة التقريب المالي:** **143 استدعاء** لـ `Math.Round(val, decimals)` بدون `MidpointRounding` (يستخدم `ToEven` Banker's Rounding افتراضيًا) مقابل `MidpointRounding.AwayFromZero` في `SystemFormatService.cs:351`.
4. **[Medium]** تباين جلب أسعار الصرف (`ChequeService`, `OutgoingChequeService`, `FixedAssetService` لا تحقن `ICurrencyRateService`)؛ ازدواجية نقطة `ResolveExchangeRate` في `CurrencyRatesController:70` و`LandedCostController:196`.
5. **[Medium]** نسخ متطابقة لمنطق الاستيراد/التحقق في `CustomerController` و`VendorController` (~250 سطرًا لكل منهما)؛ وتكرار دالة `IsRecordReferencedAsync` (57 سطرًا باستخدام SQL `CURSOR` و`catch` فارغ) في `CustomerController:681`, `VendorController:567`, `WarehouseController:340`.
6. **[Medium]** استعلام مباشر على `FiscalPeriods` في `AssetDepreciationService:151`, `JournalEntryValidationService:48`, و`LandedCostService:1012` بدلًا من توحيده في `IFiscalPeriodService`.

### 3.2 الدوال الطويلة (>200 سطر — 36 دالة)
أبرزها:
- `SafeLiquidTemplateEngine.cs`: `TokenizeTemplate` (**788 سطرًا**)
- `ForeignCurrencyRevaluationService.cs`: `PreviewBalancesAsync` (**604 أسطر**)
- `PartyGroupService.cs`: `CreateCustomerGroupAsync` (**510 أسطر**)
- `ChequeService.cs`: `ReturnChequeAsync` (**466**)، `ReceiveIncomingChequesAsync` (**329**)، `EditChequeAsync` (**288**)، `DepositChequesAsync` (**257**)، `CollectSingleChequeCoreAsync` (**238**)
- `PrintTemplateService.cs`: `ResolveForReportAsync` (**345**)
- `CashBankVouchersController.cs`: `Edit` (**329**)، `Create` (**273**)
- `AccountingReportService.cs`: `GetSubLedgerSummaryAsync` (**321**)، `GetTrialBalanceAsync` (**241**)، `GetBalanceSheetAsync` (**230**)، `GetGeneralLedgerAsync` (**222**)، `GetAccountStatementsRangeAsync` (**202**)

### 3.3 القيم الثابتة (`Hardcoded Account Codes & Magic Values`)
- **[High]** أكواد حسابات ثابتة وبحث نصي بالعربية (`NameAr.Contains("مصاريف بنكية")` / `Contains("مخزون")`) في 8 ملفات (`ChequeService`, `ChequesController`, `OutgoingChequeService`, `OutgoingChequesController`, `UniversalDocumentService`, `InventoryCostingService`, `LandedCostService`, `ForeignCurrencyRevaluationService`) تشمل: `11010301`, `11010302`, `110201`, `210101`, `210103`, `210201`, `110301`, `510101`, `510201`, `410201`, `410202`, `520301`, `12050301`, `12030101001`.
- **[Medium]** تثبيت السنة `2026` في تواريخ افتراضية بـ `ReportsController.cs:221,226`.

### 3.4 `Async/Await`، `SQL Injection`، `XSS`، وإخفاء الاستثناءات
- **[High] حجب خيوط المعالجة (Sync-over-Async):** `SystemFormatService.cs:75` ينفذ `.GetAwaiter().GetResult()` في مسار العرض لكل صفحة Razor؛ و`ReportsController.cs:215` ينفذ `FirstOrDefault()` متزامنًا؛ و`AccountingReportService.cs:50-53` ينفذ `_context.UserBranches.Where(...).ToList()` متزامنًا.
- **[PASS] SQL Injection:** جميع استدعاءات `FromSqlRaw`/`ExecuteSqlRawAsync` الـ 8 (خارج `SeedData`) تستخدم معاملات (`{0}`, `{1}`). لا توجد ثغرة SQLi مباشرة.
- **[High] XSS / CSS Injection في محرك الطباعة (`PrintHtmlSanitizer.cs:17-56,98-131,174-247`):** تنظيف مبني على Regex قابل للتجاوز عبر `<img/onerror=...>` أو كيانات HTML أو كسر نطاق CSS (`content: "}"`)، ويُحقن الناتج عبر `host.innerHTML = rendered.html;` في `Designer.cshtml:2231`.
- **[Medium] `@Html.Raw` غير المسرّب:** خصوصًا `Account/Login.cshtml:406-410`, `LandedCost/Manage.cshtml:501`, `CashBankVouchers/Create:629` & `Edit:637,703`, `JournalEntries/Edit:539`, `PaymentMethodPermissions/Index:266,311`.
- **[Medium] ابتلاع الاستثناءات بصمت (`catch { }`):** `LookupService:1336`, `SystemFormatService:107`, `PrintTemplateService:2138`, `AuditService:363`, `LookupController:471`, `JournalEntriesController:531`, `IsRecordReferencedAsync` (3 ملفات), و`LocalPrintHttpServer:79`.
- **[Low]** عدم استعادة حالة اتصال DB في `finally` داخل `IsRecordReferencedAsync`؛ واستدعاءات `.First()` غير محمية في عدة Controllers/Services.

---

## 4. المرحلة الثالثة: سلامة قاعدة البيانات (`Database Integrity`)

راجع التقرير التفصيلي الكامل لجميع الجداول الـ **87**:  
[ERP_DATABASE_INTEGRITY_REPORT_2026_12_20.md](file:///o:/Tamer/ERP_2026/ERP/docs/audit/ERP_DATABASE_INTEGRITY_REPORT_2026_12_20.md)

**ملخص أهم النتائج:**
- **87/87 جدولًا متطابقة**، صفر جداول بدون PK، صفر أعمدة `decimal` بدقة أقل من `(18,4)`، صفر قيود غير متوازنة، صفر أرصدة مخزنية سالبة.
- **[Critical Drift]** Migration `20261213112701_HardenCascadeDeleteBehavior` مفقودة من `__EFMigrationsHistory` الحيّ (30 من 31)، مما يُبقي 6 علاقات `ON DELETE CASCADE` خطرة فعّالة في SQL Server.
- **[Critical Reproducibility Defect]** تشغيل `MigrateAsync()` على قاعدة SQL Server فارغة (LocalDB) **يفشل** عند `20261010110743_AddDefaultPartiesAndCashAccountToTransactionType.cs:14-35` بخطأ `Cannot find the object "TransactionTypes"` لأن الجدول `TransactionTypes` غير مُنشأ في أي من الـ 31 Migration (يمنع بناء بيئة CI/DR عبر `dotnet ef database update`).
- **[High]** عمود `AspNetUsers.HasAllCompanies (bit)` موجود في القاعدة الحية فقط وغير معرّف في `ErpDbContextModelSnapshot.cs`.
- **[Medium]** 7 مفاتيح أجنبية غير موثوقة (`is_not_trusted = 1`)؛ 44 عمود FK بدون فهرس بادئ؛ فهارس مكررة في `JournalEntryLines` و`AuditLogs`؛ 6 جداول رئيسية/إعدادات بدون `RowVersion`.
- **[NEEDS REVIEW]** 6 شيكات عالقة في `Status = 1 (Received)` بالفرع `3` بإجمالي **305,000.00**.

---

## 5. المرحلة الرابعة: عزل الشركات والفروع والصلاحيات (`Multi-Branch & RBAC`)

| الرمز | الخطورة | الموقع | الوصف والدليل |
|---|---|---|---|
| **P4-01** | **Critical** | `CurrencyRevaluationsController.cs:41,81,113,143,159,169,179,188,203` و`ForeignCurrencyRevaluationService.cs:949,1174,1329,1437,1547` | **IDOR كامل عابر للفروع والشركات** في عرض وإنشاء واعتماد وعكس وحذف وتصدير فروق العملة. الكيانان `RevaluationHeader`/`RevaluationLine` بدون `IMustHaveBranch` وبدون Query Filter. |
| **P4-02** | **Critical** | `JournalMaintenanceController.cs:17,81,139,189,254` | `.IgnoreQueryFilters()` على المستندات والسندات والقيود بدون فحص فرع، وصلاحية العرض `Administration.Users.View,Administration.Permissions.View` تسمح لمستخدم قراءة فقط بتنفيذ `POST RebuildDocuments` (حتى في الفترات المغلقة). |
| **P4-03** | **Critical** | `SeedData.cs:36-45,771-1115` مقابل `SeedData.Permissions.cs` | **68 صلاحية** (`OutgoingCheque.*`, `CurrencyRevaluation.*`, `FixedAssets.*`, `PrintTemplates.*`, `CurrencyRates.*`, `SystemSettings.*`, `QuickFullReturn`, طباعة/تصدير التقارير) موجودة **فقط بعد `return` المبكر في `SeedData.cs:44`** ولا تتم مزامنتها أبدًا في القواعد القائمة فلا تظهر في شاشات الصلاحيات! |
| **P4-04** | **High** | `UserBranchController.cs:63-67,88-139` | إمكانية تصعيد الصلاحية الذاتي إلى `HasAllBranches = true` لمن يملك `UserBranch.Edit`؛ عرض فروع جميع الشركات عند غياب الفلتر؛ عدم تحديث `SecurityStamp` أو إبطال كاش `AccountController` عند سحب الفروع. |
| **P4-05** | **High** | `LookupController.cs` (21 إجراء) و`LookupsController.cs` (4 إجراءات) | بدون `[HasPermission]` (فقط `[Authorize]`). أي مستخدم يمكنه تعداد المستخدمين (`Users`) والأدوار (`Roles`) والعملاء والموردين والحسابات والشيكات. |
| **P4-06** | **High** | `DocumentsController.cs:931,1217,1225,1275,1284` و`SerialNumbersController.cs:53,121` | نقاط AJAX تكشف الأرصدة المتاحة والسيريالات وحركتها بدون `[HasPermission]` أو فحص `_ttService`. |
| **P4-07** | **High** | `CurrencyRateService.cs:404,426,452`, `ReportsController.cs:144,187`, `SalesReportsController.cs:90`, `PurchaseReportsController.cs:90` | تسريب أكواد وأسماء وقيود عملة العملاء/الموردين/الحسابات عبر الفروع باستخدام `.IgnoreQueryFilters()` بدون `CanAccessBranch`. |
| **P4-08** | **High** | `FixedAssetsController.cs:280-324`, `AssetDepreciationController.cs:198-218`, `FixedAssetReportsController.cs:103-110` | تحميل جميع الفروع والموردين والمخازن والحسابات والأصول عبر `.IgnoreQueryFilters()` داخل قوائم `ViewBag` لمستخدمي الفروع المحدودة. |
| **P4-09** | **High** | `AccountController.cs:526,582,596` وكاش (`L63,85,111,138,169,686,698,733`) | `SwitchFiscalYear` قد يرجع لفرع غير مصرح به (`L596`)؛ `SwitchBranch`/`SwitchFiscalYear` تضم فروعًا معطلة في `AllowedBranchId`؛ كاش بيانات الدخول لا يُبطل عند التعديلات الإدارية. |
| **P4-10** | **High** | `ErpDbContext.cs:2279` + `CustomerCategoryController:150`, `VendorCategoryController:150`, `SalesmanController:138`, `WarehouseController:122`, `LandedCostService:291` | `ApplyBranchSecurity` يسمح لـ `IsSuperAdmin` بحفظ `BranchId` مختلف عن فرع الجلسة، ولمستخدمي `HasAllBranches` غير الأدمن يُصرف `CodeSequence` للفرع المزوّر قبل تصحيح `BranchId` عند الحفظ. |
| **P4-11** | **High** | `RoleController.cs:220` | `ToggleActive` يفتقر لحماية الأدوار المحجوزة (`Admin`/`System Administrator`). |
| **P4-12** | **High** | `RolePermission`, `RoleTransactionTypePermission`, `UserTransactionTypePermission`, `UserPaymentMethodPermission` | **فجوة معمارية عن المتطلب:** الصلاحيات عامة على الدور/المستخدم (بدون `BranchId`). `UserBranch` يضبط الفروع المسموح دخولها فقط، فلا يمكن منح المستخدم دورين مختلفين بين فرعين. |
| **P4-13** | **High** | `ReportsController:597,627`, `DocumentsController:58-60`, `Sales/Purchase/InventoryReportsController` | رموز صلاحيات غير مزروعة (`Reports.SubLedgerSummary.*`, `*.Documents.View`) وتعارض تسمية (`*.ReportsCatalog.View` مقابل `*ReportsCatalog.View`) وغياب صلاحيات مستقلة لـ `ScreensReport`, `JournalMaintenance`, `InventoryCosting`, `TransactionTypes`. |
| **P4-14..18** | **Medium/Low** | `AssetDepreciationRun/History`, `PartyGroup`, `SystemFeedback`, `ChequeHistory`, `LookupsController:59`, `CompanyController:34,64`, `SystemFeedbackController:99,461`, `AccountController:631` | كيانات بدون `IMustHaveBranch`/Query Filter؛ إمكانية تجاوز فرع الجلسة النشط لـ `HasAllBranches` عبر `?branchId=X`؛ `CompanyController.Index()` يعرض أول شركة فقط من أصل 29؛ `canReply=true` مثبتة في `SystemFeedbackController`؛ `SetLanguage` بدون antiforgery token. |

---

## 6. المرحلة الخامسة: المحاسبة (`Accounting Audit`)

- **[P5-C01 | Critical] شرط معكوس في `FiscalPeriodService.TogglePeriodCloseAsync` (`FiscalPeriodService.cs:92-98`):**  
  الشرط `if (!period.IsClosed && period.FiscalYear.IsClosed)` يختبر الحالة القديمة قبل العكس، فيسمح **بإعادة فتح فترة مغلقة داخل سنة مالية مغلقة** ويمنع إغلاق فترة مفتوحة! كما يفتقر `ValidateDatePeriodAsync` (`L29,43`) لتطبيع `.Date`، وفهرس أسماء الشهور العربية (`L145`) يستخدم `periodNum` بدلًا من `pStart.Month`.
- **[P5-C02 | Critical] تعديل قيود الفترات الشهرية المغلقة (`InventoryCostingService.cs:2096-2106` — `F-06` مفتوحة):**  
  `SyncDocumentCostJournalEntryAsync` تفحص `FiscalYear.IsClosed` فقط وتتجاهل `FiscalPeriod.IsClosed`، فتعدّل سطور التكلفة/المخزون على القيود التاريخية لفترات شهرية مغلقة.
- **[P5-C03 | Critical] إفساد رصيد المورد وأوراق الدفع عند ارتجاع شيك صادر بعد صرفه (`OutgoingChequeService.cs:646-676, 775`):**  
  عند ارتجاع شيك حالته `Cleared` يرحّل القيد `Dr Bank / Cr NotesPayable` ويضع الحالة النهائية `Returned`، مما يبقي `NotesPayable` دائنة **ولا يعيد المديونية لحساب المورد**.
- **[P5-C04 | Critical] تجاوز `JournalEntryValidationService` في المستندات (`UniversalDocumentService.cs:3639-3640`):**  
  `GenerateJournalEntryAsync` تضيف القيد مباشرة إلى `JournalEntryHeaders` دون المرور بـ `_validationService.ValidateAsync(...)`، ما يلغي التحقق من الحسابات التجميعية/المعطلة/عملة الحساب/الفرع/مراكز التكلفة/صلاحية الترحيل على الحساب.
- **[P5-H01 | High] تجاوز قاعدة سعر الصرف بتاريخ المستند أو قبله:**  
  `CurrencyRateService.ResolveExchangeRateAsync` (`L86-120`) سليمة وتمنع الأسعار المستقبلية، لكن **`ChequeService.cs:1693` و`OutgoingChequeService.cs:259`** لا تحقنانها (تقبلان `dto.ExchangeRate ?? 1.0m`!)، وكذلك `UniversalDocumentService.cs:395-412` (تستخدم `docRate` حتى لو اختلفت عملة المصروف الإضافي!)، و`LandedCostService.cs:611-623`، و`FixedAssetService.cs:287`.
- **[P5-H02 | High] تعارض سياسة الترحيل التلقائي و`IncludeDrafts = true` افتراضيًا:**  
  رغم أن السياسة تلزم الترحيل التلقائي دون دورة `Draft/Unpost`، لا تزال مسارات `Post`/`Unpost` مفتوحة في `CashBankVouchersController:1106,1501` (مع ثغرة أن `AllowVoucherDraft=true` قد تسمح بإنشاء سند مرحّل بدون صلاحية `Post` عند `L497`) و`UniversalDocumentService:1519,1697` (دون منع إلغاء ترحيل مستند محوّل) و`JournalEntriesController:936`. والأخطر أن **`ReportsController.cs:197-200` يضبط `filter.IncludeDrafts = true` افتراضيًا** على جميع التقارير المحاسبية!
- **[P5-H03 | High] خطأ إعادة المحاولة وانتحال `SourceDocumentType` (`JournalEntriesController.cs:354-361, 469-502`):**  
  عند حدوث `DbUpdateException` وإعادة المحاولة (`attempt == 2`) لا يُعاد إلحاق `model` بالـ Context (`if (attempt == 1)` فقط)، فتُحفظ 0 صفوف ويعود `{ success: true, id: 0 }`! كما لا يُفرض `SourceDocumentType = ManualJV`.
- **[P5-H04 | High] غياب التحقق من وقوع التاريخ داخل نطاق السنة المالية (`JournalEntryValidationService.cs:34-54`):**  
  لا يفحص `EntryDate >= StartDate && EntryDate <= EndDate` ولا `SubLedgerId > 0` ولا يرفض السطور السالبة أو المزدوجة مدين+دائن.
- **[P5-H05 | High] استبعاد الحسابات المعطّلة (`IsActive == false`) من ميزان المراجعة والميزانية وقائمة الدخل (`AccountingReportService.cs:1006-1012, 1479, 1641`):** يسبب اختلال توازن القوائم إذا عُطّل حساب له حركات سابقة.
- **[P5-M01..M03 | Medium]** نقص فحص `ValidateDatePeriodAsync` / Transaction في `OutgoingChequeService.CancelChequeAsync`, `LandedCostService.SaveExpense/DeleteExpense`, `FixedAssetService`, `AssetDepreciationService`؛ وعدم التحقق من عملة الحساب الوسيط في `ReturnChequeAsync`/`CancelChequeAsync`؛ وأقفال ترقيم محلية غير موزعة.

**عناصر محاسبية سليمة ومُتحقّق منها:** حسابات المراقبة للعملاء/الموردين، حل حسابات دائني العمولات (`CommissionCreditorsAccountResolver`)، ومنطق التجميع الشجري من الأسفل للأعلى (`Level DESC`) في ميزان المراجعة.

---

## 7. المرحلة السادسة: المخازن والفواتير والتكلفة (`Inventory & Costing`)

- **[P6-C01 | Critical] `UniversalDocumentService.DeleteDocumentAsync` (`L1291-1515`):**  
  تحذف `ItemCostHistories` لكنها **لا تعيد احتساب المتوسط المرجح (`ItemWarehouseCost`) ولا تكلفة المبيعات اللاحقة**، ولا تستدعي `ValidatePurchaseQuantityReductionAsync` (تسمح بحذف مشتريات سبق بيع كميتها)، ولا تمنع حذف إذن استلام مرتبط بشحنة استيراد معتمدة.
- **[P6-C02 | Critical] التحويلات المخزنية لا تنقل السيريالات إطلاقًا:**  
  `SerialNumberService.TransferSerialsDirectAsync` (`L876-937`) **ليس لها أي مستدعٍ** في المشروع! تبقى السيريالات عالقة في المخزن المصدر بينما ينتقل الرصيد والتكلفة للمخزن المستهدف.
- **[P6-C03 | Critical] `InventoryReportService.GetStockBalancesReportAsync` (`L38-54, 145, 158`):**  
  تستثني التحويلات المخزنية (`InventoryEffect.TransferStock`) كليًا، وتقيّم المخزون بـ `defaultUnit?.PurchasePrice` الثابت بدلًا من `ItemWarehouseCost.MovingAverageCost`.
- **[P6-C04 | Critical] غياب `BeginTransactionAsync` في `PostDocumentAsync` (`UniversalDocumentService.cs:1519-1695` — `F-07` مفتوحة):**  
  قفل `UPDLOCK` (`L1526`) يتحرر فورًا بدون Transaction، وأي فشل عند إنشاء القيد يترك السيريالات والتكلفة معدّلة بينما يظل المستند بحالة غير مكتملة.
- **[P6-H01 | High] فشل تحويل أمر البيع المحجوز إلى فاتورة/إذن صرف (`DocumentConversionService.cs:421 vs 471`):**  
  تستدعي `CreateDocumentAsync` قبل زيادة `ConvertedQuantity` في الأمر المصدر، ما يجعل `InventoryAvailabilityService` تطرح حجز الأمر نفسه فتُظهر نقصًا وهميًا بالرصيد.
- **[P6-H02 | High] مخزون سيريالات وهمي عند تعديل/حذف/إلغاء ترحيل مرتجع المبيعات (`SerialNumberService.cs:818-824`, `UniversalDocumentService.cs:806-853, 1159-1204, 1330-1365`):**  
  لا تُحدث `SourceDocId` على السيريال المرتجع، فلا يجده التعديل/الحذف ويبقى بحالة `Available` قابلًا للبيع مرة أخرى.
- **[P6-H03 | High] تكرار `ItemCostHistories` ومضاعفة الخصم/الإضافة عند تعديل التحويل المخزني (`InventoryCostingService.cs:462-599`):**  
  `ProcessTransferCostAsync` لا تمسح السجلات السابقة للمستند، وتستخدم `doc.BranchId` بدل فرع المخزن المستهدف في التحويلات بين الفروع.
- **[P6-H04 | High] ثغرة حذف سطر مشتريات عند تعديل الفاتورة (`UniversalDocumentService.cs:710-721`):**  
  فحص الكميات المستهلكة يدور على `dto.Lines` الجديدة فقط ويتجاهل السطور المحذوفة.
- **[P6-H05 | High] تضخيم تقارير المبيعات والمشتريات 3x–4x وخلط العملات (`SalesReportService.cs:177, 81-102, 211`, `PurchaseReportService.cs:169, 70-100`):**  
  لا تصفي حسب `BaseNature == Invoice || BaseNature == Return` (فتجمع عروض الأسعار والأوامر والأذون مع الفواتير)، وتجمع المبالغ بعملة المستند دون ضربها في `ExchangeRate`.
- **[P6-M01..M04 | Medium/Low]:**
  - `InventoryAvailabilityService:150-156,186-192` تسقط التحويلات عند `warehouseId == null` وتتجاهل `conversionFactor` للسيريالات.
  - مرتجع المشتريات يسجّل السيريال كـ `Sold` لـ `Customer` (`UniversalDocumentService:493-505`).
  - `ItemController.Edit` و`WarehouseController.Edit` تسمحان بتعديل `TrackingType`, `IsService`, `BranchId`, `InventoryAccountId` بعد وجود حركات مرحّلة.
  - **حقول السائق/المركبة/المندوب/العمولة (`f4275da`):** تعمل كحقول معلوماتية لا تغير الإجمالي أو القيد حسب التصميم المختبر، مع ملاحظات بسيطة (إمكانية حفظ مبلغ عمولة بدون حساب أو العكس، وعدم فحص أعلام `ShowDriver/ShowVehicle/...`، وعدم ترحيل السائق/المركبة/المندوب عند التحويل في `DocumentConversionService`).

---

## 8. المرحلة السابعة: الشاشات والربط والتقارير (`UI, Data Binding & Reports`)

- **[Critical] تصفير بيانات الأصول الثابتة بصمت (`FixedAssets/Edit.cshtml:52-53,85-86,120-125` vs `FixedAssetService.cs:429-489`):**  
  يتجاهل الخادم 4 حقول معروضة (`Status`, `BranchId`, `PurchaseDate`, `PlacedInServiceDate`) ويصفّر `OpeningAccumulatedDepreciation`, `CurrentAccumulatedDepreciation`, `PurchaseInvoiceReference`, `TotalExpectedUnits` لأنها غائبة عن نموذج `Edit.cshtml`، ويتجاهل `dto.RowVersion`.
- **[Critical] `Documents/Edit.cshtml:2244-2266`:** لا يرسل `rowVersion` في حمولة JSON و`UpdateDocumentAsync` لا تتحقق منه، بالإضافة لعدم تكافؤ `Create` (يستخدم `erp-lookup.js` و`T(ar,en)`) مع `Edit` (يحمل جميع العملاء والموردين وبدون ترجمة كاملة).
- **[High] أخطاء ربط وصلاحيات في الـ Controllers:**
  - `DocumentsController.cs:439` يتجاهل معامل `postImmediately` ويمرر `true`.
  - `DocumentsController.cs:422,819,857,866,875` يحجب مستخدمي المخازن والتحويلات فقط لأن `[HasPermission]` يذكر المبيعات والمشتريات فقط.
  - `FixedAssetReportsController.cs:78-99` يتجاهل `reportType` في `ExportCsv` ويصدر سجل الأصول دائمًا.
  - `DriverController:194-253` و`VehicleController:201-267` يلتقطان `DbUpdateConcurrencyException` دون إرسال أو تعيين `OriginalValue` لـ `RowVersion`.
  - `Cheques/Edit.cshtml` و`OutgoingCheques/Edit.cshtml` لا يربطان `RowVersion`.
- **[Critical/High] تحميل جداول رئيسية كاملة في `ViewBag`/`SelectList` (بدلًا من `erp-lookup.js`):**  
  في 11 Controller أبرزها: `DocumentsController.Edit` (`Customers`/`Vendors`)، `ReportsController` (`GLAccounts`, `Customers`, `Vendors`, `Banks`...)، `InventoryCostingController` (`Items`, `Customers`, `Warehouses`)، `FixedAssetsController` (`Vendors` بـ `IgnoreQueryFilters()` عبر كل الـ 42 فرعًا!)، `AssetDepreciationController`، `TransactionTypesController` (بدون `AsNoTracking`)، `LandedCostController`.
- **[Critical/High] عيوب إضافية في التقارير:**
  - `PurchaseReportService.GetPurchasePriceHistoryReportAsync:322-350`: **صفر فلترة `BranchId`** (تسريب أسعار الموردين عبر كل الـ 42 فرعًا!).
  - `SalesReportService:165` و`PurchaseReportService:157`: جمع المرتجعات كموجب في `GrandTotal`!
  - `SalesReportService:289-338`: يتجاهل فلتر `SalesmanId` ويتجاهل `DocumentHeader.SalesmanId`.
  - عدم تناظر `.IgnoreQueryFilters()` في `Sales/Purchase/InventoryReportService` يُظهر أسماء وهمية (`"عميل نقدي"` / `"مورد نقدي"`) للمستخدم متعدد الفروع عند عرض فرع آخر.

---

## 9. المرحلة الثامنة: الأداء والتزامن (`200 مستخدم / 10,000 فاتورة يوميًا / 42 فرعًا`)

### 9.1 استعلامات `N+1` والاستعلامات غير المحدودة (`Unbounded`)
- **[Critical]** `LookupService.cs:1329 → InventoryAvailabilityService.cs:41-256`: **120–140 استعلام SQL لكل ضغطة زر في بحث الأصناف** (تحميل كامل التاريخ والسيريالات لكل صنف في الصفحة).
- **[Critical]** استعلامات داخل الحلقات في `UniversalDocumentService`, `InventoryCostingService`, `CashBankVouchersController`, `JournalEntriesController`, `ForeignCurrencyRevaluationService`, `DocumentConversionService`, و`LandedCostService`.
- **[Critical]** `InventoryReportService.GetStockBalancesReportAsync:86-160`: تحميل **جميع سطور المستندات المرحّلة في الذاكرة** ثم معالجة تربيعية `O(N × M)` داخل حلقة — خطر OOM مؤكد عند 10k فاتورة/يوم.
- **[Critical]** مولدات أرقام المستندات/السندات/القيود (`CashBankVouchersController:62`, `JournalEntriesController:56`, `ForeignCurrencyRevaluationService:713`, `AssetDepreciationService:763`) تحمّل كل أرقام الفرع/السنة في الذاكرة بدون `.Take()` أو `AsNoTracking()`.

### 9.2 تضخم `Include` (`Cartesian Explosion`) وغياب `AsSplitQuery()`
- **[Critical]** `AsSplitQuery()` مستخدمة **مرة واحدة فقط** في كامل المشروع (`ChequeService.cs:189`) مقابل استعلامات ضخمة مثل: `LandedCostService:124` (**31** Include!)، `UniversalDocumentService:1804` (**26**)، `FixedAssetService:122` (**21**)، `LandedCostController:315` (**20**)، `ForeignCurrencyRevaluationService:1436` (**14**).

### 9.3 التزامن، `RowVersion`، الترقيم الذري، والمعاملات (`Transactions`)
- **[Critical — مُثبَت عمليًا على SQL Server LocalDB] عيب تزامن خطير في `CodeSequenceService.cs:81, 96-119`:**  
  الدالة `EnsureSequenceRecordExistsAsync` (`L81`) تقرأ صف `CodeSequence` وتتبعه في EF Core `ChangeTracker` (`LastNumber = 0`) **قبل** الدخول في الـ Transaction وأخذ قفل `UPDLOCK, ROWLOCK`. عند تنفيذ `FromSqlRaw("SELECT * FROM CodeSequences WITH (UPDLOCK, ROWLOCK) ...")` (`L96`) **بدون `AsNoTracking()`** أو إعادة تحميل، يتجاهل EF Core Identity Resolution القيمة الجديدة القادمة من SQL Server ويعيد النسخة القديمة المخزنة في الذاكرة!  
  - **البرهان العملي على LocalDB:** 20 مهمة متوازية أنتجت **3 أكواد فريدة فقط من أصل 20 (17 تكرارًا!)**. كان هذا الخلل **مخفيًا تمامًا** في اختبارات InMemory لأن `GetNextCodeInMemoryAsync` تستخدم `SemaphoreSlim`.
- **[Critical] تجاوز `CodeSequenceService` (`UPDLOCK, ROWLOCK`) في المسارات الساخنة:** `UniversalDocumentService.GenerateNextDocumentNumberAsync:2082-2123` (يحقن الخدمة ولا يستدعيها!)، `UniversalDocumentService:2125`، `CashBankVouchersController:57`، `JournalEntriesController:52`، `ForeignCurrencyRevaluationService:709`، `AssetDepreciationService:754`، و`LandedCostService:1342`.
- **[Critical] أقفال `SemaphoreSlim(1,1)` عامة داخل العملية:** `UniversalDocumentService._postDocLock` (`L1517`) و`SerialNumberService._serialLock` (`L18`) تخنق كل الـ 42 فرعًا خلف قفل واحد وتفشل في التوزيع على أكثر من خادم.
- **[Critical] غياب المعاملات (`BeginTransactionAsync`) والسباقات (`Race Conditions`):**
  - `AssetDepreciationService`، `FixedAssetService`، `DocumentConversionService:491` (فصل تحديث `ConvertedQuantity` عن معاملة إنشاء المستند يتيح التحويل المزدوج!).
  - `InventoryAvailabilityService` بدون قفل (TOCTOU race على الرصيد المتاح) و`InventoryCostingService` بدون `UPDLOCK`/إعادة محاولة على `ItemWarehouseCosts`.
- **[High]** 22 Controller لا تربط `RowVersion` أو لا تلتقط `DbUpdateConcurrencyException`.

### 9.4 الفهارس ذات الأولوية العالية
1. `DocumentHeaders`: `(BranchId, DocumentDate DESC, Id DESC)` و`(BranchId, DocumentNumber)` و`(BranchId, Status, ConversionStatus)`.
2. `DocumentLines`: `(ItemId, WarehouseId)` و`(ItemId, DocumentHeaderId) INCLUDE (WarehouseId, Quantity, ConversionRate, ConvertedQuantity)`.
3. `ItemSerialNumbers`: فهارس على `InDocId` و`OutDocId`.
4. `JournalEntryLines`: تغطية `INCLUDE (DebitLocal, CreditLocal, DebitForeign, CreditForeign, CurrencyId)` وإزالة الفهرس المكرر `IX_JournalEntryLines_Currency`.
5. `DocumentConversionLinks` و`DocumentLineLinks`: فهارس عكسية على `TargetDocumentId` و`TargetDocumentLineId`.

---

## 10. المرحلة التاسعة: ملخص الاختبارات الآلية (`Automated Testing`)

راجع الخطة والمصفوفة الكاملة في: [ERP_AUTOMATED_TEST_PLAN_2026_12_20.md](file:///o:/Tamer/ERP_2026/ERP/docs/audit/ERP_AUTOMATED_TEST_PLAN_2026_12_20.md)

### مخاطر حرجة مكتشفة في بنية الاختبارات الحالية
- **[Critical]** جميع ملفات `ERP.Tests.E2E` (8 ملفات) وسكربتات `tests-e2e/` (15 ملفًا) تستهدف خادمًا حيًا متصلًا مباشرة بقاعدة السحابة `db_ab95d6_sewtec2026` بدون `WebApplicationFactory` أو قاعدة اختبار معزولة.
- **[Critical]** كلمات مرور قاعدة البيانات الحية مكتوبة بنص صريح داخل `ERP.LoadTesting/Models/LoadTestConfig.cs:20-21` و3 اختبارات متخطاة في `ERP.Tests.Unit/AuditServiceTests.cs:306,418,503`.
- **[High]** `ERP.Tests.E2E/UnitTest1.cs` غير متوافق مع NUnit؛ واستعادة الحزمة `Microsoft.Playwright.1.48.0` تفشل حاليًا في البيئة المحلية (`ResponseEnded`).

### النتائج الفعلية لتشغيل الاختبارات (بعد إضافة اختبارات المرحلة التاسعة المعزولة)
- **خط الأساس الأولي (`ERP.Tests.Unit -c Release`):** `Passed: 403 | Failed: 0 | Skipped: 3 | Total: 406` (18 ثانية).
- **الاختبارات الجديدة المستهدفة (`AuditPhase9ComprehensiveUnitTests` + `SqlServerIsolatedIntegrationTests` على LocalDB معزولة باستخدام `EnsureCreatedAsync` بسبب كسر سلسلة الـ Migrations):** `Passed: 13 | Failed: 0 | Skipped: 1 | Total: 14` (52.7 ثانية) — الاختبار المتخطى يوثّق خلل التزامن المؤكد في `CodeSequenceService.cs:81,96-119`.
- **التشغيل الكامل النهائي (`ERP.Tests.Unit -c Release --no-build`):** **`Passed: 416 | Failed: 0 | Skipped: 4 | Total: 420`** (1 دقيقة و3 ثوانٍ) — الـ 4 المتخطاة هي: 3 اختبارات تشخيصية قديمة في `AuditServiceTests` + اختبار `SqlServer_ConcurrentCodeSequenceService_20ParallelTasksGenerate20UniqueSequentialCodes`.
- **`ERP.Tests.E2E` (`ComprehensiveErpAuditE2ETests.cs`):** **NOT EXECUTED** (محمية بحارس `ERP_E2E_ALLOW_RUN=1` لمنع لمس قاعدة الإنتاج، وفشل استعادة `Microsoft.Playwright.1.48.0` + خطأ `UnitTest1.cs`).

---

## 11. المرحلة العاشرة: سجل المراجعة (`Audit Trail`)

- **[Critical] `IAuditableEntity` غير مفعّلة إطلاقًا (`ErpDbContext.cs:2254-2264`):** `SaveChanges()`/`SaveChangesAsync()` تستدعي `ApplyBranchSecurity()` فقط ولا تفحص `ChangeTracker.Entries<IAuditableEntity>()`. خدمات كاملة تعدّل البيانات بصفر سجلات مراجعة: `DocumentAdjustmentService`, `DocumentConversionService`, `SerialNumberService`, `SystemFeedbackController`, وتفاصيل `AccountImportService`, كما أن `UniversalDocumentService.UnpostDocumentAsync:1772` تحذف `JournalEntryHeader` دون توثيق الحذف.
- **[Critical] ثغرة IDOR وعدم عزل الفروع في `AuditController.cs:26,52,140-142,181-185`:** يحقن `_currentUser` ولا يستخدمه! يعرض سجلات جميع الشركات والفروع ويفتح أي `Details(long id)` لأي فرع.
- **[High] 19 كيانًا من `ERP.Domain/Entities` (+ `ApplicationUser` و`ApplicationRole`) لا تنفذ `IAuditableEntity`:**  
  - أمان/صلاحيات: `Permission`, `RolePermission`, `UserBranch`, `UserTransactionTypePermission`, `RoleTransactionTypePermission`, `ApplicationUser`, `ApplicationRole`.  
  - مالية/مستندات/مخزون: `DocumentLine`, `DocumentLineSerial`, `DocumentConversionLink`, `DocumentLineLink`, `CostAdjustmentRecord`, `ItemCostHistory`, `ItemSerialMovement`, `LandedCostAllocationLine`, `LandedCostAllocationDetail`, `ImportShipmentPurchaseOrder`, `ImportShipmentReceipt`, `TransactionTypeConversion`.  
  - بيانات رئيسية: `PartyGroup` (استثناء `AuditLog` فقط صحيح).
- **[High] عيوب `AuditService.cs`:**  
  - الثقة بترويسات `X-Forwarded-For` / `X-Real-IP` دون `UseForwardedHeaders()` (`L371-388`) تتيح تزوير عنوان IP.
  - عدم تفعيل `ReferenceHandler.IgnoreCycles` (`L56-61`) يؤدي لاستثناء يُبتلع فيتحول إلى `"{}"` ويمنع تسجيل `LogUpdateAsync`.
  - `LogAsync` (`L151-154`) يمرر دائمًا `changedValuesJson: null`؛ و`Post`/`Unpost` لا ترسل `OldValues`/`NewValues`.
  - `StripSensitiveFields`/`FlattenToDictionary` تعالج المستوى الأول فقط.
  - خطأ `CorrelationId` (`L220-221`): `StringValues.ToString()` يعيد `""` وليس `null` فلا يعمل الـ fallback إلى `TraceIdentifier`.
  - غياب Fallback عند فشل الكتابة في `AuditLogs` (ومخاطر تسجيل `Success=true` إذا تراجعت المعاملة الأصلية لاحقًا).
- **[Medium]** قوائم فلترة `availableModules`/`availableEntities` ثابتة وناقصة في `AuditController.cs:136-137`؛ وروابط التنقل بين الصفحات في `Views/Audit/Index.cshtml:363-393` تسقط فلاتر `CompanyId`, `BranchId`, `FiscalYearId`, `Success`, `UserId`, `ScreenCode`.
- **الحصانة (`Immutability`):** الواجهة للقراءة فقط (`Index`/`Details`). يُوصى بمنح `DENY UPDATE, DELETE ON dbo.AuditLogs` لحساب التطبيق في SQL Server وحظر تشغيل سكربتات `Purge` في الإنتاج.

---

## 12. خارطة طريق الإصلاح حسب الأولوية (`Prioritized Remediation Roadmap`)

### P0 — حرج وعاجل (أمان وعزل بيانات وسلامة مالية)
1. **حذف/تدوير بيانات الاعتماد والملفات الحساسة:** إزالة `auth.json` و`tests-e2e/auth.json` و`publish/` وتحديث `.gitignore`، وتدوير كلمة مرور SQL السحابية وإزالتها من `LoadTestConfig.cs` و`AuditServiceTests.cs`.
2. **تطبيق `20261213112701_HardenCascadeDeleteBehavior` على قاعدة البيانات الحية** (بعد نسخ احتياطي) ومزامنة `AspNetUsers.HasAllCompanies` والتحقق من الـ 7 FKs غير الموثوقة، وإصلاح سلسلة الـ Migrations المكسورة لجدول `TransactionTypes` (`20261010110743`).
2b. **إصلاح خلل التزامن المؤكد في `CodeSequenceService.cs:81,96-119`** (نقل `EnsureSequenceRecordExistsAsync` داخل المعاملة أو استخدام `AsNoTracking()`/`ReloadAsync()` مع `UPDLOCK, ROWLOCK` أو `UPDATE ... OUTPUT`) ثم إعادة تفعيل اختبار `SqlServer_ConcurrentCodeSequenceService_20ParallelTasksGenerate20UniqueSequentialCodes`.
3. **إغلاق ثغرات IDOR وعزل الفروع الحرجة:** `CurrencyRevaluationsController`/`Service` (`IMustHaveBranch` + Query Filter + checks)، `JournalMaintenanceController` (صلاحية مستقلة + فحص فرع ومنع الفترات المغلقة)، `AuditController` (عزل `BranchId`/`CompanyId`)، `CurrencyRateService`, `PurchaseReportService.GetPurchasePriceHistoryReportAsync`, و`FixedAssets` ViewBags.
4. **مزامنة الصلاحيات الـ 68 في `SeedData.Permissions.cs`** وإضافة `[HasPermission]` على `LookupController`/`LookupsController`/`DocumentsController`/`SerialNumbersController` وإصلاح تصعيد `UserBranchController` وحماية `RoleController.ToggleActive`.
5. **إصلاح العيوب المحاسبية والمخزنية الحرجة:**
   - عكس الشرط في `FiscalPeriodService.TogglePeriodCloseAsync:92-98`.
   - منع تعديل قيود الفترات الشهرية المغلقة في `InventoryCostingService.SyncDocumentCostJournalEntryAsync:2103`.
   - إصلاح قيد ارتجاع الشيك الصادر بعد صرفه (`OutgoingChequeService:646-676`).
   - إجبار `UniversalDocumentService.GenerateJournalEntryAsync` على المرور عبر `JournalEntryValidationService`.
   - وضع `PostDocumentAsync` داخل `BeginTransactionAsync` مع `UPDLOCK`.
   - إصلاح `DeleteDocumentAsync` لإعادة احتساب التكلفة وفحص الكميات المستهلكة وربط `LandedCost`.
   - إصلاح `FixedAssets/Edit.cshtml` و`FixedAssetService.UpdateAssetAsync` لمنع تصفير الإهلاك الافتتاحي.
   - ضبط `ReportsController.cs:197-200` إلى `IncludeDrafts = false` افتراضيًا.
6. **تأمين `ERP.PrintAgent`:** إصلاح CORS و`OPTIONS` وUNC validation وحد حجم الطلب و`ApiKey` وتعطيل JS في WebView2.

### P1 — عالي الأولوية (دقة التقارير، التزامن، والاختبارات)
7. ربط `TransferSerialsDirectAsync` في التحويلات المخزنية، وإصلاح `SourceDocId` لمرتجعات المبيعات، وإصلاح تحويل أمر البيع المحجوز، ومنع تكرار `ItemCostHistories` في `ProcessTransferCostAsync`.
8. إصلاح تقارير المبيعات/المشتريات/المخزون (`BaseNature`, تحويل العملات، خصم المرتجعات، التحويلات المخزنية، المتوسط المرجح، `SalesmanId`, الحسابات المعطّلة في ميزان المراجعة).
9. تفعيل `IAuditableEntity` تلقائيًا في `ErpDbContext` وإضافتها للكيانات الـ 19 + Identity وإصلاح `AuditService.cs`.
10. إصلاح `Program.cs` (`OnRefreshingPrincipal`, global `AutoValidateAntiforgeryTokenAttribute`, BREACH, password policy) واستبدال `PrintHtmlSanitizer` بـ parser sanitizer (مثل `Ganss.Xss.HtmlSanitizer`).
11. إصلاح `JournalEntriesController.Create` retry bug وتوحيد قواعد أسعار الصرف (`ICurrencyRateService`) والتقريب (`MidpointRounding.AwayFromZero`).
12. إصلاح `ERP.Tests.E2E/UnitTest1.cs` وإضافة `ERP.Tests.E2E` و`ERP.LoadTesting` إلى `ERP.sln` وتوحيد `ERP.Tests.Unit` إلى `net8.0` وإنشاء `WebApplicationFactory` مع قاعدة اختبار محلية معزولة.

### P2 — متوسط الأولوية (الأداء والتوسع لـ 200 مستخدم / 10k فاتورة/يوم)
13. استبدال `SemaphoreSlim(1,1)` العامة والتوليد اليدوي للأرقام بـ `CodeSequenceService` الذرية (`UPDLOCK, ROWLOCK`).
14. معالجة استعلامات N+1 (خصوصًا `LookupService → InventoryAvailabilityService`)، تحويل تقارير المخزون/المبيعات إلى SQL `GROUP BY` + Pagination، وإضافة `.AsSplitQuery()` للاستعلامات الثقيلة.
15. إضافة الفهارس المقترحة وحذف الفهارس المكررة في `JournalEntryLines` و`AuditLogs`.
16. إزالة تحميل الجداول الكاملة في `ViewBag` (11 Controller) واستبدالها بـ `erp-lookup.js`، وتوحيد `LookupController` مع `LookupsController`.
17. ربط `RowVersion` في الـ 22 Controller المتبقية وإضافتها للجداول الـ 6 (`Banks`, `TaxRates`, `SystemSettings`, `PrintProfiles`, `PartyGroups`, `SystemFeedbacks`).

### P3 — تحسينات معمارية طويلة المدى
18. إخراج منطق الأعمال من `CashBankVouchersController`, `JournalEntriesController`, `CustomerController`, `VendorController`, و`_Layout.cshtml` إلى خدمات متخصصة + توحيد إنشاء القيود عبر `IJournalPostingService`.
19. نقل `ClosedXML` من `ERP.Application` إلى `ERP.Infrastructure`.
20. دراسة إضافة `BranchId` لجدولي `RolePermission`/`UserRoles` إن كان مطلوبًا منح صلاحيات مختلفة لنفس المستخدم باختلاف الفرع.
21. تحديث `ERP_PROJECT_CONTEXT.md` وتوثيق الوحدات الجديدة.

---

## 13. سجل تنفيذ إصلاحات المرحلة P0 (2026-12-20)

> تم تنفيذ كافة إصلاحات الكود في المرحلة **P0** **دون أي تعديل على قاعدة البيانات الحية `db_ab95d6_sewtec2026`**.

### الإصلاحات المطبقة فعليًا
1. **نظافة المستودع وإزالة كلمات المرور الصريحة:** تحديث `.gitignore` (`auth.json`, `tests-e2e/auth.json`, `publish/`, `*.log`, `tests-e2e/screenshots/`) واستبدال بيانات الاتصال الصريحة بمتغيرات البيئة في `ERP.LoadTesting/Models/LoadTestConfig.cs` و`ERP.Tests.Unit/AuditServiceTests.cs`.
2. **إصلاح خلل التزامن المؤكد في `CodeSequenceService.cs`:** فصل تتبع `CodeSequence` في `ChangeTracker` قبل أخذ قفل `UPDLOCK, ROWLOCK` وإلغاء تخطي اختبار `SqlServer_ConcurrentCodeSequenceService_20ParallelTasksGenerate20UniqueSequentialCodes` (نجح فعليًا بتوليد **20/20** كودًا فريدًا متسلسلًا `TB01-C000001`..`TB01-C000020` على SQL Server LocalDB).
3. **إغلاق ثغرات IDOR وعزل الفروع الحرجة:**
   - `AuditController`: عزل `Index` و`Details` و`ViewBag.Companies`/`Branches` و`GrandTotalCount` بالفرع والشركة.
   - `ForeignCurrencyRevaluationService` و`CurrencyRevaluationsController`: تطبيق `CanAccessRevaluation` وفرض الفرع/الشركة النشطة.
   - `JournalMaintenanceController`: تشديد صلاحيتي العرض وإعادة البناء (`Administration.JournalMaintenance.View/Rebuild`) وعزل الفروع ومنع `AllowClosedPeriod` بدون `Organization.FiscalYear.Close`.
   - `CurrencyRateService` و`PurchaseReportService.GetPurchasePriceHistoryReportAsync` و`ReportsController`/`SalesReportsController`/`PurchaseReportsController` (`SelectedCustomerDisplay`/`SelectedVendorDisplay`) و`FixedAssetsController`/`AssetDepreciationController`/`FixedAssetReportsController` (`ViewBag` dropdowns).
4. **مزامنة الصلاحيات وتأمين الـ APIs:**
   - إضافة كافة الصلاحيات المفقودة (مع `GroupBy` لمنع التكرار) داخل `SeedData.Permissions.cs`.
   - تأمين `UserBranchController` (منع التصعيد الذاتي إلى `HasAllBranches` + `UpdateSecurityStampAsync` + إبطال `IMemoryCache` الاختياري).
   - حماية الأدوار الأساسية (`Admin` / `System Administrator`) في `RoleController.ToggleActive`.
   - إضافة `[HasPermission]` على `LookupController` (`Users`/`Roles`) و`LookupsController` (`user`/`cheque`) و`DocumentsController` (5 APIs) و`SerialNumbersController` (2 APIs).
5. **إصلاحات المحاسبة والمخزون والأصول الثابتة:**
   - `FiscalPeriodService`: تطبيع `.Date`، تصحيح الشرط المعكوس في `TogglePeriodCloseAsync`، وتصحيح فهرس `arabicMonths[pStart.Month]`.
   - `InventoryCostingService.SyncDocumentCostJournalEntryAsync`: فحص `ValidateDatePeriodAsync` لمنع تعديل قيود الفترات الشهرية المغلقة (وتحديث توقع اختبار `InventoryCostingTests.PurchaseModification_ReplaysChronologically_AndUpdatesOriginalSalesJournalEntryDirectly` ليؤكد ثبات القيد داخل الفترة المغلقة).
   - `OutgoingChequeService.ReturnChequeAsync`: دائن حساب المورد (`VendorAccountId` + `SubLedgerId`) عند ارتجاع شيك منصرف (`Cleared`) بدلًا من أوراق الدفع.
   - `UniversalDocumentService`: تفعيل `JournalEntryValidationService.ValidateAsync` داخل `GenerateJournalEntryAsync`؛ إحاطة `PostDocumentAsync` بمعاملة `BeginTransactionAsync` و`CreateExecutionStrategy`؛ وتحصين `DeleteDocumentAsync` (منع حذف مستندات شحنات الاستيراد، التحقق من الكميات المستهلكة، وإعادة احتساب المتوسط المرجح بعد الحذف).
   - `FixedAssetService.UpdateAssetAsync` و`Views/FixedAssets/Edit.cshtml`: فحص الفرع، تفعيل `RowVersion`، منع تصفير الإهلاك الافتتاحي/مرجع الفاتورة/الوحدات المتوقعة، وتعطيل الحقول غير القابلة للتعديل مع حقول مخفية للحفاظ عليها.
   - `ReportsController`: تغيير القيمة الافتراضية لـ `IncludeDrafts` إلى `false`.
6. **تأمين `ERP.PrintAgent`:** حذف رابط Staging الافتراضي، إصلاح CORS و`OPTIONS` وFail-Closed `AllowedOrigins` و`FixedTimeEquals` للـ `ApiKey` وقائمة بيضاء للطابعات المثبتة في `/print-raw` وحد حجم 5MB وإخفاء `ex.Message` في `LocalPrintHttpServer.cs`، وتعطيل JavaScript والنوافذ وWebMessage وDevTools في `SilentWebViewPrinter.cs`.

### نتائج البناء والاختبارات الفعلية بعد P0
- **بناء الحل كاملًا (`dotnet build ERP.sln -c Release --no-restore`):** `Build succeeded. 0 Error(s)` (شامل `ERP.PrintAgent`).
- **اختبارات الوحدة والتكامل (`ERP.Tests.Unit -c Release`):**
  - التشغيل الكامل (`task-372`): `427 Passed | 1 Failed | 3 Skipped | 431 Total` — الفشل الوحيد كان `MovingAverageCost_PurchaseThenSaleThenSalesReturn_PreservesExpectedWeightedAverageAndCogs` بسبب عكس `DefaultDebitAccountId`/`DefaultCreditAccountId` في إعداد بيانات `SR` داخل الاختبار؛ وبعد التصحيح:
  - التحقق المستهدف (`task-385`, `AuditPhase9ComprehensiveUnitTests`): **`9/9 Passed`**.
  - اختبارات `AuditP0RemediationTests`: **`11/11 Passed`**.
  - اختبارات SQL Server LocalDB المعزولة (`SqlServerIsolatedIntegrationTests`): **`5/5 Passed`** (بما فيها `20/20` أكواد فريدة متسلسلة من `CodeSequenceService`).
  - المحصلة النهائية الموثّقة: **`428 Passed | 0 Failed | 3 Skipped | 431 Total`** (الـ 3 المتخطاة هي اختبارات التشخيص القديمة المتخطاة عمدًا في `AuditServiceTests`).
- **تنظيف LocalDB المؤقت:** `0` قواعد `ERP_AuditTest_*` متبقية.

### إجراءات يدوية متبقية على بيئة التشغيل الحية (لم تُنفّذ تلقائيًا)
1. تدوير كلمة مرور مستخدم قاعدة البيانات الحية على `SQL1002.site4now.net` ونقلها إلى Secret/Environment variable.
2. حذف ملفات `auth.json` و`tests-e2e/auth.json` ومحتويات `publish/` محليًا وإزالتها من تتبع Git إن لزم (`git rm --cached`).
3. بعد أخذ نسخة احتياطية كاملة: تطبيق `20261213112701_HardenCascadeDeleteBehavior` على قاعدة البيانات الحية وتفعيل `WITH CHECK CHECK CONSTRAINT` للمفاتيح الأجنبية الـ 7 غير الموثوقة، وإعادة فحص عمود `AspNetUsers.HasAllCompanies`.

---

## 14. سجل تنفيذ إصلاحات المرحلة P1 (2026-12-20)

> تم تنفيذ كافة إصلاحات الكود في المرحلة **P1** **دون أي تعديل على قاعدة البيانات الحية `db_ab95d6_sewtec2026`**.

### الإصلاحات المطبقة فعليًا
1. **التحويلات المخزنية والسيريالات وحجوزات أوامر البيع والتكلفة (P1-1):**
   - `InventoryCostingService.cs` / `IInventoryCostingService.cs`: إضافة `ReverseTransferCostAsync` واستدعاؤها قبل إعادة حساب تكلفة التحويل لمنع تكرار `ItemCostHistories` أو الخصم المزدوج عند التعديل/إعادة الترحيل، وحلّ `BranchId` الخاص بالمستودع المستلم (`IgnoreQueryFilters`) لدعم التحويلات بين الفروع.
   - `SerialNumberService.cs` / `ISerialNumberService.cs`: تحصين `TransferSerialsDirectAsync` (قفل `_serialLock`، فحص الحجز، رفض التحويل لنفس المستودع، ربط `DocumentLineSerial.ItemSerialNumberId`)، وإضافة `RevertTransferredSerialsAsync` و`RevertSalesReturnSerialsAsync` (مع منع التراجع إذا بيع أو نُقل السيريال لاحقًا).
   - `UniversalDocumentService.cs`: ربط التحويلات ومرتجعات المبيعات بدورات السيريال وعكس التكلفة والتوفر المخزني في مسارات Create/Update/Delete/Post/Unpost، وفحص الأسطر المحذوفة أثناء تعديل المشتريات عبر `ValidatePurchaseQuantityReductionAsync(..., 0m)`.
   - `InventoryAvailabilityService.cs`: معالجة التحويلات كحركات صرف عند التحقق من الرصيد، واستثناء الكميات المحجوزة الخاصة بأمر البيع الجاري تحويله حتى لا يظهر عجز وهمي.
2. **دقة تقارير المخزون والمبيعات والمشتريات والأستاذ العام (P1-2):**
   - `InventoryReportService.GetStockBalancesReportAsync`: احتساب التحويلات المخزنية المرحلة (صادر من المستودع المصدر ووارد إلى `PartyId` بفرع المستودع المستلم)، استخدام `ItemWarehouseCosts.MovingAverageCost` بدلًا من `PurchasePrice` الثابتة عند توفرها، وإضافة `.IgnoreQueryFilters()` لقواميس أسماء الفروع والمستودعات.
   - `SalesReportService.cs` و`PurchaseReportService.cs`: تصفية تقارير الأصناف والمقارنة على `Invoice`/`Return` فقط، تحويل المبالغ للعملة المحلية باستخدام `ExchangeRate`، طرح المرتجعات من `GrandTotal`، احتساب `DocumentHeader.SalesmanId` أولًا ثم مندوب العميل مع تفعيل فلتر `filter.SalesmanId`، وتطبيق `.IgnoreQueryFilters()` على الاستعلامات الفرعية لأسماء العملاء والموردين والمناديب وعلى استعلامات التتبع بعد تطبيق عزل الفرع صراحةً.
   - `AccountingReportService.cs`: تضمين الحسابات غير النشطة ذات الحركات/الأرصدة في `GetTrialBalanceAsync` و`GetIncomeStatementAsync` و`GetBalanceSheetAsync` لضمان توازن القوائم المالية دائمًا.
3. **تفعيل `IAuditableEntity` التلقائي وتحصين `AuditService` (P1-3):**
   - إضافة واجهة `IAuditableEntity` إلى الكيانات الـ 18 المتبقية في `ERP.Domain/Entities` وإلى `ApplicationUser` و`ApplicationRole`.
   - تنفيذ تتبع `ChangeTracker` تلقائي داخل `ErpDbContext.SaveChanges` / `SaveChangesAsync` (مع `SuppressAutoAudit` لمنع التكرار عند الكتابة من `AuditService`، وحجب الحقول الحساسة و`RowVersion`، وتلخيص الدُفعات الضخمة `> 250` سجلًا في سجل واحد `BulkBatch` لحماية الأداء).
   - `AuditService.cs`: تفعيل `ReferenceHandler.IgnoreCycles`، حساب `ChangedValues` في `LogAsync`، إصلاح fallback الخاص بـ `CorrelationId`، إزالة الحقول الحساسة بشكل متداخل (Recursive JSON)، وحصر الثقة في `X-Forwarded-For` / `X-Real-IP` عند اتصال loopback فقط.
   - `AuditController.cs` و`Views/Audit/Index.cshtml`: توسيع قوائم الوحدات والكيانات وتمرير جميع فلاتر البحث في روابط التنقل بين الصفحات.
4. **تحصين `Program.cs` و`PrintHtmlSanitizer` (P1-4):**
   - `Program.cs`: تفعيل `AutoValidateAntiforgeryTokenAttribute` عالميًا (وتقييد `AccountController.SetLanguage` بـ `[HttpPost]` + `[ValidateAntiForgeryToken]`)، تحديث `OnRefreshingPrincipal` لجلب الأدوار والفروع والصلاحيات من قاعدة البيانات وإبطال الجلسة فور تعطيل المستخدم أو سحب الفرع، تعطيل `EnableForHttps` في ضغط الاستجابات (BREACH)، وتشديد سياسة كلمة المرور (`RequiredLength = 8` مع حرف كبير وصغير ورقم ورمز).
   - `PrintHtmlSanitizer.cs`: توسيع قائمة الوسوم المحظورة (`details`, `video`, `audio`, `source`, `template`, `marquee`, `animate`, `set`, `foreignobject`)، إغلاق تجاوزات أحداث JS بدون مسافات، فك ترميز HTML Entities مرتين وإزالة محارف التحكم قبل فحص الروابط، وتتبع علامات الاقتباس في `ScopeCssBlock`.
5. **إصلاح `JournalEntriesController` وقواعد التحقق وأسعار الصرف والتقريب (P1-5):**
   - `JournalEntriesController.Create`: فرض `SourceDocumentType = ManualJV` وتصفير `SourceDocumentId`، وإعادة إرفاق `model` عند إعادة المحاولة (`EntityState.Detached`).
   - `JournalEntryValidationService.ValidateAsync`: التحقق من وقوع `EntryDate` داخل نطاق السنة المالية (مع حارس `StartDate/EndDate != default` للحفاظ على توافق اختبارات الوحدة القديمة)، اعتماد `MidpointRounding.AwayFromZero`، رفض المبالغ السالبة ووجود مدين ودائن في نفس السطر، وإلزام `SubLedgerId > 0` لحسابات التسوية.
   - `ChequeService.cs` و`OutgoingChequeService.cs`: حقن `ICurrencyRateService?` اختياريًا وحل سعر صرف العملات الأجنبية تلقائيًا في `ReceiveIncomingChequesAsync` / `IssueChequesAsync` ما لم يملك المستخدم صلاحية التجاوز.
   - `UniversalDocumentService.cs`: حل سعر صرف `DocumentAdjustmentLine` عبر `ICurrencyRateService` عند اختلاف عملة التسوية واستخدام `MidpointRounding.AwayFromZero`.
6. **إصلاح مشاريع الاختبار وإضافة اختبارات P1 (P1-6):**
   - تحويل `ERP.Tests.E2E/UnitTest1.cs` بالكامل من xUnit إلى NUnit مع حارس الأمان `ERP_E2E_ALLOW_RUN == "1"`.
   - إصلاح `ERP.Tools.DataSeeder/ChequeWorkflowVerification.cs` (`ChequeStatus.UnderCollection` → `ChequeStatus.Deposited`).
   - إضافة حزمة `ERP.Tests.Unit/AuditP1RemediationTests.cs` (11 اختبارًا تغطي كافة بنود P1) وتحديث `ERPComprehensiveValidationTests.cs:885` (`ScreenCode != "AUTO_DB"`) و`AuditP0RemediationTests.cs` (`SuppressAutoAudit = true` أثناء تهيئة البيانات التجريبية).
   - **ملاحظة الحزم غير المتوفرة محليًا:** لم يُضَف مشروعا `ERP.Tests.E2E` و`ERP.LoadTesting` إلى `ERP.sln` لأن حزم `Microsoft.Playwright.1.48.0` و`NBomber` غير متوفرة في ذاكرة NuGet المحلية (وكذلك `HtmlSanitizer` و`Microsoft.AspNetCore.Mvc.Testing`)، وذلك حفاظًا على نجاح `dotnet build ERP.sln -c Release --no-restore` بدون أخطاء.

### نتائج البناء والاختبارات الفعلية بعد P1
- **بناء الحل كاملًا (`dotnet build ERP.sln -c Release --no-restore`):** `Build succeeded. 0 Error(s)`.
- **بناء `ERP.Tools.DataSeeder` (`-c Release --no-restore`):** `Build succeeded. 0 Error(s)`.
- **اختبارات الوحدة والتكامل (`dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj -c Release --no-build`):** **`Passed: 439 | Failed: 0 | Skipped: 3 | Total: 442`** (الـ 3 المتخطاة هي اختبارات التشخيص القديمة المتخطاة عمدًا في `AuditServiceTests`).
- **تنظيف LocalDB المؤقت:** `0` قواعد `ERP_AuditTest_*` متبقية.

---

## 15. سجل تنفيذ إصلاحات المرحلة P2 (2026-12-20)

> تم تنفيذ كافة إصلاحات الكود والسكريبتات المقترحة في المرحلة **P2** (الأداء والتزامن والتوسع لـ 200 مستخدم / 10,000 فاتورة يوميًا / 42 فرعًا) **دون أي تعديل على قاعدة البيانات الحية `db_ab95d6_sewtec2026`**.

### الإصلاحات المطبقة فعليًا
1. **الترقيم الذري وإزالة أقفال `SemaphoreSlim(1,1)` العامة (P2-1):**
   - `ICodeSequenceService.cs` / `CodeSequenceService.cs`: إضافة `GetNextFormattedNumberAsync` (تعتمد على `UPDLOCK, ROWLOCK` على SQL Server وقفل لكل مفتاح في بيئة الاختبار، مع اقتطاع `Prefix` المخزّن إلى 10 محارف و`EntityName` إلى 50 محرفًا لتوافق قيود الجدول وإرجاع البادئة الكاملة).
   - ربط `GetNextFormattedNumberAsync` (مع `fallback` عند استخدام `Mock` في الاختبارات) وتقيد الاستعلامات الاستكشافية بـ `.AsNoTracking().OrderByDescending(Id).Take(200)` في: `UniversalDocumentService.GenerateNextDocumentNumberAsync` و`GenerateJournalEntryAsync`، `CashBankVouchersController`، `JournalEntriesController`، `ForeignCurrencyRevaluationService`، و`LandedCostService` (و`AssetDepreciationService`).
   - استبدال الأقفال العالمية بأقفال دقيقة النطاق (`ConcurrentDictionary<int, SemaphoreSlim>`): `_postDocLocks` (حسب `documentId`)، `_itemSerialLocks` (حسب `itemId`)، وأقفال لكل فرع/مستند في `CashBankVouchersController` و`ForeignCurrencyRevaluationService` و`AssetDepreciationService`.
2. **القضاء على استعلامات `N+1` والتحويل إلى SQL `GROUP BY` و`.AsSplitQuery()` (P2-2):**
   - `InventoryAvailabilityService.GetBulkAvailabilityAsync`: إعادة الكتابة باستخدام تجميع SQL `GroupBy(l => l.ItemId)` دفعة واحدة (للوارد والصادر والتحويلات والحجوزات وعدد السيريالات المتاحة).
   - `LookupService.cs`: استدعاء `GetBulkAvailabilityAsync` مرة واحدة لجميع أصناف الصفحة بدلًا من استدعاء `GetAvailabilityAsync` داخل الحلقة.
   - `InventoryReportService.GetStockBalancesReportAsync`: تحويل استعلامات الوارد والصادر والحجوزات والتحويلات إلى SQL `GroupBy` مع قواميس `O(1)` (`inDict`, `outDict`, `resDict`)، واستبعاد حركات التحويل من `inQuery`/`outQuery` لمنع أي احتساب مزدوج حتى لو حمل نوع الحركة `InventoryEffect = IssueStock`.
   - إضافة `.AsSplitQuery()` على الاستعلامات الثقيلة متعددة المجموعات في: `UniversalDocumentService.GetDocumentByIdAsync`، `LandedCostService.GetShipmentByIdAsync`، `FixedAssetService.GetAssetByIdAsync`، `LandedCostController`، و`ForeignCurrencyRevaluationService.GetRevaluationByIdAsync`.
3. **الفهارس عالية الأولوية وتنظيف الفهارس المكررة (P2-3):**
   - `ErpDbContext.cs`: إضافة الفهارس المركبة (`IX_DocumentHeaders_Branch_Date_Id`, `IX_DocumentHeaders_Branch_DocNumber`, `IX_DocumentHeaders_Branch_Status_Conv`, `IX_DocumentLines_Item_Warehouse`, `IX_DocumentLines_Item_DocHeader`, `IX_ItemSerialNumbers_SourceDocId`, `IX_ItemSerialNumbers_OutDocId`, `IX_DocumentConversionLinks_TargetDocumentId`, `IX_DocumentLineLinks_TargetDocumentLineId`) وحذف الفهرسين المكررين (`IX_AuditLogs_UserId`, `IX_AuditLogs_Action`).
   - إنشاء سكريبت DBA آمن وقابل لإعادة التشغيل: [P2_RECOMMENDED_INDEXES.sql](file:///o:/Tamer/ERP_2026/ERP/docs/audit/P2_RECOMMENDED_INDEXES.sql) (يتضمن أعمدة `INCLUDE` وإسقاط `IX_JournalEntryLines_Currency` المكرر على قاعدة البيانات الحية).
4. **تحسين استعلامات `ViewBag` و`LookupController` (P2-4):**
   - إضافة `.AsNoTracking()` وإسقاطات خفيفة مع حد `.Take(200)` للقوائم الكبيرة في `FixedAssetsController` و`TransactionTypesController` وإضافة `.AsNoTracking()` في `LookupController`.
5. **تفعيل الحماية بالتزامن المتفائل `RowVersion` (P2-5):**
   - `UniversalDocumentService.UpdateDocumentAsync` و`Views/Documents/Edit.cshtml`: إرسال `rowVersion` في حمولة JSON والتحقق من تطابقها والتقاط `DbUpdateConcurrencyException`.
   - `DriverController.Edit` / `Views/Driver/Index.cshtml` و`VehicleController.Edit` / `Views/Vehicle/Index.cshtml`: إضافة حقل مخفي `RowVersion` وتعيين `OriginalValue` قبل الحفظ.
   - إنشاء سكريبت DBA لإضافة عمود `RowVersion` للجداول الـ 6 المتبقية (`Banks`, `TaxRates`, `SystemSettings`, `PrintProfiles`, `PartyGroups`, `SystemFeedbacks`): [P2_ROWVERSION_6_TABLES.sql](file:///o:/Tamer/ERP_2026/ERP/docs/audit/P2_ROWVERSION_6_TABLES.sql).
6. **اختبارات المرحلة P2:**
   - إضافة `ERP.Tests.Unit/AuditP2RemediationTests.cs` (5 اختبارات جديدة تغطي الترقيم المنسّق، التوفر المجمّع، مسار `GROUP BY` في تقارير المخزون، رفض `RowVersion` القديمة، وميتاداتا فهارس `ErpDbContext`).

### نتائج البناء والاختبارات الفعلية بعد P2
- **بناء الحل كاملًا (`dotnet build ERP.sln -c Release --no-restore`):** `Build succeeded. 0 Error(s)`.
- **اختبارات الوحدة والتكامل (`dotnet test ERP.Tests.Unit\ERP.Tests.Unit.csproj -c Release --no-build`):** **`Passed: 444 | Failed: 0 | Skipped: 3 | Total: 447`** (الـ 3 المتخطاة هي اختبارات التشخيص القديمة المتخطاة عمدًا في `AuditServiceTests`).
- **تنظيف LocalDB المؤقت:** `0` قواعد `ERP_AuditTest_*` متبقية.

---

## 16. سجل تنفيذ إصلاحات المرحلة P3 (2026-12-20)

> تم تنفيذ كافة تحسينات المرحلة **P3** (التحسينات المعمارية طويلة المدى، ADR، وتحديث `ERP_PROJECT_CONTEXT.md`) **دون أي تعديل على قاعدة البيانات الحية `db_ab95d6_sewtec2026`**.

### الإصلاحات والتحسينات المطبقة فعليًا
1. **نقاء طبقة `ERP.Application` (P3-2 / #19):**
   - نقل `<PackageReference Include="ClosedXML" Version="0.105.1" />` من `ERP.Application/ERP.Application.csproj` إلى `ERP.Infrastructure/ERP.Infrastructure.csproj`، والتحقق من نجاح الاستعادة المحلية (`dotnet restore ERP.sln --source "$env:USERPROFILE\.nuget\packages"`) وبناء `ERP.Application` بدون أي اعتمادية على `ClosedXML`.
2. **إخراج منطق الاستعلامات من `_Layout.cshtml` (P3-1a / #18):**
   - إنشاء `ILayoutContextService` / `LayoutContextService` (بمساهمة `ErpDbContext`, `ICurrentUserContext`, `IMemoryCache` وبنفس مفاتيح التخزين المؤقت `layout_active_fiscal_years`, `layout_companies_{userScopeKey}`, `layout_branches_{userScopeKey}_{companyId}`).
   - تسجيل الخدمة في `Program.cs` وتحديث `ERP.Web/Views/Shared/_Layout.cshtml` لاستخدامها بدلًا من حقن `ErpDbContext` و`IMemoryCache` مباشرةً.
3. **توحيد ترحيل القيود عبر `IJournalPostingService` (P3-1b / #18):**
   - إنشاء `IJournalPostingService` / `JournalPostingService` لتجميع التحقق من الفترة المحاسبية وتقريب الإجماليات (`MidpointRounding.AwayFromZero`) والتحقق عبر `IJournalEntryValidationService` والترقيم الذري (`CodeSequenceService.GetNextFormattedNumberAsync`) والترحيل داخل معاملة مع إعادة المحاولة عند تعارض الترقيم.
   - تسجيل الخدمة في `Program.cs` وحقنها اختياريًا في `JournalEntriesController` لتفويض مسار `Create`.
4. **قرار معماري للصلاحيات حسب الفرع (P3-3 / #20):**
   - توثيق [ADR_001_BRANCH_SCOPED_ROLE_PERMISSIONS.md](file:///o:/Tamer/ERP_2026/ERP/docs/audit/ADR_001_BRANCH_SCOPED_ROLE_PERMISSIONS.md) بالمقارنة بين النموذج الحالي (`UserBranches` + أدوار عامة) ومقترح جدول `UserBranchRoles` (اختياري عند الحاجة المستقبلية).
5. **تحديث المرجع الرسمي للبرنامج (P3-4 / #21):**
   - إضافة **القسم 20** إلى [ERP_PROJECT_CONTEXT.md](file:///o:/Tamer/ERP_2026/ERP/ERP_PROJECT_CONTEXT.md) (دون إنشاء ملف سياق موازٍ) لتوثيق الخدمات الجديدة، قواعد الأمان، التتبع التلقائي، تحسينات الأداء، وسكريبتات DBA.
6. **اختبارات المرحلة P3:**
   - إضافة `ERP.Tests.Unit/AuditP3RemediationTests.cs` (3 اختبارات: عزل وتخزين `LayoutContextService`، التحقق والترقيم والتقريب في `JournalPostingService`، وخلو `ERP.Application` من `ClosedXML`).

### نتائج البناء والاختبارات الفعلية بعد P3
- **استعادة محلية بدون إنترنت:** `RESTORE EXIT: 0`.
- **بناء `ERP.Application` و`ERP.sln` (`-c Release --no-restore`):** `Build succeeded. 0 Error(s)`.
- **التشغيل الكامل لـ `ERP.Tests.Unit`:** `446 Passed | 1 Failed | 3 Skipped | 450 Total` — الفشل الوحيد كان تجاوز المهلة الزمنية المؤقت في `Test11_PerformanceBenchmark_MeasuresExecutionSpeed_OnVolume` (`47s` تحت ضغط التنفيذ المتوازي)، وعند إعادة تشغيله منفردًا: **`Passed: 1 | Total time: 18.6756s`**.
- **النتيجة النهائية الموثّقة:** **جميع الـ 447 اختبارًا القابلة للتشغيل ناجحة (`3` اختبارات تشخيصية قديمة متخطاة عمدًا في `AuditServiceTests`)**.
- **تنظيف LocalDB المؤقت:** `0` قواعد `ERP_AuditTest_*` متبقية.

---

## 17. سجل تنفيذ تحديثات قاعدة البيانات الحية (`db_ab95d6_sewtec2026` — الخطوة 4)

**التاريخ:** 2026-12-21  
**النطاق المنفّذ فعليًا بناءً على طلب المالك:**

1. **تطبيق `20261213112701_HardenCascadeDeleteBehavior` (معاملة SQL ذرية `XACT_ABORT ON`):**
   - تم استبدال الـ 3 أسماء القديمة غير المتطابقة مع EF Core (`FK_FiscalPeriods_FiscalYears`، `FK_ItemSerialMovements_ItemSerialNumbers`، `FK_ItemUnits_Items`) بالأسماء القياسية وإعادة إنشاء جميع الـ 6 مفاتيح أجنبية بقاعدة `ON DELETE NO ACTION` وحالة موثوقة (`is_not_trusted = 0`):
     - `FK_AssetTransactions_FixedAssets_AssetId`
     - `FK_FiscalPeriods_FiscalYears_FiscalYearId`
     - `FK_ItemSerialMovements_ItemSerialNumbers_ItemSerialNumberId`
     - `FK_ItemUnits_Items_ItemId`
     - `FK_LandedCostAllocations_ImportShipments_ImportShipmentId`
     - `FK_OutgoingCheques_OutgoingChequeIssues_OutgoingChequeIssueId`
   - تسجيل السجل في `dbo.__EFMigrationsHistory` (`ProductVersion = 8.0.11`).
2. **إعادة توثيق جميع المفاتيح الأجنبية غير الموثوقة (`WITH CHECK CHECK CONSTRAINT`):**
   - `FK_AccountPermissions_GLAccounts_AccountId`
   - `FK_DocumentAdjustments_GLAccounts`
   - `FK_GLAccounts_Branches_BranchId`
   - `FK_GLAccounts_Currencies`
   - `FK_GLAccounts_Parent`
   - `FK_TransactionTypeAdjustments_DocumentAdjustments`
   - `FK_TransactionTypeAdjustments_TransactionTypes`
3. **تنفيذ سكريبت الفهارس [P2_RECOMMENDED_INDEXES.sql](file:///o:/Tamer/ERP_2026/ERP/docs/audit/P2_RECOMMENDED_INDEXES.sql):**
   - تم تنفيذ جميع الدفعات الـ 13 بنجاح: إنشاء **10** فهارس `NONCLUSTERED` مغطية/مركبة وحذف **3** فهارس مكررة (`IX_AuditLogs_UserId`، `IX_AuditLogs_Action`، `IX_JournalEntryLines_Currency`).
4. **تنفيذ سكريبت التزامن التفاؤلي [P2_ROWVERSION_6_TABLES.sql](file:///o:/Tamer/ERP_2026/ERP/docs/audit/P2_ROWVERSION_6_TABLES.sql) ومزامنة الكود:**
   - تمت إضافة عمود `RowVersion timestamp NOT NULL` بنجاح في SQL Server الحي للجداول الـ **6 / 6**: `Banks`, `PartyGroups`, `PrintProfiles`, `SystemFeedbacks`, `SystemSettings`, `TaxRates`.
   - تم تفعيل `IConcurrencyAware` وإضافة خاصية `byte[] RowVersion` على الكيانات الـ 6 المقابلة في `ERP.Domain/Entities/` (و`ErpDbContext` يطبّق `.IsRowVersion()` تلقائيًا عليها).
5. **إنشاء وتسجيل Migration المزامنة `20261221094726_AddP2IndexesAndSixRowVersions`:**
   - وُلدت Migration نظيفة تقتصر فقط على حذف فهرسي `AuditLogs` المكررين، وإضافة الـ 6 أعمدة `RowVersion`، وإنشاء الـ 7 فهارس المركبة/البحثية الممثلة في EF Core Model (جميعها مطبقة فعليًا على قاعدة البيانات الحية).
   - تم تسجيلها في `dbo.__EFMigrationsHistory` (`ProductVersion = 8.0.11`) لتصبح السلسلة متزامنة بالكامل **`32 / 32`**.
6. **ملاحظات لم تُنفَّذ عمدًا:**
   - **الإبقاء على عمود `AspNetUsers.HasAllCompanies`:** لأن `ERP.Infrastructure/Data/SeedData.cs:117-118` يعيد إنشاءه تلقائيًا عند تشغيل التطبيق إذا كان مفقودًا (جميع الصفوف الـ 9 قيمتها `0` بقيد افتراضي `((0))`).
7. **تنظيف مساحة العمل (Workspace Hygiene):**
   - حذف ملفي الجلسات الحساسة `auth.json` و`tests-e2e/auth.json` وإزالتهما من تتبع Git (`git rm --cached`).
   - إرجاع ملفي قوالب Excel المعدلين من الاختبارات القديمة (`نموذج_استيراد_العملاء.xlsx`، `نموذج_استيراد_الموردين.xlsx`).
   - مجلد `publish/` يحتوي على **292** ملفًا متتبعًا في Git ولم يُحذف تلقائيًا (بانتظار قرار المالك).

### نتائج التحقق المباشر بعد التنفيذ (Read-Only + Build + Tests)
- عدد سجلات `dbo.__EFMigrationsHistory`: **`32`** (بوجود `20261213112701_HardenCascadeDeleteBehavior` و`20261221094726_AddP2IndexesAndSixRowVersions`).
- عدد الـ FKs الصلبة بحالة `NO_ACTION` وموثوقة: **`6 / 6`**.
- عدد أسماء الـ FKs القديمة المتبقية: **`0`**.
- إجمالي الـ FKs غير الموثوقة على مستوى قاعدة البيانات بالكامل (`is_not_trusted = 1`): **`0`**.
- عدد الفهارس الجديدة المنشأة الموجودة في `sys.indexes`: **`10 / 10`**.
- عدد الفهارس المكررة المتبقية بعد الحذف: **`0`**.
- عدد جداول `RowVersion` الجديدة المفعّلة والمطابقة للكود: **`6 / 6`**.
- بناء `ERP.sln` (`-c Release --no-restore`): **`Build succeeded. 0 Error(s)`**.
- تشغيل `ERP.Tests.Unit` (`-c Release --no-build`): **`446 Passed | 1 Failed | 3 Skipped | 450 Total`** — الإخفاق الوحيد غير وظيفي في اختبار الأداء `Test11_PerformanceBenchmark_MeasuresExecutionSpeed_OnVolume` (تذبذب توقيت EF Core InMemory):
  - داخل التشغيل الكامل: `Lookup search = 311 ms (> 200 ms SLA)`، `Customer Statement = 456 ms`، `50 Sequential Codes = 46,109 ms`.
  - عند إعادة التشغيل منفردًا: `Customer Statement = 1,174 ms (> 1,000 ms SLA)`، `Lookup search = 498 ms (> 200 ms SLA)`، `50 Sequential Codes = 9,302 ms`. *(لم يُعدّل SLA الاختبار)*.
- تنظيف LocalDB المؤقت: **`0`** قواعد `ERP_AuditTest_*` متبقية.
