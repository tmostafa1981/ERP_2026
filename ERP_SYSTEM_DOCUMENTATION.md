# توثيق نظام ERP 2026 (ERP System Documentation)

هذا الملف هو المرجع التقني والمحاسبي الرسمي لنظام **ERP 2026**.

---

## System Number Precision & Date Format Settings
### (إعدادات دقة الأرقام وتنسيق التاريخ والوقت المركزية)

### 1. الهدف من إعدادات التنسيق (Purpose)
توحيد التحكم في دقة عرض الأرقام (المبالغ المالية، الكميات، أسعار الوحدات، متوسط التكلفة، النسب المئوية، وأسعار الصرف) وتنسيق التاريخ والوقت والفواصل على مستوى النظام بالكامل، من خلال شاشة إعدادات مركزية دون الحاجة لتعديل الكود أو إعادة بناء/تشغيل التطبيق.

### 2. مكان الوصول إلى شاشة الإعدادات (Navigation)
- **من القائمة الجانبية:** `إدارة النظام (Administration)` ← `إعدادات الأرقام والتاريخ`.
- **الرابط المباشر:** `/SystemSettings/FormatSettings`.

### 3. شرح جميع الخيارات (Options Overview)
| الإعداد | الاسم البرمجي (`SettingKey`) | النطاق المسموح | التطبيق |
|---|---|---|---|
| عدد المنازل العشرية للمبالغ | `Format.AmountDecimals` | 0 – 8 | الفواتير، القيود، السندات، الأرصدة، الضرائب، COGS |
| عدد المنازل العشرية للكميات | `Format.QuantityDecimals` | 0 – 8 | كميات الأصناف، أرصدة المخزون، الحركات، المحجوز |
| عدد المنازل العشرية لأسعار الوحدات | `Format.UnitPriceDecimals` | 0 – 8 | سعر البيع، سعر الشراء، سعر الوحدة |
| عدد المنازل العشرية لمتوسط التكلفة | `Format.CostDecimals` | 0 – 8 | متوسط التكلفة المرجح، تكلفة الصرف |
| عدد المنازل العشرية للضرائب والخصومات | `Format.PercentageDecimals` | 0 – 8 | نسب الضرائب، نسب الخصم، النسب المئوية |
| عدد المنازل العشرية لأسعار الصرف | `Format.ExchangeRateDecimals` | 0 – 8 | أسعار صرف العملات، معاملات التحويل |
| تنسيق التاريخ | `Format.DateFormat` | `dd/MM/yyyy`, `MM/dd/yyyy`, `yyyy/MM/dd`, `yyyy-MM-dd`, `dd-MM-yyyy`, `dd MMM yyyy` | جميع الشاشات والتقارير والطباعة |
| تنسيق الوقت | `Format.TimeFormat` | `24` / `12` | عرض الوقت في الشاشات وسجلات المراجعة |
| الفاصل العشري | `Format.DecimalSeparator` | `.` / `,` | عرض وقراءة الأرقام العشرية |
| فاصل الآلاف | `Format.ThousandsSeparator` | `,` / `.` / ` ` / بدون | تجميع خانات الآلاف |
| اللغة والثقافة الافتراضية | `Format.DefaultCulture` | `ar-EG`, `ar`, `en-US` | تنسيق التواريخ والأرقام |
| سياسة المنازل الزائدة عند الإدخال | `Format.ExcessDecimalsPolicy` | `Round` / `Reject` | التحقق من مدخلات المستخدم |

### 4. القيم الافتراضية (Default Values)
- جميع حقول الدقة العشرية (المبالغ، الكميات، أسعار الوحدات، متوسط التكلفة، النسب، أسعار الصرف): **`5`** منازل عشرية.
- تنسيق التاريخ الافتراضي: **`dd/MM/yyyy`**.
- تنسيق الوقت الافتراضي: **`24`** ساعة.
- الفاصل العشري: **`.`**، وفاصل الآلاف: **`,`**.
- الثقافة الافتراضية: **`ar-EG`**.

### 5. كيفية تغيير عدد المنازل العشرية
1. افتح `/SystemSettings/FormatSettings`.
2. أدخل القيمة المطلوبة (من `0` إلى `8`) في الحقل المناسب.
3. راقب **المعاينة الحية (Live Preview)** في يسار الشاشة للتأكد من الشكل النهائي.
4. اضغط **حفظ الإعدادات**؛ يتم الحفظ في قاعدة البيانات وتحديث الـ Cache فوراً.

