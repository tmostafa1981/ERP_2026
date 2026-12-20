using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;
using ERP.Application.Helpers;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using ERP.Infrastructure.Services.Printing;
using ERP.Web.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace ERP.Tests.Unit
{
    public class PrintTemplateAdvancedEngineTests
    {
        private static (
            ErpDbContext context,
            PrintTemplateService templateService,
            PrintTemplateRenderService renderService,
            Mock<ICurrentUserContext> currentUserMock)
            CreateServices(
                string dbName,
                int companyId = 1,
                int branchId = 1,
                bool hasAllBranches = true,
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
            currentUserMock.Setup(c => c.Username).Returns("tester");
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
                    .Returns((string code) => code
                        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .Any(p => permissions.Contains(p)));
            }
            else
            {
                currentUserMock.Setup(c => c.HasPermission(It.IsAny<string>())).Returns(true);
            }

            var auditMock = new Mock<IAuditService>();
            var templateService = new PrintTemplateService(context, currentUserMock.Object, auditMock.Object);
            var renderService = new PrintTemplateRenderService(templateService, currentUserMock.Object);

            return (context, templateService, renderService, currentUserMock);
        }

        // ═══════════ SAFE FORMULA EVALUATOR TESTS ═══════════

        [Fact]
        public void SafeFormulaEvaluator_ComputesArithmeticRoundingPercentAndConditions()
        {
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["الكمية"] = "4",
                ["سعر الوحدة"] = "1,250.50",
                ["الخصم"] = "102.00"
            };

            var net = SafeFormulaEvaluator.Evaluate("ROUND(([الكمية] * [سعر الوحدة]) - [الخصم], 2)", row);
            Assert.Equal(4900.00m, net.AsDecimal());

            var pct = SafeFormulaEvaluator.Evaluate("ROUND(PERCENT([الخصم], [الكمية] * [سعر الوحدة]), 2)", row);
            Assert.Equal(2.04m, pct.AsDecimal());

            var badge = SafeFormulaEvaluator.Evaluate("IF([الكمية] >= 4 AND [الخصم] > 0, 'خصم كمية', 'عادي')", row);
            Assert.Equal("خصم كمية", badge.AsString());

            // Divide-by-zero protection
            var divZero = SafeFormulaEvaluator.Evaluate("[الكمية] / 0", row);
            Assert.Equal(0m, divZero.AsDecimal());
        }

        [Fact]
        public void SafeFormulaEvaluator_SupportsArabicIndicNumeralsAndTafqeet()
        {
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["المبلغ"] = "١٢٥٠.٥٠"
            };

            var arWords = SafeFormulaEvaluator.Evaluate("TAFQEET([المبلغ], 'EGP')", row);
            Assert.Contains("ألف", arWords.AsString());
            Assert.Contains("قرش", arWords.AsString());

            var enWords = SafeFormulaEvaluator.Evaluate("TAFQEET_EN([المبلغ], 'USD')", row);
            Assert.Contains("One Thousand Two Hundred Fifty US Dollars", enWords.AsString());
            Assert.Contains("Fifty Cents", enWords.AsString());
        }

        [Fact]
        public void SafeFormulaEvaluator_SupportsTableColumnAggregates()
        {
            var row = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            var tableCols = new Dictionary<string, List<decimal>>(StringComparer.OrdinalIgnoreCase)
            {
                ["الإجمالي"] = new() { 100m, 250m, 150m }
            };

            Assert.Equal(500m, SafeFormulaEvaluator.Evaluate("SUM([الإجمالي])", row, tableCols).AsDecimal());
            Assert.Equal(100m, SafeFormulaEvaluator.Evaluate("MIN([الإجمالي])", row, tableCols).AsDecimal());
            Assert.Equal(250m, SafeFormulaEvaluator.Evaluate("MAX([الإجمالي])", row, tableCols).AsDecimal());
            Assert.Equal(3m, SafeFormulaEvaluator.Evaluate("COUNT([الإجمالي])", row, tableCols).AsDecimal());
        }

        [Theory]
        [InlineData("")]
        [InlineData("[الكمية")] // unclosed bracket
        [InlineData("UNKNOWN_FN(10)")]
        [InlineData("10 + * 5")]
        public void SafeFormulaEvaluator_RejectsInvalidSyntax(string badFormula)
        {
            var (ok, _) = SafeFormulaEvaluator.ValidateSyntax(badFormula);
            Assert.False(ok);
        }

        // ═══════════ BARCODE, QR & SANITIZER TESTS ═══════════

        [Fact]
        public void BarcodeAndQrHelper_GeneratesPngDataUriAndCode128Html()
        {
            var qr = PrintBarcodeQrHelper.GenerateQrCodeDataUri("INV-2026-001|1500.00|EGP");
            Assert.StartsWith("data:image/png;base64,", qr, StringComparison.Ordinal);

            var barcodeHtml = PrintBarcodeQrHelper.GenerateCode128Html("SI-10045");
            Assert.Contains("erp-barcode", barcodeHtml);
            Assert.Contains("SI-10045", barcodeHtml);
            Assert.DoesNotContain("<script", barcodeHtml, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("<script>alert(1)</script>")]
        [InlineData("<img src='/images/logo.png' onerror='alert(1)' />")]
        [InlineData("<iframe src='https://evil.com'></iframe>")]
        [InlineData("<svg onload='alert(1)'></svg>")]
        [InlineData("<a href='javascript:alert(1)'>x</a>")]
        public void PrintHtmlSanitizer_RejectsXssPayloadsInCustomHtml(string xss)
        {
            var (ok, _) = PrintHtmlSanitizer.ValidateRawCustomHtml(xss);
            Assert.False(ok);
        }

        [Theory]
        [InlineData("@import url('https://evil.com/x.css');")]
        [InlineData(".a { width: expression(alert(1)); }")]
        [InlineData(".a { background: url(javascript:alert(1)); }")]
        [InlineData("</style><script>alert(1)</script>")]
        public void PrintHtmlSanitizer_RejectsUnsafeCss(string badCss)
        {
            var (ok, _) = PrintHtmlSanitizer.ValidateRawCustomCss(badCss);
            Assert.False(ok);
        }

        [Fact]
        public void PrintHtmlSanitizer_ScopesCssInsidePrintRoot()
        {
            var scoped = PrintHtmlSanitizer.ScopeCustomCss("body { color: #000; } .inv-table th { background: #eee; }");
            Assert.Contains(".erp-custom-print-root { color: #000; }", scoped);
            Assert.Contains(".erp-custom-print-root .inv-table th { background: #eee; }", scoped);
        }

        // ═══════════ SAFE LIQUID ENGINE TESTS ═══════════

        [Fact]
        public void SafeLiquidEngine_RendersLoopsFiltersEscapingAndQr()
        {
            var model = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["doc"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["docNumber"] = "SI-2026-99",
                    ["notes"] = "<script>xss</script> تسليم"
                },
                ["lines"] = new List<object?>
                {
                    new Dictionary<string, object?> { ["name"] = "صنف 1", ["total"] = 1000m },
                    new Dictionary<string, object?> { ["name"] = "صنف 2", ["total"] = 250.5m }
                }
            };

            string tpl = @"
                <div>{{doc.docNumber}} | {{doc.notes}}</div>
                <div>{{lines | sum: 'total' | tafqeet: 'EGP'}}</div>
                <div>{{doc.docNumber | qrcode: 72}}</div>
                <div>{{doc.docNumber | barcode: 30}}</div>
                <ul>{% for line in lines %}<li>{{forloop.index}}-{{line.name}}:{{line.total | money: 'EGP'}}</li>{% endfor %}</ul>";

            var (html, warnings) = SafeLiquidTemplateEngine.Render(tpl, model, "EGP");
            Assert.Empty(warnings);
            Assert.Contains("&lt;script&gt;xss&lt;/script&gt;", html);
            Assert.Contains("ألف", html);
            Assert.Contains("data:image/png;base64,", html);
            Assert.Contains("erp-barcode", html);
            Assert.Contains("1-صنف 1:1,000.00 EGP", html);
        }

        // ═══════════ RENDER SERVICE SECURITY & INTEGRATION TESTS ═══════════

        [Fact]
        public async Task RenderService_BlocksCalculatedFormulaReferencingRestrictedCost_WhenUserLacksViewCost()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View",
                "Sales.SalesInvoice.ViewPrice"
                // Explicitly NO Sales.SalesInvoice.ViewCost
            };

            var (context, tplSvc, renderSvc, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: false, permissions: perms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "B1", NameAr = "فرع 1", CompanyId = 1 });
            context.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameEn = "Sales Invoice", NameAr = "فاتورة مبيعات", Module = TransactionModule.Sales, IsActive = true });
            context.DocumentHeaders.Add(new DocumentHeader { Id = 10, DocumentNumber = "SI-10", BranchId = 1, TransactionTypeId = 1, DocumentDate = DateTime.Today });
            await context.SaveChangesAsync();

            var draft = new PrintTemplateConfigDto
            {
                TemplateMode = "visual",
                Columns = new List<PrintColumnConfigDto>
                {
                    new() { Key = "اسم الصنف", Label = "اسم الصنف", Visible = true },
                    new() { Key = "سعر الوحدة", Label = "سعر الوحدة", Visible = true },
                    new() { Key = "التكلفة", Label = "التكلفة", Visible = true },
                    new()
                    {
                        Key = "calc_margin",
                        Label = "هامش الربح",
                        IsCalculated = true,
                        Formula = "[سعر الوحدة] - [التكلفة]",
                        Format = "currency",
                        Visible = true
                    }
                }
            };

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DocumentId = 10,
                DraftConfig = draft,
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "اسم الصنف", "سعر الوحدة", "التكلفة" },
                    Rows = new() { new() { "ماكينة", "500", "300" } }
                }
            });

            Assert.True(resp.Success);
            Assert.DoesNotContain("التكلفة", resp.EvaluatedHeaders);
            Assert.DoesNotContain("هامش الربح", resp.EvaluatedHeaders);
            Assert.Contains("سعر الوحدة", resp.EvaluatedHeaders);
        }

        [Fact]
        public async Task RenderService_IgnoresDraftConfigWhenUserLacksDesignPermission()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View"
                // NO Edit permission
            };

            var (_, _, renderSvc, _) = CreateServices(dbName, permissions: perms);

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                DraftConfig = new PrintTemplateConfigDto
                {
                    TemplateMode = "custom_html",
                    CustomHtml = "<div class='forged'>FORGED DRAFT</div>"
                },
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "البيان" },
                    Rows = new() { new() { "رصيد" } }
                }
            });

            Assert.True(resp.Success);
            Assert.Equal("visual", resp.TemplateMode);
            Assert.Null(resp.RenderedHtml);
        }

        [Fact]
        public async Task RenderService_ConvertVisualToCustomHtml_RendersCleanly()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, renderSvc, _) = CreateServices(dbName);

            var visualCfg = new PrintTemplateConfigDto
            {
                ShowHeader = true,
                ShowPartySection = true,
                ShowQrCode = true,
                ShowTafqeet = true,
                FooterText = "شكراً لتعاملكم"
            };

            var (html, css) = renderSvc.ConvertVisualToCustomHtml(visualCfg, "Documents.Details");
            Assert.Contains("{{company.name}}", html);
            Assert.Contains("{% for line in lines %}", html);
            Assert.Contains("qrcode", html);

            var save = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب حر اختباري",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    TemplateMode = "custom_html",
                    CustomHtml = html,
                    CustomCss = css,
                    ShowQrCode = true,
                    ShowTafqeet = true
                }
            });
            Assert.True(save.Success);

            var rendered = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                TemplateId = save.Id,
                Data = new PrintRuntimeDataDto
                {
                    Title = "كشف حساب",
                    DocInfo = new PrintDocInfoDto { DocNumber = "AS-101", DocDate = "2026-12-17", Currency = "EGP" },
                    Headers = new() { "البيان", "الرصيد" },
                    Rows = new() { new() { "رصيد افتتاحي", "1500.00" } }
                }
            });

            Assert.True(rendered.Success);
            Assert.Equal("custom_html", rendered.TemplateMode);
            Assert.Contains("كشف حساب", rendered.RenderedHtml);
            Assert.Contains("ألف", rendered.RenderedHtml);
            Assert.Contains("data:image/png;base64,", rendered.RenderedHtml);
        }

        [Fact]
        public async Task SaveAsync_RejectsCustomHtmlXssAndUnsafeFormulaSyntax()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var xssSave = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب غير آمن",
                Config = new PrintTemplateConfigDto
                {
                    TemplateMode = "custom_html",
                    CustomHtml = "<div>Hi</div><script>alert(1)</script>"
                }
            });
            Assert.False(xssSave.Success);

            var badFormulaSave = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "معادلة تالفة",
                Config = new PrintTemplateConfigDto
                {
                    Columns = new()
                    {
                        new() { Key = "c1", Label = "خطأ", IsCalculated = true, Formula = "BADFUNC([a])" }
                    }
                }
            });
            Assert.False(badFormulaSave.Success);
        }

        [Fact]
        public async Task RenderService_RejectsCrossBranchDocument_With403()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "Sales.SalesInvoice.View",
                "Sales.SalesInvoice.ViewPrice"
            };

            // Seed Branch 2 document using admin context so DbContext does not clamp BranchId to user's branch
            var (adminCtx, _, _, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: true);
            adminCtx.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            adminCtx.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "B1", NameAr = "فرع 1", CompanyId = 1 });
            adminCtx.Branches.Add(new Branch { Id = 2, Code = "B2", Name = "B2", NameAr = "فرع 2", CompanyId = 1 });
            adminCtx.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameEn = "Sales Invoice", NameAr = "فاتورة مبيعات", Module = TransactionModule.Sales, IsActive = true });
            adminCtx.DocumentHeaders.Add(new DocumentHeader { Id = 20, DocumentNumber = "SI-B2-20", BranchId = 2, TransactionTypeId = 1, DocumentDate = DateTime.Today });
            await adminCtx.SaveChangesAsync();

            var (_, _, renderSvc, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: false, permissions: perms);

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DocumentId = 20,
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "اسم الصنف" },
                    Rows = new() { new() { "صنف" } }
                }
            });

            Assert.False(resp.Success);
            Assert.Equal(403, resp.HttpStatusCode);
        }

        [Fact]
        public async Task RenderService_BlocksPriceInCustomHtmlLiquid_WhenUserLacksViewPrice()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View"
                // Explicitly NO Sales.SalesInvoice.ViewPrice
            };

            var (context, _, renderSvc, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: false, permissions: perms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "B1", NameAr = "فرع 1", CompanyId = 1 });
            context.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameEn = "Sales Invoice", NameAr = "فاتورة مبيعات", Module = TransactionModule.Sales, IsActive = true });
            context.DocumentHeaders.Add(new DocumentHeader { Id = 30, DocumentNumber = "SI-30", BranchId = 1, TransactionTypeId = 1, DocumentDate = DateTime.Today });
            await context.SaveChangesAsync();

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DocumentId = 30,
                DraftConfig = new PrintTemplateConfigDto
                {
                    TemplateMode = "custom_html",
                    CustomHtml = "<div>{% for line in lines %}<span>{{line[\"اسم الصنف\"]}}</span>|<span>{{line[\"سعر الوحدة\"]}}</span>{% endfor %}</div>"
                },
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "اسم الصنف", "سعر الوحدة" },
                    Rows = new() { new() { "ماكينة صناعية", "98765.00" } }
                }
            });

            Assert.True(resp.Success);
            Assert.Contains("ماكينة صناعية", resp.RenderedHtml);
            Assert.DoesNotContain("98765.00", resp.RenderedHtml);
        }

        // ═══════════ DECIMAL PLACES CONTROL TESTS ═══════════

        [Fact]
        public async Task RenderService_AppliesTemplateAndPerColumnDecimalPlaces_WithoutCorruptingDatesOrCodes()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, _, renderSvc, _) = CreateServices(dbName);

            var draft = new PrintTemplateConfigDto
            {
                TemplateMode = "visual",
                DecimalPlaces = 3,
                Columns = new List<PrintColumnConfigDto>
                {
                    new() { Key = "#", Label = "#", Visible = true },
                    new() { Key = "التاريخ", Label = "التاريخ", Visible = true },
                    new() { Key = "كود الصنف", Label = "كود الصنف", Visible = true },
                    new() { Key = "الكمية", Label = "الكمية", Visible = true, DecimalPlaces = 0 },
                    new() { Key = "سعر الوحدة", Label = "سعر الوحدة", Visible = true },
                    new()
                    {
                        Key = "calc_total",
                        Label = "الإجمالي المحسوب",
                        IsCalculated = true,
                        Formula = "[الكمية] * [سعر الوحدة]",
                        Format = "number",
                        Aggregate = "sum",
                        Visible = true
                    }
                }
            };

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                DraftConfig = draft,
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "#", "التاريخ", "كود الصنف", "الكمية", "سعر الوحدة" },
                    Rows = new()
                    {
                        new() { "1", "2026-01-05", "ITM-1001", "2.00", "150.5" },
                        new() { "2", "2026-01-12", "SI-00245", "3.00", "10.25" }
                    }
                }
            });

            Assert.True(resp.Success);
            // Non-monetary columns untouched
            Assert.Equal("1", resp.EvaluatedRows[0][0]);
            Assert.Equal("2026-01-05", resp.EvaluatedRows[0][1]);
            Assert.Equal("ITM-1001", resp.EvaluatedRows[0][2]);
            Assert.Equal("SI-00245", resp.EvaluatedRows[1][2]);

            // Per-column DecimalPlaces = 0
            Assert.Equal("2", resp.EvaluatedRows[0][3]);
            Assert.Equal("3", resp.EvaluatedRows[1][3]);

            // Template DecimalPlaces = 3 for price & calculated total & footer sum
            Assert.Equal("150.500", resp.EvaluatedRows[0][4]);
            Assert.Equal("301.000", resp.EvaluatedRows[0][5]);
            Assert.Equal("331.750", resp.EvaluatedFooterCells[5]);
        }

        [Fact]
        public void SafeLiquidEngine_MoneyAndNumberFilters_HonorDefaultDecimalPlaces()
        {
            var model = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["val"] = 1250.5m
            };

            var (outHtml, warnings) = SafeLiquidTemplateEngine.Render(
                "{{ val | money: 'EGP' }} | {{ val | number }} | {{ val | number: 0 }}",
                model,
                defaultCurrency: "EGP",
                defaultDecimalPlaces: 3);

            Assert.Empty(warnings);
            Assert.Contains("1,250.500 EGP", outHtml);
            Assert.Contains("| 1,250.500 |", outHtml);
            Assert.Contains("| 1,251", outHtml);
        }

        [Fact]
        public async Task SaveAsync_RejectsInvalidDecimalPlacesRange()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var badTpl = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "قالب علامات عشرية خطأ",
                Config = new PrintTemplateConfigDto { DecimalPlaces = 7 }
            });
            Assert.False(badTpl.Success);

            var badCol = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "عمود علامات عشرية خطأ",
                Config = new PrintTemplateConfigDto
                {
                    Columns = new() { new() { Key = "المدين", Label = "المدين", DecimalPlaces = -1 } }
                }
            });
            Assert.False(badCol.Success);
        }

        // ═══════════ DIRECT SILENT PRINT & PRINTER ROUTING TESTS ═══════════

        [Fact]
        public async Task SaveAsync_PersistsDirectSilentPrintAndPrinterRoutingSettings()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var saved = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب طباعة كاشير صامتة",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    PaperSize = "Thermal80",
                    DirectSilentPrint = true,
                    PrinterRole = "Thermal80",
                    PreferredPrinterName = "EPSON TM-T20III Receipt",
                    DefaultCopies = 2,
                    OpenCashDrawer = true
                }
            });
            Assert.True(saved.Success);

            var loaded = await tplSvc.GetByIdAsync(saved.Id);
            Assert.NotNull(loaded);
            Assert.True(loaded!.Config.DirectSilentPrint);
            Assert.Equal("Thermal80", loaded.Config.PrinterRole);
            Assert.Equal("EPSON TM-T20III Receipt", loaded.Config.PreferredPrinterName);
            Assert.Equal(2, loaded.Config.DefaultCopies);
            Assert.True(loaded.Config.OpenCashDrawer);
        }

        [Fact]
        public async Task SaveAsync_RejectsInvalidPrinterRoleAndCopiesRange()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var badRole = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "دور غير صالح",
                Config = new PrintTemplateConfigDto { PrinterRole = "INVALID_ROLE" }
            });
            Assert.False(badRole.Success);

            var badCopies = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "نسخ مفرطة",
                Config = new PrintTemplateConfigDto { DefaultCopies = 99 }
            });
            Assert.False(badCopies.Success);

            var badPrinter = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Reports.AccountStatement",
                NameAr = "اسم طابعة خطأ",
                Config = new PrintTemplateConfigDto { PreferredPrinterName = "<script>alert(1)</script>" }
            });
            Assert.False(badPrinter.Success);
        }

        [Fact]
        public void DownloadPrintAgent_InjectsCurrentCloudOriginIntoZip()
        {
            var tempRoot = Path.Combine(Path.GetTempPath(), "erp_print_agent_test_" + Guid.NewGuid().ToString("N"));
            var downloadsDir = Path.Combine(tempRoot, "downloads");
            Directory.CreateDirectory(downloadsDir);

            try
            {
                var zipPath = Path.Combine(downloadsDir, "ERP.PrintAgent.zip");
                using (var fs = File.Create(zipPath))
                using (var arch = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    var readme = arch.CreateEntry("README_AR.txt");
                    using var sw = new StreamWriter(readme.Open());
                    sw.Write("test");
                }

                var tplSvcMock = new Mock<IPrintTemplateService>();
                var renderSvcMock = new Mock<IPrintTemplateRenderService>();
                var envMock = new Mock<IWebHostEnvironment>();
                envMock.Setup(e => e.WebRootPath).Returns(tempRoot);

                var controller = new PrintTemplatesController(tplSvcMock.Object, renderSvcMock.Object, envMock.Object);
                var httpContext = new DefaultHttpContext();
                httpContext.Request.Scheme = "https";
                httpContext.Request.Host = new HostString("tamermostafa-001-site1.ftempurl.com");
                controller.ControllerContext = new ControllerContext { HttpContext = httpContext };

                var result = controller.DownloadPrintAgent();
                var fileResult = Assert.IsType<FileContentResult>(result);
                Assert.Equal("application/zip", fileResult.ContentType);

                using var outMs = new MemoryStream(fileResult.FileContents);
                using var outArchive = new ZipArchive(outMs, ZipArchiveMode.Read);
                var originsEntry = outArchive.GetEntry("default-origins.json");
                Assert.NotNull(originsEntry);

                using var reader = new StreamReader(originsEntry!.Open());
                var origins = JsonSerializer.Deserialize<List<string>>(reader.ReadToEnd());
                Assert.NotNull(origins);
                Assert.Contains("https://tamermostafa-001-site1.ftempurl.com", origins!);
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                    Directory.Delete(tempRoot, recursive: true);
            }
        }

        // ═══════════ DELIVERY COLUMN VISIBILITY & BOTTOM TOTALS / TAX CONTROLS ═══════════

        [Fact]
        public async Task GetColumnsForScope_SalesDeliveryNote_UsesActualDocumentHeaderKeys_WithFinancialColsHiddenByDefault()
        {
            var dbName = Guid.NewGuid().ToString();
            var (context, _, _, _) = CreateServices(dbName);
            context.TransactionTypes.Add(new TransactionType
            {
                Id = 12,
                Code = "DLV",
                NameAr = "إذن تسليم مبيعات",
                NameEn = "Sales Delivery Note",
                Module = TransactionModule.Sales,
                BaseNature = DocumentBaseNature.IssueVoucher,
                IsActive = true
            });
            await context.SaveChangesAsync();

            var fullPerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Sales.SalesInvoice.View",
                "Sales.SalesInvoice.ViewPrice"
            };
            var (_, tplSvc, _, _) = CreateServices(dbName, permissions: fullPerms);

            var cols = await tplSvc.GetColumnsForScopeAsync("Documents.Details", transactionTypeId: 12);

            Assert.Contains(cols, c => c.Key == "الكمية" && c.Visible);
            Assert.Contains(cols, c => c.Key == "المستودع" && c.Visible);
            var priceCol = Assert.Single(cols, c => c.Key == "سعر الوحدة");
            var totalCol = Assert.Single(cols, c => c.Key == "الإجمالي الصافي");
            var discountCol = Assert.Single(cols, c => c.Key == "الخصم");
            var taxCol = Assert.Single(cols, c => c.Key == "قيمة الضريبة");
            Assert.False(priceCol.Visible);
            Assert.False(totalCol.Visible);
            Assert.False(discountCol.Visible);
            Assert.False(taxCol.Visible);
            Assert.DoesNotContain(cols, c => c.Key == "تكلفة الوحدة" || c.Key == "إجمالي القيمة");
        }

        [Fact]
        public async Task RenderService_HidesPriceAndTotalColumns_UsingLegacyAliasesAndOmitsUnlistedColumns()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, _, renderSvc, _) = CreateServices(dbName);

            // Simulates an older Delivery template saved with legacy inventory aliases ("تكلفة الوحدة", "إجمالي القيمة")
            // hidden and without "الخصم" / "قيمة الضريبة" / "محول" / "متبقي" listed at all.
            var draft = new PrintTemplateConfigDto
            {
                TemplateMode = "visual",
                Columns = new List<PrintColumnConfigDto>
                {
                    new() { Key = "#", Label = "#", Visible = true },
                    new() { Key = "كود الصنف", Label = "كود الصنف", Visible = true },
                    new() { Key = "اسم الصنف", Label = "اسم الصنف", Visible = true },
                    new() { Key = "الوحدة", Label = "الوحدة", Visible = true },
                    new() { Key = "الكمية", Label = "الكمية", Visible = true },
                    new() { Key = "المستودع", Label = "المستودع", Visible = true },
                    new() { Key = "تكلفة الوحدة", Label = "تكلفة الوحدة", Visible = false },
                    new() { Key = "إجمالي القيمة", Label = "إجمالي القيمة", Visible = false },
                    new() { Key = "مركز التكلفة", Label = "مركز التكلفة", Visible = false }
                }
            };

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DraftConfig = draft,
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "#", "كود الصنف", "اسم الصنف", "التتبع", "الوحدة", "الكمية", "محول", "متبقي", "سعر الوحدة", "الخصم", "ض.ق.م (%)", "قيمة الضريبة", "الإجمالي الصافي", "المستودع", "مركز التكلفة" },
                    Rows = new() { new() { "1", "ITM-1", "صنف تسليم", "عادي", "قطعة", "5", "0", "5", "250.00", "10.00", "14%", "173.60", "1413.60", "المخزن الرئيسي", "مبيعات" } }
                }
            });

            Assert.True(resp.Success);
            Assert.Equal(new[] { "#", "كود الصنف", "اسم الصنف", "الوحدة", "الكمية", "المستودع" }, resp.EvaluatedHeaders);
            Assert.DoesNotContain("سعر الوحدة", resp.EvaluatedHeaders);
            Assert.DoesNotContain("الإجمالي الصافي", resp.EvaluatedHeaders);
            Assert.DoesNotContain("الخصم", resp.EvaluatedHeaders);
            Assert.DoesNotContain("قيمة الضريبة", resp.EvaluatedHeaders);
            Assert.DoesNotContain("250.00", resp.EvaluatedRows[0]);
            Assert.DoesNotContain("1413.60", resp.EvaluatedRows[0]);
        }

        [Fact]
        public async Task SaveAsync_PersistsAndSanitizesSummaryTotalsAndTaxSettings()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var validSave = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب تسليم بدون إجماليات وضريبة",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    ShowSummary = true,
                    SummaryPlacement = "right",
                    SummaryLayout = "inline",
                    SummaryWidthPercent = 70,
                    ShowSummarySubtotal = true,
                    ShowSummaryDiscount = false,
                    ShowSummaryAdditions = false,
                    ShowSummaryTax = false,
                    ShowSummaryNetTotal = true,
                    ShowSummaryCurrency = false,
                    ShowTableFooterTotals = false
                }
            });
            Assert.True(validSave.Success);

            var loaded = await tplSvc.GetByIdAsync(validSave.Id);
            Assert.NotNull(loaded);
            Assert.True(loaded!.Config.ShowSummary);
            Assert.Equal("right", loaded.Config.SummaryPlacement);
            Assert.Equal("inline", loaded.Config.SummaryLayout);
            Assert.Equal(70, loaded.Config.SummaryWidthPercent);
            Assert.True(loaded.Config.ShowSummarySubtotal);
            Assert.False(loaded.Config.ShowSummaryDiscount);
            Assert.False(loaded.Config.ShowSummaryAdditions);
            Assert.False(loaded.Config.ShowSummaryTax);
            Assert.True(loaded.Config.ShowSummaryNetTotal);
            Assert.False(loaded.Config.ShowSummaryCurrency);
            Assert.False(loaded.Config.ShowTableFooterTotals);

            var badPlacement = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "موقع غير صالح",
                Config = new PrintTemplateConfigDto { SummaryPlacement = "top-left;alert(1)" }
            });
            Assert.False(badPlacement.Success);

            var badLayout = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "تنسيق غير صالح",
                Config = new PrintTemplateConfigDto { SummaryLayout = "floating" }
            });
            Assert.False(badLayout.Success);

            var badWidth = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "عرض غير صالح",
                Config = new PrintTemplateConfigDto { SummaryWidthPercent = 120 }
            });
            Assert.False(badWidth.Success);
        }

        [Fact]
        public async Task RenderService_SuppressesTableFooterTotals_WhenShowTableFooterTotalsIsFalse()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, _, renderSvc, _) = CreateServices(dbName);

            var draft = new PrintTemplateConfigDto
            {
                TemplateMode = "visual",
                ShowTableFooterTotals = false,
                Columns = new List<PrintColumnConfigDto>
                {
                    new() { Key = "اسم الصنف", Label = "اسم الصنف", Visible = true },
                    new() { Key = "الكمية", Label = "الكمية", Visible = true, Aggregate = "sum" }
                }
            };

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DraftConfig = draft,
                Data = new PrintRuntimeDataDto
                {
                    Headers = new() { "اسم الصنف", "الكمية" },
                    Rows = new() { new() { "صنف 1", "5" }, new() { "صنف 2", "7" } }
                }
            });

            Assert.True(resp.Success);
            Assert.Empty(resp.EvaluatedFooterCells);
        }

        // ═══════════ HEADER ADDITIONAL FIELDS (SALESMAN / DRIVER / VEHICLE / ACCOUNTANT NOTES / COMMISSION) ═══════════

        [Fact]
        public async Task SaveAsync_PersistsAndSanitizesHeaderDocFieldsLayoutAndPlacement()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var validSave = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب مع بيانات المندوب والسائق والعمولة",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    ShowHeaderSalesman = true,
                    ShowHeaderDriverName = true,
                    ShowHeaderDriverPhone = true,
                    ShowHeaderVehicleName = true,
                    ShowHeaderVehiclePlate = true,
                    ShowHeaderAccountantNotes = true,
                    ShowHeaderCommissionAccount = true,
                    ShowHeaderCommissionAmount = true,
                    HeaderDocInfoPlacement = "below-center",
                    HeaderDocInfoLayout = "3",
                    HeaderDocInfoAlign = "right",
                    HeaderDocInfoShowBorder = true,
                    HeaderDocFields = new List<PrintHeaderFieldConfigDto>
                    {
                        new() { Key = "salesman", Label = "المندوب", Visible = true, Span = "1", Align = "right" },
                        new() { Key = "driverName", Label = "السائق", Visible = true, Span = "2", Align = "center" },
                        new() { Key = "accountantNotes", Label = "ملاحظات المحاسب", Visible = true, Span = "full", Align = "left" }
                    }
                }
            });
            Assert.True(validSave.Success);

            var loaded = await tplSvc.GetByIdAsync(validSave.Id);
            Assert.NotNull(loaded);
            Assert.True(loaded!.Config.ShowHeaderSalesman);
            Assert.True(loaded.Config.ShowHeaderDriverName);
            Assert.True(loaded.Config.ShowHeaderDriverPhone);
            Assert.True(loaded.Config.ShowHeaderVehicleName);
            Assert.True(loaded.Config.ShowHeaderVehiclePlate);
            Assert.True(loaded.Config.ShowHeaderAccountantNotes);
            Assert.True(loaded.Config.ShowHeaderCommissionAccount);
            Assert.True(loaded.Config.ShowHeaderCommissionAmount);
            Assert.Equal("below-center", loaded.Config.HeaderDocInfoPlacement);
            Assert.Equal("3", loaded.Config.HeaderDocInfoLayout);
            Assert.Equal("right", loaded.Config.HeaderDocInfoAlign);
            Assert.True(loaded.Config.HeaderDocInfoShowBorder);
            Assert.Equal(3, loaded.Config.HeaderDocFields.Count);
            Assert.Equal("full", loaded.Config.HeaderDocFields[2].Span);
            Assert.Equal("left", loaded.Config.HeaderDocFields[2].Align);

            var badPlacement = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "موقع هيدر خطأ",
                Config = new PrintTemplateConfigDto { HeaderDocInfoPlacement = "floating;alert(1)" }
            });
            Assert.False(badPlacement.Success);

            var badLayout = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "توزيع هيدر خطأ",
                Config = new PrintTemplateConfigDto { HeaderDocInfoLayout = "99" }
            });
            Assert.False(badLayout.Success);

            var badFieldAlign = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "محاذاة حقل خطأ",
                Config = new PrintTemplateConfigDto
                {
                    HeaderDocFields = new List<PrintHeaderFieldConfigDto>
                    {
                        new() { Key = "salesman", Align = "justify" }
                    }
                }
            });
            Assert.False(badFieldAlign.Success);
        }

        [Fact]
        public async Task RenderService_BindsNewHeaderAdditionalFieldsInLiquid_AndBlocksCommissionWithoutViewPrice()
        {
            var dbName = Guid.NewGuid().ToString();
            var noPricePerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View"
                // Explicitly NO Sales.SalesInvoice.ViewPrice
            };

            var (context, _, renderSvc, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: false, permissions: noPricePerms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "B1", NameAr = "فرع 1", CompanyId = 1 });
            context.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameEn = "Sales Invoice", NameAr = "فاتورة مبيعات", Module = TransactionModule.Sales, IsActive = true });
            context.DocumentHeaders.Add(new DocumentHeader { Id = 40, DocumentNumber = "SI-40", BranchId = 1, TransactionTypeId = 1, DocumentDate = DateTime.Today });
            await context.SaveChangesAsync();

            var resp = await renderSvc.RenderAsync(new RenderPrintRequestDto
            {
                ReportKey = "Documents.Details",
                DocumentId = 40,
                DraftConfig = new PrintTemplateConfigDto
                {
                    TemplateMode = "custom_html",
                    CustomHtml = "<div>{{doc.salesman}}|{{doc.driverName}}|{{doc.driverPhone}}|{{doc.vehicleName}}|{{doc.vehiclePlateNumber}}|{{doc.accountantNotes}}|{{doc.commissionAccount}}|{{doc.commissionAmount}}</div>"
                },
                Data = new PrintRuntimeDataDto
                {
                    DocInfo = new PrintDocInfoDto
                    {
                        DocNumber = "SI-40",
                        Salesman = "كريم عبد الله",
                        DriverName = "محمود السيد",
                        DriverPhone = "01223345566",
                        VehicleName = "نقل جامبو",
                        VehiclePlateNumber = "ق ص ب 4821",
                        AccountantNotes = "ملاحظة محاسبية هامة",
                        CommissionAccount = "21501 - دائنون العمولات",
                        CommissionAmount = "1,250.00 EGP"
                    },
                    Headers = new() { "اسم الصنف" },
                    Rows = new() { new() { "صنف تجريبي" } }
                }
            });

            Assert.True(resp.Success);
            Assert.Contains("كريم عبد الله", resp.RenderedHtml);
            Assert.Contains("محمود السيد", resp.RenderedHtml);
            Assert.Contains("01223345566", resp.RenderedHtml);
            Assert.Contains("نقل جامبو", resp.RenderedHtml);
            Assert.Contains("ق ص ب 4821", resp.RenderedHtml);
            Assert.Contains("ملاحظة محاسبية هامة", resp.RenderedHtml);
            Assert.DoesNotContain("21501 - دائنون العمولات", resp.RenderedHtml);
            Assert.DoesNotContain("1,250.00 EGP", resp.RenderedHtml);
        }

        // ═══════════ EXPLICIT ROW GROUPING & CUSTOM DATA BOXES TESTS ═══════════

        [Fact]
        public async Task SaveAsync_PersistsAndValidatesExplicitRowsAndCustomBoxes()
        {
            var dbName = Guid.NewGuid().ToString();
            var (_, tplSvc, _, _) = CreateServices(dbName);

            var validSave = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب بمربعات مخصصة وسطـور صريحة",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    HeaderDocInfoLayout = "rows",
                    PartyLayoutColumns = "rows",
                    HeaderDocFields = new List<PrintHeaderFieldConfigDto>
                    {
                        new() { Key = "docNumber", Label = "رقم المستند", Visible = true, Row = 1, Span = "1", Align = "right" },
                        new() { Key = "docDate", Label = "التاريخ", Visible = true, Row = 1, Span = "1", Align = "left" }
                    },
                    PartyFields = new List<PrintPartyFieldConfigDto>
                    {
                        new() { Key = "name", Label = "العميل", Visible = true, Row = 1, Span = "2" },
                        new() { Key = "phone", Label = "الهاتف", Visible = true, Row = 1, Span = "1" }
                    },
                    CustomBoxes = new List<PrintCustomBoxConfigDto>
                    {
                        new()
                        {
                            Id = "box_shipping",
                            Title = "بيانات الشحن والسائق",
                            Visible = true,
                            Position = "below-header",
                            Width = "half",
                            Align = "right",
                            Row = 1,
                            ShowBorder = true,
                            ShowBackground = true,
                            Fields = new List<PrintCustomBoxFieldDto>
                            {
                                new() { Key = "doc.driverName", Label = "السائق", Row = 1, Span = "1", Align = "right" },
                                new() { Key = "doc.driverPhone", Label = "الهاتف", Row = 1, Span = "1", Align = "left" },
                                new() { Key = "doc.vehicleName", Label = "السيارة", Row = 2, Span = "1" },
                                new() { Key = "doc.vehiclePlateNumber", Label = "اللوحة", Row = 2, Span = "1" }
                            }
                        },
                        new()
                        {
                            Id = "box_party",
                            Title = "ملخص العميل والمندوب",
                            Visible = true,
                            Position = "below-header",
                            Width = "half",
                            Align = "left",
                            Row = 1,
                            ShowBorder = true,
                            ShowBackground = false,
                            Fields = new List<PrintCustomBoxFieldDto>
                            {
                                new() { Key = "party.name", Label = "العميل", Row = 1, Span = "full" },
                                new() { Key = "doc.salesman", Label = "المندوب", Row = 2, Span = "1" },
                                new() { Key = "doc.commissionAmount", Label = "العمولة", Row = 2, Span = "1" }
                            }
                        }
                    }
                }
            });
            Assert.True(validSave.Success);

            var loaded = await tplSvc.GetByIdAsync(validSave.Id);
            Assert.NotNull(loaded);
            Assert.Equal("rows", loaded!.Config.HeaderDocInfoLayout);
            Assert.Equal("rows", loaded.Config.PartyLayoutColumns);
            Assert.Equal(1, loaded.Config.HeaderDocFields[0].Row);
            Assert.Equal(1, loaded.Config.PartyFields[0].Row);
            Assert.Equal(2, loaded.Config.CustomBoxes.Count);
            Assert.Equal(4, loaded.Config.CustomBoxes[0].Fields.Count);
            Assert.Equal("half", loaded.Config.CustomBoxes[0].Width);
            Assert.Equal("below-header", loaded.Config.CustomBoxes[0].Position);
            Assert.Equal(2, loaded.Config.CustomBoxes[0].Fields[2].Row);

            // Reject invalid Row on HeaderDocFields
            var badHeaderRow = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "سطر غير صالح",
                Config = new PrintTemplateConfigDto
                {
                    HeaderDocFields = new() { new() { Key = "docNumber", Row = 99 } }
                }
            });
            Assert.False(badHeaderRow.Success);

            // Reject invalid Row on PartyFields
            var badPartyRow = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "سطر طرف غير صالح",
                Config = new PrintTemplateConfigDto
                {
                    PartyFields = new() { new() { Key = "name", Row = 15 } }
                }
            });
            Assert.False(badPartyRow.Success);

            // Reject invalid CustomBox Position
            var badPos = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "مكان مربع غير صالح",
                Config = new PrintTemplateConfigDto
                {
                    CustomBoxes = new() { new() { Position = "floating", Width = "half" } }
                }
            });
            Assert.False(badPos.Success);

            // Reject invalid CustomBox Width
            var badWidth = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "عرض مربع غير صالح",
                Config = new PrintTemplateConfigDto
                {
                    CustomBoxes = new() { new() { Position = "below-header", Width = "100vw" } }
                }
            });
            Assert.False(badWidth.Success);

            // Reject unknown field key inside CustomBox
            var badKey = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "حقل مربع غير معروف",
                Config = new PrintTemplateConfigDto
                {
                    CustomBoxes = new()
                    {
                        new()
                        {
                            Position = "below-header",
                            Width = "full",
                            Fields = new() { new() { Key = "secret.passwordHash", Row = 1 } }
                        }
                    }
                }
            });
            Assert.False(badKey.Success);

            // Reject exceeding MaxCustomBoxesCount (10)
            var tooManyBoxes = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "عدد مربعات زائد",
                Config = new PrintTemplateConfigDto
                {
                    CustomBoxes = Enumerable.Range(1, 11)
                        .Select(i => new PrintCustomBoxConfigDto { Title = $"Box {i}" })
                        .ToList()
                }
            });
            Assert.False(tooManyBoxes.Success);
        }

        [Fact]
        public async Task ResolveForReportAsync_StripsCommissionFromCustomBoxesAndHeaderFieldsWithoutViewPrice()
        {
            var dbName = Guid.NewGuid().ToString();
            var adminPerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View",
                "Sales.SalesInvoice.ViewPrice"
            };
            var (context, adminTplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: true, permissions: adminPerms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "B1", NameAr = "فرع 1", CompanyId = 1 });
            context.TransactionTypes.Add(new TransactionType { Id = 1, Code = "SI", NameEn = "Sales Invoice", NameAr = "فاتورة مبيعات", Module = TransactionModule.Sales, IsActive = true });
            context.DocumentHeaders.Add(new DocumentHeader { Id = 55, DocumentNumber = "SI-55", BranchId = 1, TransactionTypeId = 1, DocumentDate = DateTime.Today });
            await context.SaveChangesAsync();

            var saveRes = await adminTplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "قالب مع عمولة داخل مربع مخصص",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    ShowHeaderCommissionAccount = true,
                    ShowHeaderCommissionAmount = true,
                    HeaderDocFields = new()
                    {
                        new() { Key = "salesman", Label = "المندوب", Visible = true, Row = 1 },
                        new() { Key = "commissionAccount", Label = "حساب العمولة", Visible = true, Row = 1 },
                        new() { Key = "commissionAmount", Label = "قيمة العمولة", Visible = true, Row = 1 }
                    },
                    CustomBoxes = new()
                    {
                        new()
                        {
                            Title = "بيانات المندوب والعمولة",
                            Visible = true,
                            Position = "below-header",
                            Width = "half",
                            Row = 1,
                            Fields = new()
                            {
                                new() { Key = "doc.salesman", Label = "المندوب", Row = 1 },
                                new() { Key = "doc.commissionAccount", Label = "حساب العمولة", Row = 1 },
                                new() { Key = "doc.commissionAmount", Label = "قيمة العمولة", Row = 2 }
                            }
                        }
                    }
                }
            });
            Assert.True(saveRes.Success);

            // Second user WITHOUT Sales.SalesInvoice.ViewPrice
            var noPricePerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "Sales.SalesInvoice.View"
            };
            var (_, noPriceTplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: false, permissions: noPricePerms);

            var resolved = await noPriceTplSvc.ResolveForReportAsync("Documents.Details", saveRes.Id, documentId: 55);
            Assert.True(resolved.IsAuthorized);
            Assert.False(resolved.CanViewPrice);
            Assert.False(resolved.EffectiveConfig.ShowHeaderCommissionAccount);
            Assert.False(resolved.EffectiveConfig.ShowHeaderCommissionAmount);
            Assert.False(resolved.EffectiveConfig.HeaderDocFields.First(f => f.Key == "commissionAccount").Visible);
            Assert.False(resolved.EffectiveConfig.HeaderDocFields.First(f => f.Key == "commissionAmount").Visible);
            Assert.True(resolved.EffectiveConfig.HeaderDocFields.First(f => f.Key == "salesman").Visible);

            var boxFields = resolved.EffectiveConfig.CustomBoxes[0].Fields;
            Assert.Single(boxFields);
            Assert.Equal("doc.salesman", boxFields[0].Key);
        }

        [Fact]
        public async Task ResolveForReportAsync_DeliveryNoteTemplateWithCustomBox_TakesPrecedenceOverGenericAndPreservesShowWhenEmpty()
        {
            var dbName = Guid.NewGuid().ToString();
            var adminPerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View",
                "Sales.SalesInvoice.ViewPrice"
            };
            var (context, adminTplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 3, hasAllBranches: true, permissions: adminPerms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 3, Code = "B001", Name = "Main", NameAr = "المركز الرئيسي", CompanyId = 1 });
            var deliveryTxType = new TransactionType
            {
                Id = 2,
                Code = "DN_MAIN",
                NameEn = "Delivery Note",
                NameAr = "إذن تسليم مخزن - المركز الرئيسي",
                Module = TransactionModule.Sales,
                BaseNature = DocumentBaseNature.IssueVoucher,
                IsActive = true
            };
            context.TransactionTypes.Add(deliveryTxType);
            var doc = new DocumentHeader
            {
                Id = 84,
                DocumentNumber = "DN-3-2026-00011",
                BranchId = 3,
                TransactionTypeId = deliveryTxType.Id,
                PaymentMethod = VoucherPaymentMethod.Other,
                DocumentDate = DateTime.Today
            };
            context.DocumentHeaders.Add(doc);
            await context.SaveChangesAsync();

            var genericSave = await adminTplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "xxxx",
                IsDefault = true,
                Config = PrintTemplateConfigDto.CreateDefault()
            });
            Assert.True(genericSave.Success);

            var deliverySave = await adminTplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                TransactionTypeId = deliveryTxType.Id,
                NameAr = "Delevry",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    CustomReportTitle = "Delivery",
                    CustomBoxes = new()
                    {
                        new()
                        {
                            Id = "box_driver",
                            Title = "السائق",
                            Visible = true,
                            Position = "below-header",
                            Width = "third",
                            Align = "right",
                            Row = 1,
                            ShowWhenEmpty = true,
                            Fields = new()
                            {
                                new() { Key = "doc.driverName", Label = "السائق", Row = 1 },
                                new() { Key = "doc.driverPhone", Label = "هاتف السائق", Row = 2 },
                                new() { Key = "doc.vehicleName", Label = "السيارة", Row = 2 }
                            }
                        },
                        new()
                        {
                            Id = "box_commission",
                            Title = "العمولة",
                            Visible = true,
                            Position = "below-header",
                            Width = "third",
                            Align = "left",
                            Row = 1,
                            ShowWhenEmpty = false,
                            Fields = new()
                            {
                                new() { Key = "doc.salesman", Label = "المندوب", Row = 1 },
                                new() { Key = "doc.commissionAmount", Label = "قيمة العمولة", Row = 1 }
                            }
                        }
                    }
                }
            });
            Assert.True(deliverySave.Success);

            // Admin with ViewPrice
            var adminResolved = await adminTplSvc.ResolveForReportAsync(
                "Documents.Details",
                documentId: doc.Id,
                transactionTypeId: deliveryTxType.Id,
                documentSubType: "Credit");
            Assert.True(adminResolved.IsAuthorized);
            Assert.Equal(deliverySave.Id, adminResolved.ActiveTemplateId);
            Assert.Equal(2, adminResolved.EffectiveConfig.CustomBoxes.Count);
            Assert.True(adminResolved.EffectiveConfig.CustomBoxes[0].ShowWhenEmpty);
            Assert.False(adminResolved.EffectiveConfig.CustomBoxes[1].ShowWhenEmpty);
            Assert.Equal(2, adminResolved.EffectiveConfig.CustomBoxes[1].Fields.Count);

            // User WITHOUT ViewPrice: still resolves Delivery template & preserves ShowWhenEmpty, but strips commission
            var noPricePerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "Sales.SalesInvoice.View"
            };
            var (_, noPriceTplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 3, hasAllBranches: false, permissions: noPricePerms);
            var restrictedResolved = await noPriceTplSvc.ResolveForReportAsync(
                "Documents.Details",
                documentId: doc.Id,
                transactionTypeId: deliveryTxType.Id,
                documentSubType: "Credit");
            Assert.True(restrictedResolved.IsAuthorized);
            Assert.False(restrictedResolved.CanViewPrice);
            Assert.Equal(deliverySave.Id, restrictedResolved.ActiveTemplateId);
            Assert.True(restrictedResolved.EffectiveConfig.CustomBoxes[0].ShowWhenEmpty);
            Assert.False(restrictedResolved.EffectiveConfig.CustomBoxes[1].ShowWhenEmpty);
            Assert.Single(restrictedResolved.EffectiveConfig.CustomBoxes[1].Fields);
            Assert.Equal("doc.salesman", restrictedResolved.EffectiveConfig.CustomBoxes[1].Fields[0].Key);
        }

        [Fact]
        public async Task SaveAndResolve_SideBySideBoxesPartyPlacement_PreservesSettings()
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit",
                "Sales.SalesInvoice.View"
            };
            var (context, tplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: true, permissions: perms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "Main", NameAr = "الرئيسي", CompanyId = 1 });
            await context.SaveChangesAsync();

            var saveRes = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "SideBySide Party",
                IsDefault = true,
                Config = new PrintTemplateConfigDto
                {
                    PartyBoxPlacement = "side-by-side-boxes",
                    PartyBoxWidth = "two-thirds",
                    PartyBoxSide = "left"
                }
            });

            Assert.True(saveRes.Success, saveRes.Message);
            var resolved = await tplSvc.ResolveForReportAsync("Documents.Details");
            Assert.Equal("side-by-side-boxes", resolved.EffectiveConfig.PartyBoxPlacement);
            Assert.Equal("two-thirds", resolved.EffectiveConfig.PartyBoxWidth);
            Assert.Equal("left", resolved.EffectiveConfig.PartyBoxSide);
        }

        [Theory]
        [InlineData("quarter", "right")]
        [InlineData("50%;background:red", "right")]
        [InlineData("half", "top")]
        [InlineData("half", "left;color:red")]
        public async Task SaveAsync_InvalidPartyBoxWidthOrSide_IsRejected(string width, string side)
        {
            var dbName = Guid.NewGuid().ToString();
            var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SystemSettings.PrintTemplates.View",
                "SystemSettings.PrintTemplates.Edit"
            };
            var (context, tplSvc, _, _) = CreateServices(dbName, companyId: 1, branchId: 1, hasAllBranches: true, permissions: perms);
            context.Companies.Add(new Company { Id = 1, Code = "C1", Name = "Co 1", NameAr = "شركة 1" });
            context.Branches.Add(new Branch { Id = 1, Code = "B1", Name = "Main", NameAr = "الرئيسي", CompanyId = 1 });
            await context.SaveChangesAsync();

            var saveRes = await tplSvc.SaveAsync(new SavePrintTemplateRequestDto
            {
                ReportKey = "Documents.Details",
                NameAr = "Invalid Party Box",
                Config = new PrintTemplateConfigDto
                {
                    PartyBoxPlacement = "side-by-side-boxes",
                    PartyBoxWidth = width,
                    PartyBoxSide = side
                }
            });

            Assert.False(saveRes.Success);
        }
    }
}
