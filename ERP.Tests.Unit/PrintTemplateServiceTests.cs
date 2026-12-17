using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;
using ERP.Application.Interfaces;
using ERP.Application.Models;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using ERP.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class PrintTemplateServiceTests
    {
        private static (
            ErpDbContext context,
            PrintTemplateService service,
            Mock<IAuditService> auditMock,
            Mock<ICurrentUserContext> currentUserMock)
            CreateService(
                string dbName,
                int companyId = 1,
                int branchId = 1,
                bool hasAllBranches = true,
                bool isGlobalAdmin = true,
                HashSet<string>? permissions = null)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(hasAllBranches);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(dbName)
                .Options;

            var context = new ErpDbContext(options, userMock.Object);

            var currentUserMock = new Mock<ICurrentUserContext>();
            currentUserMock.Setup(c => c.UserId).Returns($"user-{companyId}-{branchId}");
            currentUserMock.Setup(c => c.Username).Returns(hasAllBranches ? "admin" : $"branch{branchId}_user");
            currentUserMock.Setup(c => c.CompanyId).Returns(companyId);
            currentUserMock.Setup(c => c.CompanyName).Returns($"Company {companyId}");
            currentUserMock.Setup(c => c.BranchId).Returns(branchId);
            currentUserMock.Setup(c => c.BranchName).Returns($"Branch {branchId}");
            currentUserMock.Setup(c => c.IsAuthenticated).Returns(true);
            currentUserMock.Setup(c => c.HasAllBranches).Returns(hasAllBranches);
            currentUserMock.Setup(c => c.CanAccessCompany(It.IsAny<int>()))
                .Returns((int cid) => hasAllBranches || cid == companyId);
            currentUserMock.Setup(c => c.CanAccessBranch(It.IsAny<int>()))
                .Returns((int bid) => hasAllBranches || bid == branchId);

            if (permissions != null)
            {
                currentUserMock.Setup(c => c.HasPermission(It.IsAny<string>()))
                    .Returns((string code) =>
                    {
                        if (string.IsNullOrWhiteSpace(code)) return false;
                        return code.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Any(p => permissions.Contains(p));
                    });
            }
            else
            {
                currentUserMock.Setup(c => c.HasPermission(It.IsAny<string>()))
                    .Returns((string code) => isGlobalAdmin
                        || (!code.Contains("Roles.Edit", StringComparison.OrdinalIgnoreCase)
                            && !code.Contains("ManageGlobal", StringComparison.OrdinalIgnoreCase)));
            }

            var auditMock = new Mock<IAuditService>();
            var service = new PrintTemplateService(context, currentUserMock.Object, auditMock.Object);

            return (context, service, auditMock, currentUserMock);
        }

        private static byte[] CreateMinimalValidPng(int width = 64, int height = 64)
        {
            // Minimal valid PNG signature + IHDR chunk (24+ bytes)
            var bytes = new byte[33];
            byte[] sig = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
            Array.Copy(sig, 0, bytes, 0, 8);
            // Chunk length = 13
            bytes[11] = 13;
            // "IHDR"
            bytes[12] = (byte)'I';
            bytes[13] = (byte)'H';
            bytes[14] = (byte)'D';
            bytes[15] = (byte)'R';
            // Big-endian width & height
            bytes[16] = (byte)((width >> 24) & 0xFF);
            bytes[17] = (byte)((width >> 16) & 0xFF);
            bytes[18] = (byte)((width >> 8) & 0xFF);
            bytes[19] = (byte)(width & 0xFF);
            bytes[20] = (byte)((height >> 24) & 0xFF);
            bytes[21] = (byte)((height >> 16) & 0xFF);
            bytes[22] = (byte)((height >> 8) & 0xFF);
            bytes[23] = (byte)(height & 0xFF);
            return bytes;
        }

        // ═══════════ BASELINE & SCENARIO 14: AUTHORIZED USERS CAN STILL USE VALID TEMPLATES ═══════════

        [Fact]
        public async Task SaveAndResolve_PrioritizesBranchSpecificOverCompanyAndGlobalDefault()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, service, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Test Co", NameAr = "شركة الاختبار" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "Main", NameAr = "الفرع الرئيسي", CompanyId = 1 });
            await context.SaveChangesAsync();

            var globalSave = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "GLOBAL_DEFAULT",
                NameAr = "القالب العام",
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A4", Theme = "classic" }
            });
            Assert.True(globalSave.Success);

            var fallbackRes = await service.ResolveForReportAsync("Reports.TrialBalance");
            Assert.True(fallbackRes.IsAuthorized);
            Assert.Equal(globalSave.Id, fallbackRes.ActiveTemplateId);
            Assert.Equal("classic", fallbackRes.EffectiveConfig.Theme);

            var compSave = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "كشف حساب - كل الفروع",
                ScopeToCurrentBranchOnly = false,
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A4", Orientation = "landscape", Theme = "modern" }
            });
            Assert.True(compSave.Success);

            var compRes = await service.ResolveForReportAsync("Reports.AccountStatement");
            Assert.Equal(compSave.Id, compRes.ActiveTemplateId);
            Assert.Equal("landscape", compRes.EffectiveConfig.Orientation);

            var branchSave = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "كشف حساب - الفرع الرئيسي",
                ScopeToCurrentBranchOnly = true,
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A5", Theme = "compact" }
            });
            Assert.True(branchSave.Success);

            var branchRes = await service.ResolveForReportAsync("Reports.AccountStatement");
            Assert.Equal(branchSave.Id, branchRes.ActiveTemplateId);
            Assert.Equal("A5", branchRes.EffectiveConfig.PaperSize);
        }

        [Fact]
        public async Task BranchIsolation_HidesOtherBranchTemplates()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, branch1Service, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false);

            var b1Save = await branch1Service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "CashBankVouchers.Print",
                NameAr = "سند خاص بفرع 1",
                ScopeToCurrentBranchOnly = true,
                IsDefault = true
            });
            Assert.True(b1Save.Success);

            var (_, branch2Service, _, _) = CreateService(dbName, companyId: 1, branchId: 2, hasAllBranches: false, isGlobalAdmin: false);
            var listB2 = await branch2Service.GetAllAsync();
            Assert.Empty(listB2);

            var fetchedB2 = await branch2Service.GetByIdAsync(b1Save.Id);
            Assert.Null(fetchedB2);

            var deleteB2 = await branch2Service.DeleteAsync(b1Save.Id);
            Assert.False(deleteB2.Success);
        }

        [Fact]
        public async Task SetDefault_Clone_And_ArchiveOnDelete_WorkCleanly()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, service, _, _) = CreateService(dbName);

            var t1 = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب 1",
                IsDefault = true
            });
            Assert.True(t1.Success);

            var clone = await service.CloneAsync(t1.Id, "قالب 2 المنسوخ");
            Assert.True(clone.Success);
            Assert.True(clone.NewId > 0);

            var setDef = await service.SetDefaultAsync(clone.NewId);
            Assert.True(setDef.Success);

            var t1Detail = await service.GetByIdAsync(t1.Id);
            var t2Detail = await service.GetByIdAsync(clone.NewId);
            Assert.False(t1Detail!.IsDefault);
            Assert.True(t2Detail!.IsDefault);

            // Delete now archives instead of physical deletion
            var del = await service.DeleteAsync(t1.Id);
            Assert.True(del.Success);

            var archivedRow = await context.PrintTemplates.AsNoTracking().FirstOrDefaultAsync(t => t.Id == t1.Id);
            Assert.NotNull(archivedRow);
            Assert.False(archivedRow!.IsActive);
            Assert.False(archivedRow.IsDefault);

            // Archived template is excluded from Resolve and cannot be set as default
            var resolved = await service.ResolveForReportAsync("Reports.AccountStatement");
            Assert.DoesNotContain(resolved.AvailableTemplates, t => t.Id == t1.Id);

            var setDefArchived = await service.SetDefaultAsync(t1.Id);
            Assert.False(setDefArchived.Success);
        }

        // ═══════════ SCENARIO 1: BRANCH USER CANNOT EDIT COMPANY TEMPLATE ═══════════

        [Fact]
        public async Task Security_BranchUser_CannotEdit_CompanyTemplate()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, adminService, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: true, isGlobalAdmin: true);

            var companyTemplate = await adminService.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب الشركة الرسمي",
                ScopeToCurrentBranchOnly = false,
                IsDefault = true
            });
            Assert.True(companyTemplate.Success);

            var (_, branchService, auditMock, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false);
            var editAttempt = await branchService.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = companyTemplate.Id,
                RowVersionBase64 = companyTemplate.RowVersionBase64,
                ReportKey = "Documents.Details",
                NameAr = "محاولة تعديل غير مصرحة",
                ScopeToCurrentBranchOnly = false,
                IsDefault = true
            });

            Assert.False(editAttempt.Success);
            auditMock.Verify(a => a.LogFailedAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                "PrintTemplate", companyTemplate.Id.ToString(), AuditAction.Update, It.IsAny<string>()), Times.Once);
        }

        // ═══════════ SCENARIO 2: BRANCH USER CANNOT DELETE GLOBAL TEMPLATE ═══════════

        [Fact]
        public async Task Security_BranchUser_CannotDelete_GlobalTemplate()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, _, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            var globalTemplate = new PrintTemplate
            {
                ReportKey = "GLOBAL_DEFAULT",
                NameAr = "القالب العام للنظام",
                CompanyId = null,
                BranchId = null,
                IsDefault = true,
                IsActive = true,
                ConfigJson = "{}",
                RowVersion = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }
            };
            context.PrintTemplates.Add(globalTemplate);
            await context.SaveChangesAsync();

            var (_, branchService, auditMock, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false);
            var delResult = await branchService.DeleteAsync(globalTemplate.Id);

            Assert.False(delResult.Success);
            var stillActive = await context.PrintTemplates.AsNoTracking().FirstAsync(t => t.Id == globalTemplate.Id);
            Assert.True(stillActive.IsActive);
            Assert.True(stillActive.IsDefault);
            auditMock.Verify(a => a.LogFailedAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                "PrintTemplate", globalTemplate.Id.ToString(), AuditAction.Delete, It.IsAny<string>()), Times.Once);
        }

        // ═══════════ SCENARIO 3: BRANCH USER CANNOT CHANGE COMPANYID OR BRANCHID VIA FORGED REQUEST ═══════════

        [Fact]
        public async Task Security_BranchUser_CannotChangeScope_ViaForgedRequest()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, branchService, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false);

            // Attempt 1: Create company-wide template as branch-restricted user -> rejected
            var forgedCreate = await branchService.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "محاولة إنشاء قالب شركة",
                ScopeToCurrentBranchOnly = false,
                IsDefault = true
            });
            Assert.False(forgedCreate.Success);

            // Create valid branch template first
            var validBranch = await branchService.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب فرع 1",
                ScopeToCurrentBranchOnly = true,
                IsDefault = true
            });
            Assert.True(validBranch.Success);

            // Attempt 2: Promote branch template to company-wide (BranchId = null) -> rejected
            var forgedPromote = await branchService.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = validBranch.Id,
                RowVersionBase64 = validBranch.RowVersionBase64,
                ReportKey = "Documents.Details",
                NameAr = "ترقية غير مصرحة للشركة",
                ScopeToCurrentBranchOnly = false,
                IsDefault = true
            });
            Assert.False(forgedPromote.Success);

            var dbRow = await context.PrintTemplates.AsNoTracking().FirstAsync(t => t.Id == validBranch.Id);
            Assert.Equal(1, dbRow.CompanyId);
            Assert.Equal(1, dbRow.BranchId);
        }

        // ═══════════ SCENARIO 4: UNAUTHORIZED USER CANNOT RESOLVE ANOTHER BRANCH'S DOCUMENT ═══════════

        [Fact]
        public async Task Security_UnauthorizedUser_CannotResolve_OtherBranchDocument()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, _, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.AddRange(
                new Branch { Id = 1, CompanyId = 1, Code = "B1", Name = "B1", NameAr = "فرع 1" },
                new Branch { Id = 2, CompanyId = 1, Code = "B2", Name = "B2", NameAr = "فرع 2" });
            context.TransactionTypes.Add(new TransactionType
            {
                Id = 3, Code = "SI_MAIN", NameAr = "فاتورة مبيعات", NameEn = "Sales Invoice",
                Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice
            });
            context.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 500, DocumentNumber = "SI-0500", TransactionTypeId = 3, BranchId = 2,
                FiscalYearId = 1, CurrencyId = 1, DocumentDate = DateTime.UtcNow
            });
            await context.SaveChangesAsync();

            var perms = new HashSet<string> { "Sales.SalesInvoice.View", "Sales.SalesInvoice.ViewPrice" };
            var (_, branch1Service, auditMock, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false, permissions: perms);

            var res = await branch1Service.ResolveForReportAsync("Documents.Details", templateId: null, documentId: 500, transactionTypeId: 3);
            Assert.False(res.IsAuthorized);
            Assert.Equal(403, res.HttpStatusCode);

            // Non-existent document returns 404
            var missingRes = await branch1Service.ResolveForReportAsync("Documents.Details", templateId: null, documentId: 99999);
            Assert.False(missingRes.IsAuthorized);
            Assert.Equal(404, missingRes.HttpStatusCode);

            auditMock.Verify(a => a.LogFailedAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                "DocumentHeader", "500", AuditAction.Print, It.IsAny<string>()), Times.Once);
        }

        // ═══════════ SCENARIO 5: USER WITHOUT VIEWCOST CANNOT RECEIVE COST FIELDS ═══════════

        [Fact]
        public async Task Security_UserWithoutViewCost_CannotReceiveCostFields()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>
            {
                "Inventory.Documents.View",
                "Inventory.Documents.ViewPrice"
                // Note: NO Inventory.Documents.ViewCost
            };
            var (_, service, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false, permissions: perms);

            var catalog = service.GetReportCatalog();
            var stockReport = catalog.First(c => c.ReportKey == "InventoryReports.StockBalances");
            Assert.DoesNotContain(stockReport.DefaultColumns, c => c.Key == "متوسط التكلفة" || c.Key == "إجمالي القيمة");

            var resolved = await service.ResolveForReportAsync("InventoryReports.StockBalances");
            Assert.True(resolved.IsAuthorized);
            Assert.False(resolved.CanViewCost);
            Assert.Contains("متوسط التكلفة", resolved.RestrictedColumnKeys);
            Assert.Contains("إجمالي القيمة", resolved.RestrictedColumnKeys);
        }

        // ═══════════ SCENARIO 6: USER WITHOUT VIEWPRICE CANNOT RECEIVE PRICE FIELDS ═══════════

        [Fact]
        public async Task Security_UserWithoutViewPrice_CannotReceivePriceFields()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, _, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, CompanyId = 1, Code = "B1", Name = "B1", NameAr = "فرع 1" });
            context.TransactionTypes.Add(new TransactionType
            {
                Id = 3, Code = "SI_MAIN", NameAr = "فاتورة مبيعات", NameEn = "Sales Invoice",
                Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice
            });
            context.DocumentHeaders.Add(new DocumentHeader
            {
                Id = 101, DocumentNumber = "SI-0101", TransactionTypeId = 3, BranchId = 1,
                FiscalYearId = 1, CurrencyId = 1, DocumentDate = DateTime.UtcNow
            });
            await context.SaveChangesAsync();

            var perms = new HashSet<string>
            {
                "Sales.SalesInvoice.View"
                // Note: NO Sales.SalesInvoice.ViewPrice and NO Sales.SalesInvoice.ViewCost
            };
            var (_, service, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false, permissions: perms);

            var catalog = service.GetReportCatalog(transactionTypeId: 3);
            var docDef = catalog.First(c => c.ReportKey == "Documents.Details");
            Assert.DoesNotContain(docDef.DefaultColumns, c => c.Key == "سعر الوحدة" || c.Key == "الإجمالي الصافي" || c.Key == "الخصم");

            var resolved = await service.ResolveForReportAsync("Documents.Details", documentId: 101, transactionTypeId: 3);
            Assert.True(resolved.IsAuthorized);
            Assert.False(resolved.CanViewPrice);
            Assert.Contains("سعر الوحدة", resolved.RestrictedColumnKeys);
            Assert.Contains("الإجمالي الصافي", resolved.RestrictedColumnKeys);
        }

        // ═══════════ SCENARIO 7, 8, 9: ROWVERSION MISSING, INVALID, AND CONCURRENT CONFLICT ═══════════

        [Fact]
        public async Task Concurrency_MissingInvalidAndStaleRowVersion_AreRejectedSafely()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, service, _, _) = CreateService(dbName);

            var created = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب تزامن",
                IsDefault = true
            });
            Assert.True(created.Success);
            Assert.False(string.IsNullOrWhiteSpace(created.RowVersionBase64));

            // 7. Missing RowVersion rejected
            var missingRv = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = created.Id,
                RowVersionBase64 = null,
                ReportKey = "Reports.AccountStatement",
                NameAr = "تعديل بدون تزامن"
            });
            Assert.False(missingRv.Success);

            // 8. Invalid/malformed Base64 RowVersion rejected safely (no uncaught FormatException)
            var invalidRv = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = created.Id,
                RowVersionBase64 = "!!!NOT_VALID_BASE64!!!",
                ReportKey = "Reports.AccountStatement",
                NameAr = "تعديل بتزامن تالف"
            });
            Assert.False(invalidRv.Success);

            // 9. Concurrent edits: User A saves successfully, User B with stale RowVersion gets conflict
            var userAUpdate = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = created.Id,
                RowVersionBase64 = created.RowVersionBase64,
                ReportKey = "Reports.AccountStatement",
                NameAr = "تعديل المستخدم أ"
            });
            Assert.True(userAUpdate.Success);
            Assert.NotEqual(created.RowVersionBase64, userAUpdate.RowVersionBase64);

            var userBConflict = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = created.Id,
                RowVersionBase64 = created.RowVersionBase64, // stale!
                ReportKey = "Reports.AccountStatement",
                NameAr = "تعديل المستخدم ب"
            });
            Assert.False(userBConflict.Success);
            Assert.Contains("مستخدم آخر", userBConflict.Message);
        }

        // ═══════════ SCENARIO 10 & 11: SVG UPLOAD & INVALID IMAGE SIGNATURES REJECTED ═══════════

        [Fact]
        public async Task UploadLogo_RejectsSvgAndInvalidSignatures_AcceptsValidPng()
        {
            var serviceMock = new Mock<IPrintTemplateService>();
            var tempRoot = Path.Combine(Path.GetTempPath(), "erp_print_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            try
            {
                var envMock = new Mock<IWebHostEnvironment>();
                envMock.Setup(e => e.WebRootPath).Returns(tempRoot);

                var controller = new PrintTemplatesController(serviceMock.Object, envMock.Object);

                // 10. SVG upload rejected (Stored XSS prevention)
                var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'></svg>");
                var svgFile = new FormFile(new MemoryStream(svgBytes), 0, svgBytes.Length, "file", "xss.svg")
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "image/svg+xml"
                };
                var svgResult = Assert.IsType<JsonResult>(await controller.UploadLogo(svgFile));
                var svgJson = JsonSerializer.Serialize(svgResult.Value);
                Assert.Contains("\"success\":false", svgJson);

                // 11. Fake PNG (HTML/script disguised as .png) rejected by magic-byte validation
                var fakePngBytes = Encoding.UTF8.GetBytes("<html><script>alert('xss')</script></html>");
                var fakePngFile = new FormFile(new MemoryStream(fakePngBytes), 0, fakePngBytes.Length, "file", "../../evil.png")
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "image/png"
                };
                var fakeResult = Assert.IsType<JsonResult>(await controller.UploadLogo(fakePngFile));
                var fakeJson = JsonSerializer.Serialize(fakeResult.Value);
                Assert.Contains("\"success\":false", fakeJson);

                // Valid PNG accepted with server-generated random filename
                var pngBytes = CreateMinimalValidPng(128, 128);
                var validPngFile = new FormFile(new MemoryStream(pngBytes), 0, pngBytes.Length, "file", "../company logo.png")
                {
                    Headers = new HeaderDictionary(),
                    ContentType = "image/png"
                };
                var okResult = Assert.IsType<JsonResult>(await controller.UploadLogo(validPngFile));
                var okJson = JsonSerializer.Serialize(okResult.Value);
                Assert.Contains("\"success\":true", okJson);
                Assert.Contains("/uploads/print-logos/logo_", okJson);
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
            }
        }

        // ═══════════ SCENARIO 12: UNSAFE CSS AND URLS REJECTED ═══════════

        [Fact]
        public async Task Security_UnsafeCssAndLogoUrls_AreRejected()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, service, _, _) = CreateService(dbName);

            // Unsafe CSS in PrimaryColor
            var badColor = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب غير آمن 1",
                Config = new PrintTemplateConfigDto { PrimaryColor = "#000;background:url(javascript:alert(1))" }
            });
            Assert.False(badColor.Success);

            // Unsafe FontFamily
            var badFont = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب غير آمن 2",
                Config = new PrintTemplateConfigDto { FontFamily = "Cairo';}body{display:none}" }
            });
            Assert.False(badFont.Success);

            // Unsafe javascript: LogoUrl
            var badJsUrl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب غير آمن 3",
                Config = new PrintTemplateConfigDto { LogoUrl = "javascript:alert(1)" }
            });
            Assert.False(badJsUrl.Success);

            // Unsafe SVG LogoUrl
            var badSvgUrl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب غير آمن 4",
                Config = new PrintTemplateConfigDto { LogoUrl = "/uploads/print-logos/xss.svg" }
            });
            Assert.False(badSvgUrl.Success);
        }

        // ═══════════ SCENARIO 13: AUDIT RECORDS CREATED FOR SUPPORTED OPERATIONS ═══════════

        [Fact]
        public async Task Audit_RecordsCreatedForCreateUpdateSetDefaultCloneArchiveAndPrint()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, service, auditMock, _) = CreateService(dbName);

            var created = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب تدقيق",
                IsDefault = false
            });
            Assert.True(created.Success);

            var updated = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                Id = created.Id,
                RowVersionBase64 = created.RowVersionBase64,
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب تدقيق محدث",
                IsDefault = false
            });
            Assert.True(updated.Success);

            await service.SetDefaultAsync(created.Id);
            var cloned = await service.CloneAsync(created.Id, "نسخة تدقيق");
            await service.LogPrintAsync("Reports.AccountStatement", created.Id, documentId: null, isReprint: false);
            await service.DeleteAsync(cloned.NewId);

            auditMock.Verify(a => a.LogCreateAsync(
                "SystemSettings.PrintTemplates", It.IsAny<string>(), "SystemSettings",
                "PrintTemplate", It.IsAny<string>(), It.IsAny<object>(), It.IsAny<string>()), Times.Exactly(2)); // Create + Clone

            auditMock.Verify(a => a.LogUpdateAsync(
                "SystemSettings.PrintTemplates", It.IsAny<string>(), "SystemSettings",
                "PrintTemplate", created.Id.ToString(), It.IsAny<object>(), It.IsAny<object>(), It.IsAny<string>()), Times.Exactly(2)); // Update + SetDefault

            auditMock.Verify(a => a.LogDeleteAsync(
                "SystemSettings.PrintTemplates", It.IsAny<string>(), "SystemSettings",
                "PrintTemplate", cloned.NewId.ToString(), It.IsAny<object>(), It.IsAny<string>()), Times.Once);

            auditMock.Verify(a => a.LogAsync(It.Is<AuditLogEntry>(e => e.Action == AuditAction.Print && e.Success)), Times.Once);
        }

        // ═══════════ SCENARIO 15: ARABIC AND ENGLISH TEXT REMAIN INTACT ═══════════

        [Fact]
        public async Task Localization_ArabicAndEnglishText_RemainIntactAfterSanitization()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, service, _, _) = CreateService(dbName);

            var saved = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "فاتورة مبيعات معتمدة - المركز الرئيسي",
                NameEn = "Official Sales Invoice - Main Center",
                Description = "Arabic & English template description / وصف عربي وإنجليزي",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    PrimaryColor = "#0d6efd",
                    AccentColor = "#1e293b",
                    HeaderBgColor = "#f1f5f9",
                    FontFamily = "Cairo",
                    CustomCompanyName = "شركة سوي تك - Sewtec Group",
                    CustomReportTitle = "فاتورة ضريبية / Tax Invoice",
                    FooterText = "شكراً لتعاملكم معنا - Thank you for your business",
                    NotesText = "البضاعة المباعة لا ترد بعد 14 يوماً.\nGoods cannot be returned after 14 days."
                }
            });

            Assert.True(saved.Success);
            var fetched = await service.GetByIdAsync(saved.Id);
            Assert.NotNull(fetched);
            Assert.Equal("فاتورة مبيعات معتمدة - المركز الرئيسي", fetched!.NameAr);
            Assert.Equal("Official Sales Invoice - Main Center", fetched.NameEn);
            Assert.Equal("شركة سوي تك - Sewtec Group", fetched.Config.CustomCompanyName);
            Assert.Equal("فاتورة ضريبية / Tax Invoice", fetched.Config.CustomReportTitle);
            Assert.Equal("شكراً لتعاملكم معنا - Thank you for your business", fetched.Config.FooterText);
            Assert.Contains("Goods cannot be returned", fetched.Config.NotesText);
        }

        // ═══════════ PHASE 2B: TRANSACTIONTYPE, SUBTYPE, REPORTTYPE, PRINT PROFILE & APPROVAL TESTS ═══════════

        [Fact]
        public async Task Scope_TransactionTypeAndSubType_ResolveDeterministically()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, service, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, CompanyId = 1, Code = "B1", Name = "B1", NameAr = "فرع 1" });
            context.TransactionTypes.AddRange(
                new TransactionType { Id = 3, Code = "SI_MAIN", NameAr = "فاتورة مبيعات", NameEn = "Sales Invoice", Module = TransactionModule.Sales, BaseNature = DocumentBaseNature.Invoice },
                new TransactionType { Id = 6, Code = "PI_MAIN", NameAr = "فاتورة مشتريات", NameEn = "Purchase Invoice", Module = TransactionModule.Purchase, BaseNature = DocumentBaseNature.Invoice },
                new TransactionType { Id = 17, Code = "WH-ISS", NameAr = "إذن صرف مخزني", NameEn = "Warehouse Issue", Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.IssueVoucher }
            );
            context.DocumentHeaders.AddRange(
                new DocumentHeader { Id = 201, DocumentNumber = "SI-201", TransactionTypeId = 3, BranchId = 1, FiscalYearId = 1, CurrencyId = 1, PaymentMethod = VoucherPaymentMethod.Cash, DocumentDate = DateTime.UtcNow },
                new DocumentHeader { Id = 202, DocumentNumber = "PI-202", TransactionTypeId = 6, BranchId = 1, FiscalYearId = 1, CurrencyId = 1, PaymentMethod = VoucherPaymentMethod.BankTransfer, DocumentDate = DateTime.UtcNow },
                new DocumentHeader { Id = 203, DocumentNumber = "ISS-203", TransactionTypeId = 17, BranchId = 1, FiscalYearId = 1, CurrencyId = 1, DocumentDate = DateTime.UtcNow }
            );
            context.VoucherHeaders.AddRange(
                new VoucherHeader { Id = 301, VoucherNumber = "RV-301", VoucherType = VoucherType.Receipt, BranchId = 1, FiscalYearId = 1, CurrencyId = 1, VoucherDate = DateTime.UtcNow },
                new VoucherHeader { Id = 302, VoucherNumber = "PV-302", VoucherType = VoucherType.Payment, BranchId = 1, FiscalYearId = 1, CurrencyId = 1, VoucherDate = DateTime.UtcNow }
            );
            await context.SaveChangesAsync();

            var siTpl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                TransactionTypeId = 3,
                NameAr = "قالب فاتورة مبيعات",
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A4" }
            });
            var piTpl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                TransactionTypeId = 6,
                NameAr = "قالب فاتورة مشتريات",
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A5" }
            });
            var rvTpl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "CashBankVouchers.Print",
                DocumentType = "CashBankVoucher",
                DocumentSubType = "Receipt",
                NameAr = "قالب سند قبض",
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A5" }
            });
            var pvTpl = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "CashBankVouchers.Print",
                DocumentType = "CashBankVoucher",
                DocumentSubType = "Payment",
                NameAr = "قالب سند صرف",
                IsDefault = true,
                Config = new PrintTemplateConfigDto { PaperSize = "A4" }
            });

            Assert.True(siTpl.Success && piTpl.Success && rvTpl.Success && pvTpl.Success);

            var resSi = await service.ResolveForReportAsync("Documents.Details", documentId: 201);
            var resPi = await service.ResolveForReportAsync("Documents.Details", documentId: 202);
            var resRv = await service.ResolveForReportAsync("CashBankVouchers.Print", documentId: 301);
            var resPv = await service.ResolveForReportAsync("CashBankVouchers.Print", documentId: 302);

            Assert.Equal(siTpl.Id, resSi.ActiveTemplateId);
            Assert.Equal("SalesInvoice", resSi.DocumentType);
            Assert.Equal(3, resSi.TransactionTypeId);

            Assert.Equal(piTpl.Id, resPi.ActiveTemplateId);
            Assert.Equal("PurchaseInvoice", resPi.DocumentType);
            Assert.Equal(6, resPi.TransactionTypeId);

            Assert.Equal(rvTpl.Id, resRv.ActiveTemplateId);
            Assert.Equal("Receipt", resRv.DocumentSubType);

            Assert.Equal(pvTpl.Id, resPv.ActiveTemplateId);
            Assert.Equal("Payment", resPv.DocumentSubType);
        }

        [Fact]
        public async Task Scope_PrintProfile_EnforcesPermissionsAndWarehouseHidesPrices()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, adminService, _, _) = CreateService(dbName, companyId: 1, branchId: 1);

            context.PrintProfiles.AddRange(
                new PrintProfile { Id = 1, Code = "WAREHOUSE_COPY", NameAr = "نسخة المخزن", NameEn = "Warehouse Copy", HidePricesByDefault = true, HideCostByDefault = true, IsActive = true, SortOrder = 1 },
                new PrintProfile { Id = 2, Code = "MANAGEMENT_COPY", NameAr = "نسخة الإدارة", NameEn = "Management Copy", RequiredPermissionCode = "Sales.SalesInvoice.ViewCost", HidePricesByDefault = false, HideCostByDefault = false, IsActive = true, SortOrder = 2 }
            );
            await context.SaveChangesAsync();

            // Even for admin, WAREHOUSE_COPY hides price & cost columns
            var whResolved = await adminService.ResolveForReportAsync("Documents.Details", printProfileId: 1);
            Assert.True(whResolved.IsAuthorized);
            Assert.False(whResolved.CanViewPrice);
            Assert.False(whResolved.CanViewCost);
            Assert.Contains("سعر الوحدة", whResolved.RestrictedColumnKeys);

            // Restricted user without ViewCost is blocked (403) from MANAGEMENT_COPY
            var restrictedPerms = new HashSet<string> { "Sales.SalesInvoice.View", "Sales.SalesInvoice.ViewPrice" };
            var (_, restrictedService, _, _) = CreateService(dbName, companyId: 1, branchId: 1, hasAllBranches: false, isGlobalAdmin: false, permissions: restrictedPerms);

            var mgmtAttempt = await restrictedService.ResolveForReportAsync("Documents.Details", printProfileId: 2);
            Assert.False(mgmtAttempt.IsAuthorized);
            Assert.Equal(403, mgmtAttempt.HttpStatusCode);

            var visibleProfiles = await restrictedService.GetAuthorizedProfilesAsync();
            Assert.Single(visibleProfiles);
            Assert.Equal("WAREHOUSE_COPY", visibleProfiles[0].Code);
        }

        [Fact]
        public async Task Scope_ColumnsForScope_TailoredPerTransactionTypeAndPermission()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, _, _, _) = CreateService(dbName);
            context.TransactionTypes.Add(new TransactionType
            {
                Id = 17, Code = "WH-ISS", NameAr = "إذن صرف مخزني", NameEn = "Warehouse Issue",
                Module = TransactionModule.Inventory, BaseNature = DocumentBaseNature.IssueVoucher
            });
            await context.SaveChangesAsync();

            // User without Inventory.Documents.ViewCost must NOT see cost columns for WH-ISS
            var noCostPerms = new HashSet<string> { "Inventory.Documents.View" };
            var (_, noCostService, _, _) = CreateService(dbName, hasAllBranches: false, isGlobalAdmin: false, permissions: noCostPerms);
            var colsNoCost = await noCostService.GetColumnsForScopeAsync("Documents.Details", transactionTypeId: 17);
            Assert.Contains(colsNoCost, c => c.Key == "الكمية");
            Assert.Contains(colsNoCost, c => c.Key == "المستودع");
            Assert.DoesNotContain(colsNoCost, c => c.Key == "تكلفة الوحدة" || c.Key == "إجمالي القيمة");

            // User WITH Inventory.Documents.ViewCost sees cost columns for WH-ISS
            var withCostPerms = new HashSet<string> { "Inventory.Documents.View", "Inventory.Documents.ViewCost" };
            var (_, withCostService, _, _) = CreateService(dbName, hasAllBranches: false, isGlobalAdmin: false, permissions: withCostPerms);
            var colsWithCost = await withCostService.GetColumnsForScopeAsync("Documents.Details", transactionTypeId: 17);
            Assert.Contains(colsWithCost, c => c.Key == "تكلفة الوحدة");
        }

        [Fact]
        public async Task Approval_RequiresValidRowVersionAndLogsAuditApprove()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, service, auditMock, _) = CreateService(dbName);

            var created = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.TrialBalance",
                ReportType = "TrialBalance",
                NameAr = "قالب ميزان المراجعة",
                IsDefault = true
            });
            Assert.True(created.Success);

            // Missing RowVersion rejected
            var badApprove = await service.ApproveAsync(created.Id, null);
            Assert.False(badApprove.Success);

            // Valid RowVersion succeeds & logs AuditAction.Approve
            var okApprove = await service.ApproveAsync(created.Id, created.RowVersionBase64);
            Assert.True(okApprove.Success);

            var fetched = await service.GetByIdAsync(created.Id);
            Assert.True(fetched!.IsApproved);
            Assert.NotNull(fetched.ApprovedAt);

            auditMock.Verify(a => a.LogAsync(It.Is<AuditLogEntry>(e => e.Action == AuditAction.Approve && e.Success)), Times.Once);
        }

        [Fact]
        public async Task DefaultScopeKey_PreventsDuplicateActiveDefaultsAtSameScope()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, service, _, _) = CreateService(dbName);

            var t1 = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.StockBalances",
                ReportType = "StockBalances",
                NameAr = "أرصدة المخازن 1",
                IsDefault = true
            });
            var t2 = await service.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.StockBalances",
                ReportType = "StockBalances",
                NameAr = "أرصدة المخازن 2",
                IsDefault = true
            });

            Assert.True(t1.Success && t2.Success);

            var row1 = await context.PrintTemplates.AsNoTracking().FirstAsync(x => x.Id == t1.Id);
            var row2 = await context.PrintTemplates.AsNoTracking().FirstAsync(x => x.Id == t2.Id);

            Assert.False(row1.IsDefault);
            Assert.Null(row1.DefaultScopeKey);
            Assert.True(row2.IsDefault);
            Assert.NotNull(row2.DefaultScopeKey);
        }
    }
}