### 6. كيفية تغيير تنسيق التاريخ والوقت
اختر الصيغة المطلوبة من قائمة **تنسيق التاريخ** ومن قائمة **تنسيق الوقت (12 / 24 ساعة)**، ثم اضغط **حفظ الإعدادات**. يتم تفسير التواريخ المدخلة نصياً (`TryParseDate`) وفق الصيغة المختارة في إعدادات الشركة.

### 7. كيفية تغيير الفاصل العشري وفاصل الآلاف
اختر **الفاصل العشري** و**فاصل الآلاف** بشرط عدم تطابقهما. تدعم دوال التحويل (`TryParseDecimal` و`window.ErpFormat.parseDecimal`) الأرقام العربية الهندية (`٠-٩`) والنسخ واللصق من Excel.

### 8. الفرق بين دقة التخزين ودقة العرض (Storage vs Display Precision)
- **دقة التخزين في SQL Server:** جميع الأعمدة العشرية (`decimal` / `decimal?`) مضبوطة في `ErpDbContext` على **`decimal(24, 8)`** لتخزين حتى 8 منازل عشرية دون اقتطاع أو فقدان بيانات.
- **دقة العرض:** تتحكم فقط في شكل الرقم المعروض للمستخدم (مثلاً القيمة المخزنة `123.456789` تُعرض `123.45679` عند دقة 5، أو `123.46` عند دقة 2) **دون تعديل أو تقريب القيمة الأصلية المخزنة في قاعدة البيانات**.

### 9. طريقة تطبيق الإعدادات على الشاشات والتقارير
- في **Razor Views (.cshtml):** يتم استخدام الخدمة المحقونة عالمياً `@SystemFormat` (عبر `_ViewImports.cshtml`):
  - `@SystemFormat.FormatAmount(val)`
  - `@SystemFormat.FormatQuantity(val)`
  - `@SystemFormat.FormatUnitPrice(val)`
  - `@SystemFormat.FormatCost(val)`
  - `@SystemFormat.FormatPercentage(val)`
  - `@SystemFormat.FormatExchangeRate(val)`
  - `@SystemFormat.FormatDate(date)` / `@SystemFormat.FormatTime(date)`
- في **JavaScript / Vue:** يتم استخدام الكائن العام `window.ErpFormat` (`wwwroot/js/erp-format.js`) الذي يتم تهيئته تلقائياً في `_Layout.cshtml` من `SystemFormat.GetCurrentSettings()`.
- **الطباعة وExcel وPDF:** تعتمد تقارير النظام على نفس مخرجات `@SystemFormat` و`window.ErpFormat` في الجداول المصدرة لـ Excel والطباعة (`window.print()`).

### 10. آلية حفظ الإعدادات في قاعدة البيانات
تُحفظ الإعدادات في جدول **`SystemSettings`** بالأعمدة:
`Id`, `SettingKey`, `SettingValue`, `ValueType`, `CompanyId` (nullable), `CreatedAt`, `UpdatedAt`, `UpdatedByUserId` مع فهرس فريد `(SettingKey, CompanyId)`.

### 11. نطاق الإعدادات: عام أو خاص بالشركة
- عندما يكون `CompanyId = NULL`: يُعد إعداداً عاماً افتراضياً للنظام.
- عندما يكون `CompanyId` محدداً: يُعد تخصيصاً لتلك الشركة فقط وله الأولوية على الإعداد العام، ولا يؤثر على أي شركة أخرى.

### 12. الصلاحيات المطلوبة وسجل المراجعة (Permissions & Audit Log)
- `SystemSettings.Format.View`: عرض شاشة الإعدادات.
- `SystemSettings.Format.Edit`: تعديل وحفظ الإعدادات.
- `SystemSettings.Format.Reset`: استعادة الإعدادات الافتراضية.
- يتم تسجيل كل تعديل أو استعادة في جدول `AuditLogs` عبر `IAuditService.LogUpdateAsync` (`SYS_FORMAT_SETTINGS`) متضمناً القيمة القديمة والجديدة والمستخدم والتاريخ والشركة.

