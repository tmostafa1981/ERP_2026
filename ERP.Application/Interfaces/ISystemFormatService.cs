using System;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.SystemSettings;

namespace ERP.Application.Interfaces
{
    public interface ISystemFormatService
    {
        Task<SystemFormatSettingsDto> GetSettingsAsync(int? companyId = null, CancellationToken cancellationToken = default);
        SystemFormatSettingsDto GetCurrentSettings(int? companyId = null);
        Task<(bool Success, string Message)> SaveSettingsAsync(SystemFormatSettingsDto dto, string userId, CancellationToken cancellationToken = default);
        Task<(bool Success, string Message)> ResetToDefaultsAsync(int? companyId, string userId, CancellationToken cancellationToken = default);
        void InvalidateCache(int? companyId = null);

        string FormatAmount(decimal value, int? companyId = null);
        string FormatQuantity(decimal value, int? companyId = null);
        string FormatUnitPrice(decimal value, int? companyId = null);
        string FormatCost(decimal value, int? companyId = null);
        string FormatPercentage(decimal value, int? companyId = null);
        string FormatExchangeRate(decimal value, int? companyId = null);
        string FormatNumber(decimal value, int decimals, int? companyId = null);

        string FormatDate(DateTime value, int? companyId = null);
        string FormatDate(DateTime? value, string emptyText = "-", int? companyId = null);
        string FormatTime(DateTime value, int? companyId = null);
        string FormatDateTime(DateTime value, int? companyId = null);

        bool TryParseDecimal(string? input, out decimal result, int? companyId = null);
        bool TryParseDate(string? input, out DateTime result, int? companyId = null);
    }
}
