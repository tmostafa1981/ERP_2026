using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Playwright;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// Phase 2A Visible-Browser Playwright Security & Print Verification Suite.
    /// Runs Chromium with Headless = false and captures real visual evidence screenshots.
    /// </summary>
    [TestFixture]
    public class PrintDesignerPhase2ASecurityE2ETests
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "http://localhost:5239";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "admin";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? "Admin@123";
        private string ShotDir => Path.GetFullPath(
            Environment.GetEnvironmentVariable("ERP_PHASE2A_SHOT_DIR")
            ?? Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "docs", "phase2a-playwright-evidence"));

        [Test]
        public async Task VisibleBrowser_VerifyPrintDesigner_Security_LogoReject_Resolve404_And_PrintPreview()
        {
            Directory.CreateDirectory(ShotDir);

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions
            {
                Headless = false,
                SlowMo = 120
            });

            var context = await browser.NewContextAsync(new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true,
                ViewportSize = new ViewportSize { Width = 1400, Height = 900 }
            });

            var page = await context.NewPageAsync();
            var pageErrors = new List<string>();
            page.PageError += (_, err) => pageErrors.Add(err);

            // 1. Login (ERP uses EmployeeCode -> CompanyId -> BranchId -> Password -> #btnLoginSubmit)
            await page.GotoAsync($"{BaseUrl}/Account/Login");
            var empInput = page.Locator("#EmployeeCode");
            if (await empInput.CountAsync() > 0)
            {
                await empInput.FillAsync("ADMIN");
                await empInput.BlurAsync();
                await page.WaitForTimeoutAsync(800);
                if (await page.Locator("#CompanyId option").CountAsync() > 1)
                {
                    var firstComp = await page.Locator("#CompanyId option").Nth(1).GetAttributeAsync("value");
                    if (!string.IsNullOrEmpty(firstComp))
                    {
                        await page.SelectOptionAsync("#CompanyId", firstComp);
                        await page.WaitForTimeoutAsync(600);
                    }
                }
                if (await page.Locator("#BranchId option").CountAsync() > 1)
                {
                    var firstBranch = await page.Locator("#BranchId option").Nth(1).GetAttributeAsync("value");
                    if (!string.IsNullOrEmpty(firstBranch))
                        await page.SelectOptionAsync("#BranchId", firstBranch);
                }
                await page.Locator("#Password").FillAsync(TestPass);
                await page.Locator("#btnLoginSubmit").ClickAsync();
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            }

            // 2. Open Print Templates Index
            await page.GotoAsync($"{BaseUrl}/PrintTemplates");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ShotDir, "01_print_templates_index.png"),
                FullPage = false
            });

            // 3. Open Visual Print Designer & verify SVG is excluded from accept attribute
            await page.GotoAsync($"{BaseUrl}/PrintTemplates/Designer?reportKey=Documents.Details");
            await page.WaitForSelectorAsync("#inpLogoFile");
            var acceptAttr = await page.GetAttributeAsync("#inpLogoFile", "accept") ?? "";
            Assert.That(acceptAttr, Does.Not.Contain("svg"), "SVG must not be accepted in logo file input.");

            // Switch to Header tab so logo input is visible
            await page.Locator("button[data-bs-target='#tabHeader']").ClickAsync();
            await page.WaitForTimeoutAsync(250);

            // 4. Attempt SVG logo upload through the real UI -> server must reject it
            var tmpSvg = Path.Combine(Path.GetTempPath(), $"test_xss_{Guid.NewGuid():N}.svg");
            try
            {
                await File.WriteAllTextAsync(tmpSvg, "<svg xmlns='http://www.w3.org/2000/svg' onload='alert(1)'></svg>", Encoding.UTF8);
                await page.SetInputFilesAsync("#inpLogoFile", tmpSvg);
                await page.WaitForTimeoutAsync(600);

                var alertText = await page.Locator("#designerAlert").InnerTextAsync();
                Assert.That(alertText, Does.Contain("SVG").Or.Contain("غير مدعومة"), "Server must reject SVG upload with clear error.");
                await page.ScreenshotAsync(new PageScreenshotOptions
                {
                    Path = Path.Combine(ShotDir, "02_designer_svg_upload_rejected.png"),
                    FullPage = false
                });
            }
            finally
            {
                if (File.Exists(tmpSvg)) File.Delete(tmpSvg);
            }

            // 5. Verify Resolve endpoint rejects non-existent DocumentId with HTTP 404
            var resolve404Status = await page.EvaluateAsync<int>(@"async () => {
                const res = await fetch('/PrintTemplates/Resolve?reportKey=Documents.Details&documentId=999999');
                return res.status;
            }");
            Assert.That(resolve404Status, Is.EqualTo(404), "Non-existent DocumentId must return HTTP 404.");

            // 6. Verify Quick Customize modal opens cleanly on AccountStatement report
            await page.GotoAsync($"{BaseUrl}/Reports/AccountStatement");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.WaitForTimeoutAsync(400);

            var hasEngine = await page.EvaluateAsync<bool>("() => Boolean(window.ErpPrintEngine && typeof window.ErpPrintEngine.openModal === 'function')");
            Assert.That(hasEngine, Is.True, "ErpPrintEngine must be loaded.");

            await page.EvaluateAsync("() => window.ErpPrintEngine.openModal('Reports.AccountStatement')");
            await page.WaitForSelectorAsync("#erpSmartPrintModal.show");
            await page.WaitForTimeoutAsync(500);

            await page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ShotDir, "03_quick_customize_modal_visible.png"),
                FullPage = false
            });

            Assert.That(pageErrors, Is.Empty, $"Unexpected JS page errors: {string.Join("; ", pageErrors)}");
        }
    }
}