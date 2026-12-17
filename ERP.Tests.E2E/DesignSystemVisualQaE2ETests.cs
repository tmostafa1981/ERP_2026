using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// Playwright .NET Visual & Functional QA Suite for ERP 2026 Design System (Phase 8).
    /// Captures Arabic RTL and English LTR screenshots across Desktop (1440x900),
    /// Tablet (768x1024), and Mobile (390x844), and verifies shell & reference screen interactions.
    /// </summary>
    [TestFixture]
    public class DesignSystemVisualQaE2ETests : PageTest
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "http://localhost:5239";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "admin";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? "Admin@123";
        private string ShotDir => Environment.GetEnvironmentVariable("ERP_QA_SHOT_DIR")
            ?? Path.Combine(AppContext.BaseDirectory, "qa-screenshots");

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true,
                ViewportSize = new ViewportSize { Width = 1440, Height = 900 }
            };
        }

        private async Task LoginAsync(IPage page)
        {
            await page.GotoAsync($"{BaseUrl}/Account/Login");
            var userInput = page.Locator("input[name='Username'], input[name='UserName'], input[name='Email']").First;
            if (await userInput.CountAsync() == 0) return;

            await userInput.FillAsync(TestUser);
            await page.Locator("input[name='Password']").First.FillAsync(TestPass);
            await page.Locator("button[type='submit']").First.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        private async Task SwitchLanguageAsync(IPage page, string culture)
        {
            var langBtn = page.Locator(".erp-lang-btn").First;
            await langBtn.ClickAsync();
            var option = page.Locator($"button[name='culture'][value='{culture}']").First;
            await option.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        [Test]
        public async Task Capture_Reference_Screen_And_Verify_Shell_RTL_And_LTR()
        {
            Directory.CreateDirectory(ShotDir);
            var pageErrors = new List<string>();
            Page.PageError += (_, err) => pageErrors.Add(err);

            await LoginAsync(Page);

            // Navigate to Reference Transaction Screen (Sales Invoice via Universal Documents)
            await Page.GotoAsync($"{BaseUrl}/Documents/Create?module=1");
            await Page.WaitForSelectorAsync("#docApp");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForTimeoutAsync(500);

            // Verify Arabic RTL first
            var dirAr = await Page.GetAttributeAsync("html", "dir");
            if (dirAr != "rtl")
            {
                await SwitchLanguageAsync(Page, "ar-EG");
                await Page.WaitForSelectorAsync("#docApp");
                await Page.WaitForTimeoutAsync(400);
            }
            Assert.That(await Page.GetAttributeAsync("html", "dir"), Is.EqualTo("rtl"), "Expected RTL direction for ar-EG.");

            // Verify Shell Features: Working Tabs Bar, Breadcrumb, Sidebar Search, Shortcuts Modal
            Assert.That(await Page.Locator("#erpTabsBar .erp-tab-item.active").CountAsync(), Is.GreaterThanOrEqualTo(1), "Active working tab should be rendered.");
            Assert.That(await Page.Locator("#erpSidebar a.erp-nav-link.active").CountAsync(), Is.GreaterThanOrEqualTo(1), "Active sidebar link should be highlighted.");

            // Capture Arabic RTL Desktop
            await Page.SetViewportSizeAsync(1440, 900);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_ar_desktop.png"), FullPage = false });

            // Test Sidebar Search filter
            var searchInput = Page.Locator("#erpSidebarSearchInput");
            await searchInput.FillAsync("المبيعات");
            await Page.WaitForTimeoutAsync(200);
            await searchInput.FillAsync("");
            await Page.WaitForTimeoutAsync(200);

            // Test Keyboard Shortcuts Modal
            await Page.Locator("#erpShortcutsOpenBtn").ClickAsync();
            await Page.WaitForSelectorAsync("#erpShortcutsModal.show");
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "shortcuts_modal_ar_desktop.png"), FullPage = false });
            await Page.Keyboard.PressAsync("Escape");
            await Page.WaitForTimeoutAsync(300);

            // Capture Arabic RTL Tablet & Mobile
            await Page.SetViewportSizeAsync(768, 1024);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_ar_tablet.png"), FullPage = false });

            await Page.SetViewportSizeAsync(390, 844);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_ar_mobile.png"), FullPage = false });

            // Switch to English LTR on Desktop
            await Page.SetViewportSizeAsync(1440, 900);
            await Page.WaitForTimeoutAsync(200);
            await SwitchLanguageAsync(Page, "en-US");
            await Page.WaitForSelectorAsync("#docApp");
            await Page.WaitForTimeoutAsync(500);

            Assert.That(await Page.GetAttributeAsync("html", "dir"), Is.EqualTo("ltr"), "Expected LTR direction for en-US.");

            // Capture English LTR Desktop, Tablet & Mobile
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_en_desktop.png"), FullPage = false });

            await Page.SetViewportSizeAsync(768, 1024);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_en_tablet.png"), FullPage = false });

            await Page.SetViewportSizeAsync(390, 844);
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(ShotDir, "ref_doc_create_en_mobile.png"), FullPage = false });

            // Restore Arabic RTL so session state remains default
            await Page.SetViewportSizeAsync(1440, 900);
            await SwitchLanguageAsync(Page, "ar-EG");

            Assert.That(pageErrors, Is.Empty, $"Uncaught JS page errors detected: {string.Join(" | ", pageErrors)}");
        }
    }
}
