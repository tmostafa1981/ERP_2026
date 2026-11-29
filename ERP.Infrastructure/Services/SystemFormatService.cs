using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.SystemSettings;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ERP.Infrastructure.Services
{
    public class SystemFormatService : ISystemFormatService
    {
        private readonly ErpDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly ICurrentUserContext _currentUser;
        private readonly IAuditService _audit;

        private const string CachePrefix = "SystemFormatSettings_";
        private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

        public static class Keys
        {
            public const string AmountDecimals = "Format.AmountDecimals";
            public const string QuantityDecimals = "Format.QuantityDecimals";
            public const string UnitPriceDecimals = "Format.UnitPriceDecimals";
            public const string CostDecimals = "Format.CostDecimals";
            public const string PercentageDecimals = "Format.PercentageDecimals";
            public const string ExchangeRateDecimals = "Format.ExchangeRateDecimals";
            public const string DateFormat = "Format.DateFormat";
            public const string TimeFormat = "Format.TimeFormat";
            public const string DecimalSeparator = "Format.DecimalSeparator";
            public const string ThousandsSeparator = "Format.ThousandsSeparator";
            public const string DefaultCulture = "Format.DefaultCulture";
            public const string ExcessDecimalsPolicy = "Format.ExcessDecimalsPolicy";
            public const string DefaultTaxSource = "Format.DefaultTaxSource";
        }

        public SystemFormatService(
            ErpDbContext context,
            IMemoryCache cache,
            ICurrentUserContext currentUser,
            IAuditService audit)
        {
            _context = context;
            _cache = cache;
            _currentUser = currentUser;
            _audit = audit;
        }

        private int? ResolveEffectiveCompanyId(int? companyId)
        {
            if (companyId.HasValue && companyId.Value > 0) return companyId.Value;
            if (_currentUser.CompanyId > 0) return _currentUser.CompanyId;
            return null;
        }

        private static string GetCacheKey(int? companyId) => $"{CachePrefix}{companyId ?? 0}";

        public SystemFormatSettingsDto GetCurrentSettings(int? companyId = null)
        {
            int? effCompanyId = ResolveEffectiveCompanyId(companyId);
            string cacheKey = GetCacheKey(effCompanyId);

            if (_cache.TryGetValue(cacheKey, out SystemFormatSettingsDto? cached) && cached != null)
            {
                return cached;
            }

            // Populate synchronously on cache miss (fast indexed lookup)
            var loaded = LoadSettingsFromDbAsync(effCompanyId, CancellationToken.None).GetAwaiter().GetResult();
            _cache.Set(cacheKey, loaded, CacheDuration);
            return loaded;
        }

        public async Task<SystemFormatSettingsDto> GetSettingsAsync(int? companyId = null, CancellationToken cancellationToken = default)
        {
            int? effCompanyId = companyId.HasValue ? (companyId.Value > 0 ? companyId.Value : null) : ResolveEffectiveCompanyId(null);
            string cacheKey = GetCacheKey(effCompanyId);

            if (_cache.TryGetValue(cacheKey, out SystemFormatSettingsDto? cached) && cached != null)
            {
                return cached;
            }

            var loaded = await LoadSettingsFromDbAsync(effCompanyId, cancellationToken);
            _cache.Set(cacheKey, loaded, CacheDuration);
            return loaded;
        }

        private async Task<SystemFormatSettingsDto> LoadSettingsFromDbAsync(int? companyId, CancellationToken cancellationToken)
        {
            var settings = SystemFormatSettingsDto.CreateDefault(companyId);

            List<SystemSetting> rows;
            try
            {
                rows = await _context.SystemSettings
                    .AsNoTracking()
                    .Where(s => s.SettingKey.StartsWith("Format.") && (s.CompanyId == null || (companyId.HasValue && s.CompanyId == companyId.Value)))
                    .ToListAsync(cancellationToken);
            }
            catch
            {
                // Fallback safely to defaults if table is not yet migrated or transient DB connection fails
                return settings;
            }

            if (!rows.Any())
            {
                return settings;
            }

            // Global defaults first, then company overrides
            var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows.Where(r => r.CompanyId == null))
            {
                merged[r.SettingKey] = r.SettingValue;
            }

            bool hasOverride = false;
            if (companyId.HasValue)
            {
                foreach (var r in rows.Where(r => r.CompanyId == companyId.Value))
                {
                    merged[r.SettingKey] = r.SettingValue;
                    hasOverride = true;
                }
            }

            settings.IsCompanyOverride = hasOverride;

            int ParseDec(string key, int fallback) =>
                merged.TryGetValue(key, out var v) && int.TryParse(v, out var n) ? Math.Clamp(n, 0, 8) : fallback;

            settings.AmountDecimals = ParseDec(Keys.AmountDecimals, 5);
            settings.QuantityDecimals = ParseDec(Keys.QuantityDecimals, 5);
            settings.UnitPriceDecimals = ParseDec(Keys.UnitPriceDecimals, 5);
            settings.CostDecimals = ParseDec(Keys.CostDecimals, 5);
            settings.PercentageDecimals = ParseDec(Keys.PercentageDecimals, 5);
            settings.ExchangeRateDecimals = ParseDec(Keys.ExchangeRateDecimals, 5);

            if (merged.TryGetValue(Keys.DateFormat, out var df) && SystemFormatSettingsDto.AllowedDateFormats.Contains(df))
                settings.DateFormat = df;

            if (merged.TryGetValue(Keys.TimeFormat, out var tf) && (tf == "12" || tf == "24"))
                settings.TimeFormat = tf;

            if (merged.TryGetValue(Keys.DecimalSeparator, out var ds) && (ds == "." || ds == ","))
                settings.DecimalSeparator = ds;

            if (merged.TryGetValue(Keys.ThousandsSeparator, out var ts) && (ts == "," || ts == "." || ts == " " || ts == ""))
                settings.ThousandsSeparator = ts;

            if (settings.DecimalSeparator == settings.ThousandsSeparator)
                settings.ThousandsSeparator = settings.DecimalSeparator == "." ? "," : ".";

            if (merged.TryGetValue(Keys.DefaultCulture, out var cul) && !string.IsNullOrWhiteSpace(cul))
                settings.DefaultCulture = cul;

            if (merged.TryGetValue(Keys.ExcessDecimalsPolicy, out var pol) && (pol == "Round" || pol == "Reject"))
                settings.ExcessDecimalsPolicy = pol;

            if (merged.TryGetValue(Keys.DefaultTaxSource, out var taxSrc) && (taxSrc == "Party" || taxSrc == "Item"))
                settings.DefaultTaxSource = taxSrc;

            return settings;
        }

        public async Task<(bool Success, string Message)> SaveSettingsAsync(
            SystemFormatSettingsDto dto, string userId, CancellationToken cancellationToken = default)
        {
            if (dto == null)
                return (false, "بيانات الإعدادات غير صالحة.");

            // Validate ranges (0..8)
            var decimalFields = new[]
            {
                ("المبالغ المالية", dto.AmountDecimals),
                ("الكميات", dto.QuantityDecimals),
                ("أسعار الوحدات", dto.UnitPriceDecimals),
                ("متوسط التكلفة", dto.CostDecimals),
                ("الضرائب والخصومات", dto.PercentageDecimals),
                ("أسعار الصرف", dto.ExchangeRateDecimals)
            };

            foreach (var (label, val) in decimalFields)
            {
                if (val < 0 || val > 8)
                    return (false, $"عدد المنازل العشرية لحقل ({label}) يجب أن يكون بين 0 و 8.");
            }

            if (!SystemFormatSettingsDto.AllowedDateFormats.Contains(dto.DateFormat))
                return (false, "تنسيق التاريخ المختار غير مدعوم.");

            if (dto.TimeFormat != "12" && dto.TimeFormat != "24")
                return (false, "تنسيق الوقت يجب أن يكون 12 أو 24 ساعة.");

            if (dto.DecimalSeparator != "." && dto.DecimalSeparator != ",")
                return (false, "الفاصل العشري يجب أن يكون نقطة (.) أو فاصلة (,).");

            if (dto.ThousandsSeparator != "," && dto.ThousandsSeparator != "." && dto.ThousandsSeparator != " " && dto.ThousandsSeparator != "")
                return (false, "فاصل الآلاف غير صالح.");

            if (dto.DecimalSeparator == dto.ThousandsSeparator)
                return (false, "لا يمكن أن يكون الفاصل العشري وفاصل الآلاف متطابقين.");

            int? targetCompanyId = dto.CompanyId.HasValue && dto.CompanyId.Value > 0 ? dto.CompanyId.Value : null;
            var oldSettings = await LoadSettingsFromDbAsync(targetCompanyId, cancellationToken);

            var pairs = new (string Key, string Val, string Type)[]
            {
                (Keys.AmountDecimals, dto.AmountDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.QuantityDecimals, dto.QuantityDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.UnitPriceDecimals, dto.UnitPriceDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.CostDecimals, dto.CostDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.PercentageDecimals, dto.PercentageDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.ExchangeRateDecimals, dto.ExchangeRateDecimals.ToString(CultureInfo.InvariantCulture), "int"),
                (Keys.DateFormat, dto.DateFormat, "string"),
                (Keys.TimeFormat, dto.TimeFormat, "string"),
                (Keys.DecimalSeparator, dto.DecimalSeparator, "string"),
                (Keys.ThousandsSeparator, dto.ThousandsSeparator, "string"),
                (Keys.DefaultCulture, string.IsNullOrWhiteSpace(dto.DefaultCulture) ? "ar-EG" : dto.DefaultCulture.Trim(), "string"),
                (Keys.ExcessDecimalsPolicy, dto.ExcessDecimalsPolicy == "Reject" ? "Reject" : "Round", "string"),
                (Keys.DefaultTaxSource, dto.DefaultTaxSource == "Item" ? "Item" : "Party", "string")
            };

            var existingRows = await _context.SystemSettings
                .Where(s => s.SettingKey.StartsWith("Format.") && s.CompanyId == targetCompanyId)
                .ToListAsync(cancellationToken);

            var now = DateTime.UtcNow;
            foreach (var (key, val, type) in pairs)
            {
                var row = existingRows.FirstOrDefault(r => r.SettingKey == key);
                if (row == null)
                {
                    _context.SystemSettings.Add(new SystemSetting
                    {
                        SettingKey = key,
                        SettingValue = val,
                        ValueType = type,
                        CompanyId = targetCompanyId,
                        CreatedAt = now,
                        UpdatedAt = now,
                        UpdatedByUserId = userId
                    });
                }
                else
                {
                    row.SettingValue = val;
                    row.ValueType = type;
                    row.UpdatedAt = now;
                    row.UpdatedByUserId = userId;
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
            await InvalidateAllCachesAsync(targetCompanyId, cancellationToken);

            await _audit.LogUpdateAsync(
                screenCode: "SYS_FORMAT_SETTINGS",
                screenName: "إعدادات دقة الأرقام وتنسيق التاريخ",
                moduleName: "إدارة النظام",
                entityName: "SystemSetting",
                entityId: targetCompanyId?.ToString() ?? "GLOBAL",
                oldValues: oldSettings,
                newValues: dto,
                description: targetCompanyId.HasValue
                    ? $"تحديث إعدادات التنسيق والدقة للشركة رقم ({targetCompanyId.Value})"
                    : "تحديث إعدادات التنسيق والدقة الافتراضية للنظام");

            return (true, "تم حفظ إعدادات الأرقام والتاريخ وتحديثها فوراً على مستوى النظام.");
        }

        public async Task<(bool Success, string Message)> ResetToDefaultsAsync(
            int? companyId, string userId, CancellationToken cancellationToken = default)
        {
            int? targetCompanyId = companyId.HasValue && companyId.Value > 0 ? companyId.Value : null;
            var oldSettings = await LoadSettingsFromDbAsync(targetCompanyId, cancellationToken);

            if (targetCompanyId.HasValue)
            {
                // Remove company-specific overrides so it falls back to global/defaults
                var overrides = await _context.SystemSettings
                    .Where(s => s.SettingKey.StartsWith("Format.") && s.CompanyId == targetCompanyId.Value)
                    .ToListAsync(cancellationToken);
                if (overrides.Any())
                {
                    _context.SystemSettings.RemoveRange(overrides);
                    await _context.SaveChangesAsync(cancellationToken);
                }

                await InvalidateAllCachesAsync(targetCompanyId, cancellationToken);

                await _audit.LogUpdateAsync(
                    screenCode: "SYS_FORMAT_SETTINGS",
                    screenName: "إعدادات دقة الأرقام وتنسيق التاريخ",
                    moduleName: "إدارة النظام",
                    entityName: "SystemSetting",
                    entityId: targetCompanyId.Value.ToString(),
                    oldValues: oldSettings,
                    newValues: SystemFormatSettingsDto.CreateDefault(targetCompanyId),
                    description: $"استعادة الإعدادات الافتراضية للشركة رقم ({targetCompanyId.Value})");

                return (true, "تمت استعادة الإعدادات الافتراضية وإلغاء تخصيص الشركة بنجاح.");
            }

            var defaults = SystemFormatSettingsDto.CreateDefault(null);
            return await SaveSettingsAsync(defaults, userId, cancellationToken);
        }

        public void InvalidateCache(int? companyId = null)
        {
            _cache.Remove(GetCacheKey(companyId));
            _cache.Remove(GetCacheKey(null));
        }

        private async Task InvalidateAllCachesAsync(int? companyId, CancellationToken cancellationToken)
        {
            _cache.Remove(GetCacheKey(companyId));
            if (!companyId.HasValue)
            {
                _cache.Remove(GetCacheKey(null));
                var companyIds = await _context.Companies.AsNoTracking().Select(c => c.Id).ToListAsync(cancellationToken);
                foreach (var cid in companyIds)
                {
                    _cache.Remove(GetCacheKey(cid));
                }
            }
        }

        private NumberFormatInfo BuildNumberFormat(SystemFormatSettingsDto s, int decimals)
        {
            var nfi = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
            nfi.NumberDecimalDigits = Math.Clamp(decimals, 0, 8);
            nfi.NumberDecimalSeparator = s.DecimalSeparator;
            nfi.NumberGroupSeparator = s.ThousandsSeparator;
            nfi.NumberGroupSizes = string.IsNullOrEmpty(s.ThousandsSeparator) ? new[] { 0 } : new[] { 3 };
            return nfi;
        }

        public string FormatNumber(decimal value, int decimals, int? companyId = null)
        {
            var s = GetCurrentSettings(companyId);
            var nfi = BuildNumberFormat(s, decimals);
            decimal rounded = Math.Round(value, Math.Clamp(decimals, 0, 8), MidpointRounding.AwayFromZero);
            return rounded.ToString("N", nfi);
        }

        public string FormatAmount(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).AmountDecimals, companyId);

        public string FormatQuantity(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).QuantityDecimals, companyId);

        public string FormatUnitPrice(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).UnitPriceDecimals, companyId);

        public string FormatCost(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).CostDecimals, companyId);

        public string FormatPercentage(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).PercentageDecimals, companyId);

        public string FormatExchangeRate(decimal value, int? companyId = null) =>
            FormatNumber(value, GetCurrentSettings(companyId).ExchangeRateDecimals, companyId);

        public string FormatDate(DateTime value, int? companyId = null)
        {
            var s = GetCurrentSettings(companyId);
            var culture = CultureInfo.GetCultureInfo(s.DefaultCulture);
            return value.ToString(s.DateFormat, culture);
        }

        public string FormatDate(DateTime? value, string emptyText = "-", int? companyId = null) =>
            value.HasValue ? FormatDate(value.Value, companyId) : emptyText;

        public string FormatTime(DateTime value, int? companyId = null)
        {
            var s = GetCurrentSettings(companyId);
            var culture = CultureInfo.GetCultureInfo(s.DefaultCulture);
            string pattern = s.TimeFormat == "12" ? "hh:mm:ss tt" : "HH:mm:ss";
            return value.ToString(pattern, culture);
        }

        public string FormatDateTime(DateTime value, int? companyId = null) =>
            $"{FormatDate(value, companyId)} {FormatTime(value, companyId)}";

        public bool TryParseDecimal(string? input, out decimal result, int? companyId = null)
        {
            result = 0m;
            if (string.IsNullOrWhiteSpace(input)) return false;

            string normalized = NormalizeDigits(input.Trim());
            var s = GetCurrentSettings(companyId);

            // Remove thousands separator if present, then normalize decimal separator to '.'
            if (!string.IsNullOrEmpty(s.ThousandsSeparator) && s.ThousandsSeparator != s.DecimalSeparator)
            {
                normalized = normalized.Replace(s.ThousandsSeparator, "");
            }

            if (s.DecimalSeparator == ",")
            {
                normalized = normalized.Replace(",", ".");
            }

            // Strip common whitespace or non-breaking spaces from Excel copy/paste
            normalized = normalized.Replace("\u00A0", "").Replace(" ", "");

            return decimal.TryParse(normalized, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result);
        }

        public bool TryParseDate(string? input, out DateTime result, int? companyId = null)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(input)) return false;

            string normalized = NormalizeDigits(input.Trim());
            var s = GetCurrentSettings(companyId);
            var culture = CultureInfo.GetCultureInfo(s.DefaultCulture);

            // Try configured date format first, then ISO yyyy-MM-dd (HTML <input type="date">)
            var formats = new[] { s.DateFormat, "yyyy-MM-dd", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy/MM/dd", "dd-MM-yyyy" };
            if (DateTime.TryParseExact(normalized, formats, culture, DateTimeStyles.None, out result))
                return true;

            return DateTime.TryParseExact(normalized, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
        }

        private static string NormalizeDigits(string input)
        {
            var chars = input.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (c >= '\u0660' && c <= '\u0669') // Arabic-Indic
                    chars[i] = (char)('0' + (c - '\u0660'));
                else if (c >= '\u06F0' && c <= '\u06F9') // Extended Arabic-Indic
                    chars[i] = (char)('0' + (c - '\u06F0'));
            }
            return new string(chars);
        }
    }
}