### 13. طريقة عمل الخدمة المركزية والأداء (`SystemFormatService` & Cache)
- تُخزن الإعدادات في `IMemoryCache` بمفتاح `SystemFormatSettings_{CompanyId}` لمدة 30 دقيقة.
- عند أي حفظ أو استعادة للافتراضي، يتم استدعاء `InvalidateAllCachesAsync` لمسح الـ Cache فوراً فتظهر التغييرات لجميع المستخدمين دون إعادة تشغيل التطبيق.

### 14. كيفية استخدام الإعدادات عند إضافة شاشة جديدة
1. حقن `ISystemFormatService` في المتحكم أو استخدام `@SystemFormat` مباشرة في `.cshtml`.
2. في الـ JavaScript استدعاء `window.ErpFormat.formatAmount(...)` أو `formatQuantity(...)` أو `formatDate(...)` أو `parseDecimal(...)`.
3. استخدام `<input type="date">` بـ `yyyy-MM-dd` داخلياً وعرض التواريخ بـ `SystemFormat.FormatDate(...)`.

### 15. أمثلة عملية قبل وبعد تغيير الإعدادات
| القيمة المخزنة في SQL | دقة 5 (الافتراضي) | دقة 2 | دقة 3 + فاصلة عشري `,` |
|---|---|---|---|
| `1234.567891` (مبلغ) | `1,234.56789` | `1,234.57` | `1.234,568` |
| `125.75` (كمية) | `125.75000` | `125.75` | `125,750` |
| `2026-04-03` (تاريخ) | `03/04/2026` (`dd/MM/yyyy`) | `04/03/2026` (`MM/dd/yyyy`) | `2026-04-03` (`yyyy-MM-dd`) |

### 16. الجداول والحقول التي تم استخدامها أو إنشاؤها
- **جدول جديد:** `SystemSettings` (`Id`, `SettingKey`, `SettingValue`, `ValueType`, `CompanyId`, `CreatedAt`, `UpdatedAt`, `UpdatedByUserId`).
- **تعديل دقة الأعمدة:** توسيع كافة أعمدة `decimal` / `decimal?` في `ErpDbContext` إلى `decimal(24, 8)` عبر Migration: `AddSystemSettingsAndDecimalPrecision`.

### 17. الملفات البرمجية التي تم إنشاؤها أو تعديلها
- `ERP.Domain/Entities/SystemSetting.cs`
- `ERP.Infrastructure/Data/ErpDbContext.cs` و`ERP.Infrastructure/Migrations/*AddSystemSettingsAndDecimalPrecision*`
- `ERP.Infrastructure/Data/SeedData.cs`
- `ERP.Application/DTOs/SystemSettings/SystemFormatSettingsDto.cs`
- `ERP.Application/Interfaces/ISystemFormatService.cs`
- `ERP.Infrastructure/Services/SystemFormatService.cs`
- `ERP.Web/Program.cs`
- `ERP.Web/Controllers/SystemSettingsController.cs`
- `ERP.Web/Views/SystemSettings/FormatSettings.cshtml`
- `ERP.Web/wwwroot/js/erp-format.js`
- `ERP.Web/Views/_ViewImports.cshtml` و`ERP.Web/Views/Shared/_Layout.cshtml`
- شاشات التقارير والمستندات والقيود والسندات وتكلفة المخزون (`Reports/*.cshtml`, `Documents/*.cshtml`, `JournalEntries/*.cshtml`, `CashBankVouchers/*.cshtml`, `InventoryReports/*.cshtml`, `InventoryCosting/*.cshtml`, `JournalMaintenance/Index.cshtml`).
- `ERP.Tests.Unit/SystemFormatSettingsTests.cs`

### 18. الاختبارات التي تم تنفيذها ونتائجها
- **اختبارات الوحدة (`dotnet test ERP.Tests.Unit/ERP.Tests.Unit.csproj -c Release`):**
  - **الإجمالي:** 290 اختباراً (منها 6 اختبارات جديدة في `SystemFormatSettingsTests`).
  - **النتيجة:** **287 Passed**، **3 Skipped** (`AuditServiceTests` للاستعلام الحي)، **0 Failed**.

---

## قواعد التطوير الإلزامية للمطورين مستقبلاً (Mandatory Developer Rules)

