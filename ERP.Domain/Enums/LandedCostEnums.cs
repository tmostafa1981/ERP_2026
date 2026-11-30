namespace ERP.Domain.Enums
{
    public enum ImportShipmentStatus
    {
        Draft = 1,              // مسودة
        AwaitingReceipts = 2,   // في انتظار أذون الاستلام
        PartiallyReceived = 3,  // تم الاستلام جزئياً
        FullyReceived = 4,      // تم الاستلام بالكامل
        ExpensesRecorded = 5,   // تم تسجيل المصروفات
        Allocated = 6,          // تم توزيع المصروفات
        Approved = 7,           // تم اعتماد التوزيع
        FinalSettled = 8        // تمت التسوية النهائية
    }

    public enum LandedCostAllocationMethod
    {
        ByValue = 1,            // حسب قيمة الصنف
        ByQuantity = 2,         // حسب الكمية
        ByWeight = 3,           // حسب الوزن
        ByVolume = 4,           // حسب الحجم
        EquallyByItems = 5,     // بالتساوي على الأصناف
        EquallyByUnits = 6,     // بالتساوي على وحدات الكمية
        Manual = 7              // توزيع يدوي
    }

    public enum ImportExpenseType
    {
        OceanFreight = 1,       // الشحن البحري
        AirFreight = 2,         // الشحن الجوي
        Insurance = 3,          // التأمين
        CustomsDuties = 4,      // الجمارك
        CustomsClearance = 5,   // التخليص الجمركي
        InlandTransport = 6,    // النقل الداخلي
        LoadingUnloading = 7,   // التفريغ والمناولة
        PortFees = 8,           // رسوم الموانئ
        Inspection = 9,         // الفحص
        Storage = 10,           // التخزين
        Other = 99              // مصروفات أخرى
    }
}
