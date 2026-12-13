namespace ERP.Domain.Enums
{
    /// <summary>
    /// دورة حياة وحالة الشيك الصادر للمورد (أوراق الدفع)
    /// </summary>
    public enum OutgoingChequeStatus : byte
    {
        Issued = 1,     // صادر / مسلم للمورد
        Cleared = 2,    // مصروف / مسوى من البنك
        Returned = 3,   // مرتجع
        Cancelled = 4   // ملغي
    }
}
