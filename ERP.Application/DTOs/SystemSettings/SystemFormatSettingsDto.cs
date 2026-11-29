using System;
using System.Collections.Generic;

namespace ERP.Application.DTOs.SystemSettings
{
    public class SystemFormatSettingsDto
    {
        public int? CompanyId { get; set; }
        public int AmountDecimals { get; set; } = 5;
        public int QuantityDecimals { get; set; } = 5;
        public int UnitPriceDecimals { get; set; } = 5;
        public int CostDecimals { get; set; } = 5;
        public int PercentageDecimals { get; set; } = 5;
        public int ExchangeRateDecimals { get; set; } = 5;

        public string DateFormat { get; set; } = "dd/MM/yyyy";
        public string TimeFormat { get; set; } = "24"; // "24" or "12"
        public string DecimalSeparator { get; set; } = "."; // "." or ","
        public string ThousandsSeparator { get; set; } = ","; // ",", ".", " ", ""
        public string DefaultCulture { get; set; } = "ar-EG";
        public string ExcessDecimalsPolicy { get; set; } = "Round"; // "Round" or "Reject"
        public string DefaultTaxSource { get; set; } = "Party"; // "Party" (Customer/Vendor) or "Item"

        public bool IsCompanyOverride { get; set; }

        public static readonly string[] AllowedDateFormats =
        {
            "dd/MM/yyyy",
            "MM/dd/yyyy",
            "yyyy/MM/dd",
            "yyyy-MM-dd",
            "dd-MM-yyyy",
            "dd MMM yyyy"
        };

        public static SystemFormatSettingsDto CreateDefault(int? companyId = null) => new()
        {
            CompanyId = companyId,
            AmountDecimals = 5,
            QuantityDecimals = 5,
            UnitPriceDecimals = 5,
            CostDecimals = 5,
            PercentageDecimals = 5,
            ExchangeRateDecimals = 5,
            DateFormat = "dd/MM/yyyy",
            TimeFormat = "24",
            DecimalSeparator = ".",
            ThousandsSeparator = ",",
            DefaultCulture = "ar-EG",
            ExcessDecimalsPolicy = "Round",
            DefaultTaxSource = "Party",
            IsCompanyOverride = false
        };
    }
}
