using System;
using System.Threading.Tasks;
using ERP.Application.DTOs.SystemSettings;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class SystemFormatSettingsTests
    {
        private static (ErpDbContext Context, IMemoryCache Cache, Mock<ICurrentUserContext> UserMock, Mock<IAuditService> AuditMock, SystemFormatService Service) CreateFixture(int companyId = 1)
        {
            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase($"FormatSettingsDb_{Guid.NewGuid()}")
                .Options;

            var userMock = new Mock<ICurrentUserContext>();
            userMock.Setup(u => u.UserId).Returns("test-admin");
            userMock.Setup(u => u.CompanyId).Returns(companyId);
            userMock.Setup(u => u.BranchId).Returns(1);

            var currentSvcMock = new Mock<ICurrentUserService>();
            currentSvcMock.Setup(u => u.UserId).Returns("test-admin");
            currentSvcMock.Setup(u => u.BranchId).Returns(1);
            currentSvcMock.Setup(u => u.IsSuperAdmin).Returns(true);

            var context = new ErpDbContext(options, currentSvcMock.Object);
            context.Companies.AddRange(
                new Company { Id = 1, Code = "C1", Name = "Company 1", NameAr = "الشركة الأولى", IsActive = true },
                new Company { Id = 2, Code = "C2", Name = "Company 2", NameAr = "الشركة الثانية", IsActive = true }
            );
            context.SaveChanges();

            var cache = new MemoryCache(new MemoryCacheOptions());
            var auditMock = new Mock<IAuditService>();
            var service = new SystemFormatService(context, cache, userMock.Object, auditMock.Object);

            return (context, cache, userMock, auditMock, service);
        }

        [Fact]
        public async Task Defaults_Are_Five_Decimals_DdMmYyyy_And_24Hour()
        {
            var (_, _, _, _, service) = CreateFixture();
            var s = await service.GetSettingsAsync();

            Assert.Equal(5, s.AmountDecimals);
            Assert.Equal(5, s.QuantityDecimals);
            Assert.Equal(5, s.UnitPriceDecimals);
            Assert.Equal(5, s.CostDecimals);
            Assert.Equal(5, s.PercentageDecimals);
            Assert.Equal(5, s.ExchangeRateDecimals);
            Assert.Equal("dd/MM/yyyy", s.DateFormat);
            Assert.Equal("24", s.TimeFormat);
            Assert.Equal(".", s.DecimalSeparator);
            Assert.Equal(",", s.ThousandsSeparator);
        }

        [Fact]
        public async Task Changing_Decimals_Updates_Display_Without_Changing_Stored_Value()
        {
            var (_, _, _, _, service) = CreateFixture();
            decimal storedValue = 123.456789m;

            // Default 5 decimals
            Assert.Equal("123.45679", service.FormatAmount(storedValue));

            // Change Amount to 2, Quantity to 3, UnitPrice to 6
            var dto = SystemFormatSettingsDto.CreateDefault(null);
            dto.AmountDecimals = 2;
            dto.QuantityDecimals = 3;
            dto.UnitPriceDecimals = 6;
            var res = await service.SaveSettingsAsync(dto, "test-admin");
            Assert.True(res.Success);

            Assert.Equal("123.46", service.FormatAmount(storedValue));
            Assert.Equal("123.457", service.FormatQuantity(storedValue));
            Assert.Equal("123.456789", service.FormatUnitPrice(storedValue));
            Assert.Equal(123.456789m, storedValue); // Original value untouched
        }

        [Fact]
        public async Task Changing_DateFormat_TimeFormat_And_Separators_Works_And_Parses_Ambiguous_Dates()
        {
            var (_, _, _, _, service) = CreateFixture();

            // 1. Default dd/MM/yyyy: "03/04/2026" = 3 April 2026
            Assert.True(service.TryParseDate("03/04/2026", out var dtDdMm));
            Assert.Equal(new DateTime(2026, 4, 3), dtDdMm);

            // 2. Switch to MM/dd/yyyy + 12h + comma decimal separator
            var dto = SystemFormatSettingsDto.CreateDefault(null);
            dto.DateFormat = "MM/dd/yyyy";
            dto.TimeFormat = "12";
            dto.DecimalSeparator = ",";
            dto.ThousandsSeparator = ".";
            dto.DefaultCulture = "en-US";
            var res = await service.SaveSettingsAsync(dto, "test-admin");
            Assert.True(res.Success);

            Assert.True(service.TryParseDate("03/04/2026", out var dtMmDd));
            Assert.Equal(new DateTime(2026, 3, 4), dtMmDd);

            Assert.Equal("1.234,56789", service.FormatAmount(1234.56789m));
            Assert.Equal("03/04/2026", service.FormatDate(new DateTime(2026, 3, 4)));
            Assert.Contains("PM", service.FormatTime(new DateTime(2026, 3, 4, 14, 30, 45)));
        }

        [Fact]
        public async Task MultiCompany_Overrides_Are_Isolated_And_Prioritized()
        {
            var (_, _, _, _, service) = CreateFixture();

            // Company 1 override: 2 decimals
            var c1Dto = SystemFormatSettingsDto.CreateDefault(1);
            c1Dto.AmountDecimals = 2;
            var res = await service.SaveSettingsAsync(c1Dto, "test-admin");
            Assert.True(res.Success);

            // Company 1 uses 2 decimals; Company 2 inherits Global default (5 decimals)
            Assert.Equal("100.50", service.FormatAmount(100.5m, companyId: 1));
            Assert.Equal("100.50000", service.FormatAmount(100.5m, companyId: 2));

            // Reset Company 1 back to Global
            var resetRes = await service.ResetToDefaultsAsync(1, "test-admin");
            Assert.True(resetRes.Success);
            Assert.Equal("100.50000", service.FormatAmount(100.5m, companyId: 1));
        }

        [Fact]
        public async Task Validation_Rejects_OutOfRange_Decimals_And_Identical_Separators()
        {
            var (_, _, _, _, service) = CreateFixture();

            var badRange = SystemFormatSettingsDto.CreateDefault(null);
            badRange.AmountDecimals = 9;
            var r1 = await service.SaveSettingsAsync(badRange, "test-admin");
            Assert.False(r1.Success);

            var badSep = SystemFormatSettingsDto.CreateDefault(null);
            badSep.DecimalSeparator = ",";
            badSep.ThousandsSeparator = ",";
            var r2 = await service.SaveSettingsAsync(badSep, "test-admin");
            Assert.False(r2.Success);
        }

        [Fact]
        public void TryParseDecimal_Handles_Arabic_Digits_And_Excel_CopyPaste()
        {
            var (_, _, _, _, service) = CreateFixture();

            Assert.True(service.TryParseDecimal("١,٢٣٤.٥٦٧٨٩\u00A0", out var val1));
            Assert.Equal(1234.56789m, val1);

            Assert.True(service.TryParseDecimal(" 2,500.125 ", out var val2));
            Assert.Equal(2500.125m, val2);
        }
    }
}