1. **يُمنع** كتابة تنسيق مالي أو رقمي ثابت داخل الشاشات أو التقارير.
2. **يُمنع** استخدام `ToString("F2")` أو `ToString("N2")` أو `toFixed(2)` بشكل ثابت عندما تكون الدقة قابلة للتغيير.
3. **يُمنع** تخزين المبالغ المالية أو الكميات أو التواريخ كـ `string` في قاعدة البيانات.
4. **يُمنع** استخدام `double` أو `float` في أي حسابات مالية أو مخزنية؛ يجب استخدام `decimal` دائماً.
5. **يجب** استخدام خدمة التنسيق المركزية (`ISystemFormatService` / `@SystemFormat` / `window.ErpFormat`) في جميع الشاشات والتقارير.
6. **يجب** استخدام إعدادات التاريخ المركزية (`FormatDate` / `TryParseDate`) لضمان توحيد تفسير التواريخ بين المتصفح والخادم.
7. **يجب** تطبيق الإعدادات على أي شاشة أو تقرير أو تصدير Excel/PDF جديد من اليوم الأول.
8. **يجب** مراعاة إعدادات الشركة (`CompanyId`) عند تعدد الشركات وعدم خلط إعدادات شركة بأخرى.
9. **يجب** عدم تغيير أو تقريب القيم المخزنة في قاعدة البيانات لمجرد تغيير إعدادات دقة العرض.
10. **يجب** اختبار أي شاشة أو تقرير جديد باستخدام قيم دقة وتنسيقات تاريخ مختلفة قبل الاعتماد.


---

## نظام التنقل الموحد بين المستندات والبحث برقم المستند (Universal Transaction Navigation & Invoice Search)

### 1. المعمارية والمكونات المشتركة
تم بناء نظام تنقل موحد على مستوى الخادم (Server-Side Keyset Navigation) دون تحميل قائمة المستندات بالكامل في الذاكرة أو المتصفح:

- **النماذج والواجهات (`ERP.Application`)**:
  - `ERP.Application/DTOs/TransactionNavigationDtos.cs`: يحدد `TransactionEntityKind`، `NavigationDirection`، `TransactionNavigationRequestDto`، `TransactionNavigationStateDto`، `TransactionSearchResultDto`.
  - `ERP.Application/Interfaces/ITransactionNavigationService.cs`: واجهة الخدمة الموحدة `GetNavigationStateAsync` و`SearchByNumberAsync`.
- **الخدمة المركزية (`ERP.Infrastructure`)**:
  - `ERP.Infrastructure/Services/TransactionNavigationService.cs`:
    - تستخدم **Keyset Pagination** صافية بترتيب ثابت `(TransactionDate ASC, Id ASC)` مع `AsNoTracking()` وجلب سجل واحد فقط (`TOP 1`) لكل زر (`First`, `Previous`, `Next`, `Last`) دون تحميل أسطر التفاصيل (`Lines`).
    - تطبق عزل الفروع (`BranchId`)، الشركة (`CompanyId`)، السنة المالية (`FiscalYearId`)، نوع الحركة (`TransactionTypeId` / `VoucherType`)، وصلاحيات المستخدم على الخادم.
    - تدعم البحث المباشر برقم المستند الكامل أو الجزء الرقمي التسلسلي ضمن نفس النطاق المصرح به فقط.
- **واجهة برمجة التطبيقات والمكون الموحد (`ERP.Web`)**:
  - `ERP.Web/Controllers/TransactionNavigationController.cs`: نقاط النهاية `/api/transaction-navigation/state` و`/api/transaction-navigation/search`.
  - `ERP.Web/Models/TransactionNavigationBarModel.cs`
  - `ERP.Web/Views/Shared/_TransactionNavigationBar.cshtml`: شريط Bootstrap 5 متجاوب يدعم العربية والإنجليزية (RTL/LTR)، يعرض أزرار التنقل، حقل البحث المباشر، شريط معلومات المستند الحالي (الرقم، التاريخ، نوع الحركة، الفرع)، وحالة التحميل الخفيفة مع منع النقرات المتكررة.
  - `ERP.Web/wwwroot/js/transaction-navigation.js`: يدير جلب حالة التنقل، البحث المباشر، وحماية التعديلات غير المحفوظة (`window.ErpTxNav` + نافذة تأكيد SweetAlert2 توفر خيارات: حفظ والانتقال / تجاهل التعديلات والانتقال / إلغاء).

