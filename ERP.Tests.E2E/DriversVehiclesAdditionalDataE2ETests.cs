using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// End-to-End Playwright .NET test suite (Headed Mode) for:
    /// Drivers, Vehicles, TransactionType Additional Data Settings, Document Additional Data Tab,
    /// Unified Search Modal (ErpLookup), Accountant Notes, and Commission Creditors Account restriction.
    ///
    /// Configure via environment variables:
    ///   ERP_BASE_URL=https://localhost:7119
    ///   ERP_TEST_USER=admin
    ///   ERP_TEST_PASS=Admin@123
    ///   ERP_SCREENSHOT_DIR=<output folder>
    /// </summary>
    [TestFixture]
    public class DriversVehiclesAdditionalDataE2ETests : PageTest
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "https://localhost:7119";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "admin";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? "Admin@123";
        private string ScreenshotDir => Environment.GetEnvironmentVariable("ERP_SCREENSHOT_DIR")
            ?? Path.Combine(TestContext.CurrentContext.WorkDirectory, "screenshots");

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true,
                ViewportSize = new ViewportSize { Width = 1440, Height = 900 }
            };
        }

        private async Task SaveScreenshotAsync(string fileName)
        {
            Directory.CreateDirectory(ScreenshotDir);
            await Page.ScreenshotAsync(new PageScreenshotOptions
            {
                Path = Path.Combine(ScreenshotDir, fileName),
                FullPage = false
            });
        }

        private async Task LoginAsync()
        {
            await Page.GotoAsync($"{BaseUrl}/Account/Login");
            var userInput = Page.Locator("input[name='Username'], input[name='UserName'], input[name='Email']").First;
            if (await userInput.CountAsync() == 0) return;

            await userInput.FillAsync(TestUser);
            await Page.Locator("input[name='Password']").First.FillAsync(TestPass);
            await Page.Locator("button[type='submit']").First.ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            if (Page.Url.Contains("/Account/Login", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Inconclusive("BLOCKED: Unable to authenticate with ERP_TEST_USER / ERP_TEST_PASS.");
            }
        }

        [Test, Order(1)]
        public async Task Scenario_01_Drivers_Create_Edit_ToggleStatus()
        {
            await LoginAsync();
            await Page.GotoAsync($"{BaseUrl}/Driver");
            await Expect(Page.Locator("#driversTable")).ToBeVisibleAsync();

            string code = $"DRV-E2E-{DateTime.UtcNow:HHmmss}";
            await Page.Locator("#btnAddDriver").ClickAsync();
            var modal = Page.Locator("#createDriverModal");
            await Expect(modal).ToBeVisibleAsync();

            await modal.Locator("input[name='Code']").FillAsync(code);
            await modal.Locator("input[name='NameAr']").FillAsync("سائق اختبار تلقائي");
            await modal.Locator("input[name='NameEn']").FillAsync("E2E Test Driver");
            await modal.Locator("input[name='Phone']").FillAsync("01012345678");
            await modal.Locator("input[name='Address']").FillAsync("القاهرة - اختبار");
            await modal.Locator("button[type='submit']").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await Expect(Page.Locator("#driversTable")).ToContainTextAsync(code);
            await SaveScreenshotAsync("01_drivers_screen.png");
        }

        [Test, Order(2)]
        public async Task Scenario_02_Vehicles_Create_And_Display()
        {
            await LoginAsync();
            await Page.GotoAsync($"{BaseUrl}/Vehicle");
            await Expect(Page.Locator("#vehiclesTable")).ToBeVisibleAsync();

            string suffix = DateTime.UtcNow.ToString("HHmmss");
            string code = $"VEH-E2E-{suffix}";
            string plate = $"أ ب {suffix}";

            await Page.Locator("#btnAddVehicle").ClickAsync();
            var modal = Page.Locator("#createVehicleModal");
            await Expect(modal).ToBeVisibleAsync();

            await modal.Locator("input[name='Code']").FillAsync(code);
            await modal.Locator("input[name='PlateNumber']").FillAsync(plate);
            await modal.Locator("input[name='NameAr']").FillAsync("سيارة توصيل اختبارية");
            await modal.Locator("input[name='NameEn']").FillAsync("E2E Delivery Truck");
            await modal.Locator("input[name='VehicleType']").FillAsync("نقل");
            await modal.Locator("input[name='Model']").FillAsync("2026");
            await modal.Locator("button[type='submit']").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await Expect(Page.Locator("#vehiclesTable")).ToContainTextAsync(plate);
            await SaveScreenshotAsync("02_vehicles_screen.png");
        }

        [Test, Order(3)]
        public async Task Scenario_03_TransactionTypes_AdditionalDataSettings_And_DocumentTab()
        {
            await LoginAsync();
            await Page.GotoAsync($"{BaseUrl}/TransactionTypes");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Open first Edit modal on TransactionTypes screen and verify Additional Data settings section
            var editBtn = Page.Locator("button[data-bs-target^='#editTypeModal_']").First;
            if (await editBtn.CountAsync() == 0)
            {
                Assert.Inconclusive("No transaction types found to configure.");
                return;
            }

            string? targetModal = await editBtn.GetAttributeAsync("data-bs-target");
            await editBtn.ClickAsync();
            var modal = Page.Locator(targetModal!);
            await Expect(modal).ToBeVisibleAsync();
            await Expect(modal).ToContainTextAsync("إعدادات البيانات الإضافية");
            await SaveScreenshotAsync("03_transaction_types_settings.png");

            // Enable all 4 toggles and save
            await modal.Locator("input[type='checkbox'][name='ShowAdditionalDataTab']").CheckAsync();
            await modal.Locator("input[type='checkbox'][name='ShowRepresentative']").CheckAsync();
            await modal.Locator("input[type='checkbox'][name='ShowDriver']").CheckAsync();
            await modal.Locator("input[type='checkbox'][name='ShowVehicle']").CheckAsync();
            await modal.Locator("button[type='submit']").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Extract TransactionTypeId from modal selector
            string ttId = targetModal!.Replace("#editTypeModal_", "");
            await Page.GotoAsync($"{BaseUrl}/Documents/Create?transactionTypeId={ttId}");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Verify Additional Data Tab is visible and clickable
            var addTab = Page.GetByTestId("tab-doc-additional");
            await Expect(addTab).ToBeVisibleAsync();
            await addTab.ClickAsync();
            await Expect(Page.GetByTestId("pane-doc-additional")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-representative")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-driver")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-vehicle")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-plate")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-accountant-notes")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-commission-account")).ToBeVisibleAsync();
            await Expect(Page.GetByTestId("field-doc-commission-amount")).ToBeVisibleAsync();

            await SaveScreenshotAsync("04_document_additional_data_tab.png");

            // Open Unified Search Modal for Commission Creditors Account
            await Page.GetByTestId("btn-lookup-commission-account").ClickAsync();
            var lookupModal = Page.Locator("#erpGlobalLookupModal");
            await Expect(lookupModal).ToBeVisibleAsync();
            await Expect(lookupModal).ToContainTextAsync("دائنون العمولات");
            await SaveScreenshotAsync("05_commission_creditors_lookup_modal.png");
        }
    }
}
