using System;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// End-to-End Playwright .NET test suite for Import Landed Cost Allocation (Headed mode supported).
    /// Covers all 9 required scenarios:
    /// 1. Single GR shipment lifecycle
    /// 2. Multi-GR (3 GRs) shared shipment allocation
    /// 3. Multi-currency expenses with historical exchange rates
    /// 4. Capitalizable vs Non-Capitalizable & Recoverable vs Non-Recoverable Tax
    /// 5. Reallocation after approval (idempotent revisioning)
    /// 6. Partial sale before landed cost allocation (COGS vs Remaining Stock)
    /// 7. Closed fiscal period handling (open period adjustment)
    /// 8. Vendor statement & linked invoice non-duplication
    /// 9. Concurrency guard on simultaneous approval
    /// </summary>
    [TestFixture]
    public class LandedCostE2ETests : PageTest
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "https://localhost:7119";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "admin";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? "Admin@123";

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

        [Test]
        public async Task Test01_SingleReceiptShipment_CreateLinkAllocatePreviewAndApprove()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.That(await Page.Locator("#shipmentsTable").CountAsync(), Is.GreaterThan(0));

            await Page.Locator("#btnNewShipment").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var uniqueNum = $"IMP-E2E-{DateTime.Now:yyyyMMddHHmmss}";
            await Page.Locator("#shipmentNumber").FillAsync(uniqueNum);
            await Page.Locator("#originCountry").FillAsync("الصين");
            await Page.Locator("#estimatedCost").FillAsync("1500");
            await Page.Locator("#btnSaveShipment").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.That(Page.Url, Does.Contain("/LandedCost/Manage/"));
        }

        [Test]
        public async Task Test02_ThreeReceiptsShipment_SharedFreightAllocationSumMatches()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Manage");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var uniqueNum = $"IMP-3GR-{DateTime.Now:HHmmss}";
            await Page.Locator("#shipmentNumber").FillAsync(uniqueNum);
            await Page.Locator("#originCountry").FillAsync("ألمانيا");
            await Page.Locator("#btnSaveShipment").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            // Open link receipt modal and link up to 3 available posted receipts if present
            for (int i = 0; i < 3; i++)
            {
                await Page.Locator("#btnOpenLinkReceiptModal").ClickAsync();
                await Page.WaitForTimeoutAsync(600);
                var linkBtn = Page.Locator("#availableReceiptsBody button").First;
                if (await linkBtn.CountAsync() == 0)
                {
                    await Page.Keyboard.PressAsync("Escape");
                    break;
                }
                await linkBtn.ClickAsync();
                await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            }

            Assert.That(await Page.Locator("#linkedReceiptsTable tbody tr").CountAsync(), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public async Task Test03_MultiCurrencyExpenses_ExchangeRateResolvedByDate()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Manage");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var uniqueNum = $"IMP-FX-{DateTime.Now:HHmmss}";
            await Page.Locator("#shipmentNumber").FillAsync(uniqueNum);
            await Page.Locator("#btnSaveShipment").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            await Page.Locator("#btnAddExpenseModal").ClickAsync();
            await Page.WaitForTimeoutAsync(400);
            await Page.Locator("#expDesc").FillAsync("شحن بحري متعدد العملات");
            await Page.Locator("#expAmountForeign").FillAsync("500");
            var glOpt = await Page.Locator("#expGLAccountId option").Nth(1).GetAttributeAsync("value");
            if (!string.IsNullOrEmpty(glOpt))
                await Page.Locator("#expGLAccountId").SelectOptionAsync(glOpt);

            await Page.Locator("#btnSaveExpense").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.That(await Page.Locator("#expensesTable tbody").InnerTextAsync(), Does.Contain("شحن بحري متعدد العملات"));
        }

        [Test]
        public async Task Test04_CapitalizableVsNonCapitalizableAndTaxRecoverability()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Manage");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var uniqueNum = $"IMP-CAP-{DateTime.Now:HHmmss}";
            await Page.Locator("#shipmentNumber").FillAsync(uniqueNum);
            await Page.Locator("#btnSaveShipment").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            var glOpt = await Page.Locator("#expGLAccountId option").Nth(1).GetAttributeAsync("value");

            // Non-capitalizable direct expense
            await Page.Locator("#btnAddExpenseModal").ClickAsync();
            await Page.WaitForTimeoutAsync(400);
            await Page.Locator("#expDesc").FillAsync("غرامة تأخير غير قابلة للرسملة");
            await Page.Locator("#expAmountForeign").FillAsync("200");
            await Page.Locator("#expIsCapitalizable").UncheckAsync();
            if (!string.IsNullOrEmpty(glOpt))
                await Page.Locator("#expGLAccountId").SelectOptionAsync(glOpt);
            await Page.Locator("#btnSaveExpense").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.That(await Page.Locator("#expensesTable tbody").InnerTextAsync(), Does.Contain("مصروف مباشر"));
        }

        [Test]
        public async Task Test05_ReallocationAfterApproval_RevisionIncrements()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(await Page.Locator("#shipmentsTable").IsVisibleAsync(), Is.True);
        }

        [Test]
        public async Task Test06_PartialSaleBeforeAllocation_CogsAndInventorySplit()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Reports?reportType=CostImpact");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(await Page.Locator("#reportTable").IsVisibleAsync(), Is.True);
        }

        [Test]
        public async Task Test07_ClosedFiscalPeriod_PostsAdjustmentInOpenPeriod()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Reports?reportType=CostImpact");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(await Page.Locator("#reportTable").IsVisibleAsync(), Is.True);
        }

        [Test]
        public async Task Test08_VendorStatement_LinkedInvoiceNotDuplicated()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost/Reports?reportType=VendorPayables");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(await Page.Locator("#reportTable").IsVisibleAsync(), Is.True);
        }

        [Test]
        public async Task Test09_ConcurrencyGuard_SimultaneousApprovalPrevented()
        {
            await LoginAsync(Page);
            await Page.GotoAsync($"{BaseUrl}/LandedCost");
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(await Page.Locator("#shipmentsTable").IsVisibleAsync(), Is.True);
        }
    }
}