### 2. الفهارس المركبة المضافة والمراجعة
- `DocumentHeaders`:
  - فهرس جديد: **`IX_DocumentHeaders_Nav`** على `(BranchId, FiscalYearId, TransactionTypeId, DocumentDate, Id)` (عبر Migration `AddTransactionNavigationIndexes`).
  - فهرس قائم ومستخدم للبحث: `IX_DocumentHeaders_Branch_FY_Type_Number`.
- `VoucherHeaders`:
  - فهرس جديد: **`IX_VoucherHeaders_Nav`** على `(BranchId, FiscalYearId, VoucherType, VoucherDate, Id)` (عبر Migration `AddTransactionNavigationIndexes`).
  - فهرس قائم ومستخدم للبحث: `IX_VoucherHeaders_Branch_Fiscal_Type_Num`.
- `JournalEntryHeaders` و`RevaluationHeaders`:
  - الفهارس القائمة (`IX_JournalEntryHeaders_Branch_FY_Date`, `IX_JournalEntryHeaders_Branch_Number`, `IX_RevaluationHeaders_Company_Branch_Date`, `IX_RevaluationHeaders_Number`) تغطي Keyset Navigation والبحث بكفاءة مع المفتاح العنقودي `Id` دون حاجة لفهارس مكررة.

### 3. الشاشات المدمجة
- **المستندات الموحدة (`Documents`)**: `Create`, `Edit`, `Details` (المبيعات، المشتريات، المرتجعات، الأوامر، المخازن، التحويلات، الجرد والتسويات).
- **سندات القبض والصرف (`CashBankVouchers`)**: `Create`, `Edit`, `Details`.
- **القيود اليومية (`JournalEntries`)**: `Create`, `Edit`, `Details`.
- **إعادة تقييم العملات (`CurrencyRevaluations`)**: `Create`, `Details`.

### 4. كيفية إضافة شريط التنقل لأي شاشة حركة جديدة مستقبلاً
1. أضف قيمة جديدة إلى `TransactionEntityKind` (إن كان الكيان جديداً) ونفذ فرعها داخل `TransactionNavigationService.cs` باستخدام نفس نمط Keyset Pagination (`OrderBy(Date).ThenBy(Id)` + `AsNoTracking()` + فحص الصلاحيات وعزل الفروع).
2. أضف الفهرس المركب `(BranchId, FiscalYearId, [Type], Date, Id)` في `ErpDbContext.cs` إن لم يكن موجوداً.
3. ضمّن الـ Partial الموحد في أعلى شاشة الحركة (`Create` / `Edit` / `Details`):
```razor
@await Html.PartialAsync("_TransactionNavigationBar", new ERP.Web.Models.TransactionNavigationBarModel
{
    EntityKind = ERP.Application.DTOs.TransactionEntityKind.UniversalDocument,
    CurrentId = Model.Id, // أو null في شاشة Create
    TransactionTypeId = Model.TransactionTypeId,
    FiscalYearId = Model.FiscalYearId,
    Mode = "Details", // أو "Edit" أو "Create"
    DocumentNumber = Model.DocumentNumber,
    DocumentDate = Model.DocumentDate.ToString("yyyy-MM-dd"),
    TransactionTypeName = Model.TransactionTypeName,
    BranchName = Model.BranchName
})
```
4. (اختياري لشاشات Vue/SPA) لربط زر "حفظ والانتقال" عند وجود تعديلات غير محفوظة:
```js
window.ErpTxNav?.registerDirtyGuard({
    isDirty: () => isFormDirty.value,
    onSave: async () => await saveDocument()
});
```

### 5. الاختبارات ونتائجها
- **اختبارات الوحدة والأداء (`ERP.Tests.Unit/TransactionNavigationServiceTests.cs`)**:
  - **5 / 5 اختبارات ناجحة (Passed)** تشمل: الترتيب الثابت `(Date, Id)` وتساوي التواريخ، حدود أول وآخر مستند، عزل الفروع والسنوات المالية وأنواع الحركات، الصلاحيات، البحث بالرقم الكامل والرقم التسلسلي، وأداء Keyset Pagination مع 3,000 مستند و10 مستخدمين متزامنين في أقل من ثانية واحدة.
- **اختبارات Playwright .NET (`ERP.Tests.E2E/TransactionNavigationE2ETests.cs`)**:
  - تغطي السيناريوهات الـ 15 المطلوبة (التنقل الكامل، البحث، العزل، الصلاحيات، التعديلات غير المحفوظة، التحقق من صغر حجم استجابة الـ API وعدم تحميل القائمة الكاملة، والتزامن).
  - لتشغيلها أمام نسخة تعمل من التطبيق:
    `dotnet test ERP.Tests.E2E/ERP.Tests.E2E.csproj` (مع ضبط `ERP_BASE_URL`, `ERP_TEST_USER`, `ERP_TEST_PASS`).


---

## Import Landed Cost Allocation Module
### (وحدة توزيع مصاريف الاستيراد على الشحنات وأذون الاستلام المعتمدة)

### 1. مفهوم الشحنة (Import Shipment)
- تمثل الشحنة (`ImportShipment`) ملف استيراد متكامل برقم فريد على مستوى الفرع (`IMP-YYYY-XXXX`)، يمكن ربطه بـ:
  - أمر شراء واحد أو أكثر (`ImportShipmentPurchaseOrder`).
  - إذن استلام معتمد واحد أو أكثر (`ImportShipmentReceipt`) مع منع تكرار ربط نفس الإذن بنفس الشحنة ومنع ربط أذون فروع أخرى.
  - مصروفات استيراد متعددة العملات والموردين (`ImportShipmentExpense`).
  - إصدارات توزيع متتابعة (`LandedCostAllocation` + `LandedCostAllocationLine` + `LandedCostAllocationDetail`).

### 2. المصروفات القابلة للرسملة وغير القابلة للرسملة والضرائب
- **المصروف القابل للرسملة (`IsCapitalizable = true`)**: يُحمّل على تكلفة أصناف أذون الاستلام المرتبطة (مثل الشحن البحري/الجوي، التأمين، الجمارك، التخليص، النقل الداخلي، التفريغ والمناولة، رسوم الموانئ).
- **المصروف المباشر (`IsCapitalizable = false`)**: لا يدخل في تكلفة المخزون.
- **الضريبة**: الضريبة القابلة للاسترداد (`IsTaxRecoverable = true`) لا تدخل في تكلفة المخزون، بينما الضريبة غير القابلة للاسترداد تُضاف للوعاء القابل للرسملة.
- **أسعار الصرف**: يتم جلب آخر سعر صرف متاح في أو قبل تاريخ مستند المصروف عبر `ICurrencyRateService.ResolveExchangeRateAsync`.

### 3. طرق توزيع المصروفات
يدعم النظام 7 طرق توزيع مستقلة لكل بند مصروف:
1. حسب قيمة الصنف (`ByValue`)
2. حسب الكمية (`ByQuantity`)
3. حسب الوزن (`ByWeight` — باستخدام `Item.Weight`)
4. حسب الحجم (`ByVolume` — باستخدام `Item.Volume`)
5. بالتساوي على الأصناف (`EquallyByItems`)
6. بالتساوي على وحدات الكمية (`EquallyByUnits`)
7. توزيع يدوي (`Manual`) مع التحقق من تطابق إجمالي التوزيع مع قيمة المصروف ومعالجة فروق التقريب في آخر بند.

### 4. آلية تحديث التكلفة وإعادة حساب متوسط التكلفة المتحرك (Idempotent)
- تُحفظ التكلفة الأساسية للسطر في `DocumentLine.BaseTotalCost` و`BaseUnitCost`.
- عند الاعتماد أو إعادة التوزيع: `FinalTotalCost = BaseTotalCost + TotalAllocatedCostLocal` (لا يتم الجمع التراكمي أبداً).
- يتم استدعاء `IInventoryCostingService.RecalculateCostsAfterPurchaseModificationAsync` لإعادة حساب `ItemCostHistories` و`ItemWarehouseCosts` بالترتيب الزمني، وتحديث تكلفة البضاعة المباعة (`CostAdjustmentRecords`) للكميات التي تم بيعها بالفعل.

### 5. المعالجة المحاسبية والفترات المغلقة وكشف حساب المورد
- عند ربط فاتورة مصروف موجودة (`LinkedVendorInvoiceId`)، لا يتم إنشاء قيد مورد جديد لمنع تكرار المديونية.
- عند تسجيل مصروف مباشر من الشحنة على مورد، يتم إنشاء قيد إثبات المديونية مرة واحدة (`JournalEntryHeaderId`).
- يتم إنشاء قيد رسملة لصافي فرق التكلفة (`NetAllocationDeltaLocal`) بين حـ/ المخزون (`110301`) وحـ/ وسيط المصروف.
- في حال وقوع إذن الاستلام في فترة مالية مغلقة، لا تُعدل قيود الفترة المغلقة؛ بل تُسجل قيود التسوية في أول فترة مالية مفتوحة عبر `IFiscalPeriodService.ValidateDatePeriodAsync`.

### 6. الشاشات والتقارير والصلاحيات والاختبارات
- **الشاشات**: `/LandedCost/Index`، `/LandedCost/Manage`، `/LandedCost/Reports` (تغطي التقارير الـ 12 المطلوبة مع الطباعة والتصدير CSV/Excel).
- **الصلاحيات**: 11 صلاحية تحت `Purchases.LandedCost.*` في `SeedData.Permissions.cs`.
- **الاختبارات**: اختبارات Playwright .NET في `ERP.Tests.E2E/LandedCostE2ETests.cs` (وضع Headed).

---

## تحديث: تكامل مصروفات المستندات (`/DocumentAdjustments`) مع دورة المشتريات الخارجية وتوزيع التكلفة

1. **خاصية `AffectsPartyBalance` في `/DocumentAdjustments` (`DocumentAdjustment` / `DocumentAdjustmentLine`)**:
   - تتيح تحديد ما إذا كان البند (إضافة أو خصم) يؤثر في كشف حساب المورد/العميل وفي صافي الفاتورة وقيد الأستاذ العام، أم يظل بيانياً/إحصائياً لا يغير مديونية أو دائنية الطرف.
   - تمت إضافتها لجدولي `DocumentAdjustments` و`DocumentAdjustmentLines` عبر الترحيل `AddAffectsPartyBalanceToDocumentAdjustments` مع إظهار شارة الحالة في شاشات إنشاء/تعديل/عرض المستند ودليل البنود.

2. **انتقال المصروفات ونسبة الضريبة عبر `PO → GR → PI` (`DocumentConversionService`)**:
   - عند التحويل يتم نسخ `DocumentAdjustmentLines` تلقائياً من المستند المصدر إلى المستند الهدف (كاملة أو بنسبة صافي الكميات المحولة عند التحويل الجزئي، مع إعادة احتساب بنود النسبة المئوية على الصافي المحول).
   - عند تحويل `GR → PI` لا يتم فرض `14%` قسرياً على المستندات المعفاة، بل يتم تتبع رابط السطر الأصلي (`DocumentLineLink`) للعودة إلى أمر الشراء الأصلي (`PO`) واستعادة نسبة الضريبة الدقيقة منه (`0%` تبقى `0%` و`14%` تُستعاد `14%`).

3. **إقفال حساب البضائع المستلمة بدون فاتورة (`GRNI`) في `UniversalDocumentService` و`InventoryCostingService`**:
   - في `GR` (`COGSAndInventoryOnly`) تدخل الإضافات المؤثرة على الطرف (`AffectsPartyBalance = true`) ضمن تكلفة المخزون وحساب `GRNI`.
   - عند تحويل `GR` إلى `PI` (`InvoiceARAPOnly`) يتم إقفال الإضافات والخصومات التي سبق تحميلها في `GR` داخل حساب `GRNI` (`DefaultDebitAccountId`) بدلاً من إعادة توجيهها لحساب المصروف، مما يصفر رصيد `GRNI` تماماً ويمنع تكرار تحميل المصروف مع استحقاق كامل قيمة البضاعة + المصروف للمورد.

4. **تحذير منع التكرار في `/LandedCost/Manage`**:
   - تعرض شاشة إدارة مصروفات الشحنة تنبيهاً واضحاً فوق جدول المصاريف إذا كان أحد أذون الاستلام المرتبطة محمّلاً مسبقاً بإضافات (مثل الشحن على حساب المورد)، لتوجيه المستخدم لتسجيل المصاريف المتبقية فقط (الجمارك والتخليص والنقل الداخلي).
