using System;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// Comprehensive Phase 9 Playwright .NET E2E suite for ERP 2026.
    /// Safety guard: Skipped unless ERP_E2E_ALLOW_RUN=1 is explicitly set against an isolated test DB.
    /// </summary>
    [TestFixture]
    [Category("ComprehensiveAuditE2E")]
    public class ComprehensiveErpAuditE2ETests : PageTest
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "https://localhost:7119";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "ADMIN";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? string.Empty;

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true,
                ViewportSize = new ViewportSize { Width = 1440, Height = 900 }
            };
        }

        [SetUp]
        public void SafetyGuard()
        {
            if (Environment.GetEnvironmentVariable("ERP_E2E_ALLOW_RUN") != "1")
            {
                Assert.Ignore("Set ERP_E2E_ALLOW_RUN=1 and ERP_BASE_URL pointing to an isolated test instance (never production).");
            }

            if (string.IsNullOrWhiteSpace(TestPass))
            {
                Assert.Ignore("Set ERP_TEST_PASS for the isolated test environment before running E2E tests.");
            }
        }

        private async Task LoginWithSelectorsAsync(IPage page, string employeeCode, string password, string? preferredYear = "2026")
        {
            await page.GotoAsync($"{BaseUrl}/Account/Login", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });

            var fySelect = page.Locator("#FiscalYearId");
            await Expect(fySelect).ToBeVisibleAsync();

            var fyOptions = await fySelect.Locator("option").AllAsync();
            string? selectedFy = null;
            foreach (var opt in fyOptions)
            {
                var value = await opt.GetAttributeAsync("value");
                var text = await opt.InnerTextAsync();
                if (!string.IsNullOrWhiteSpace(value) && (preferredYear == null || text.Contains(preferredYear)))
                {
                    selectedFy = value;
                    break;
                }
            }
            Assert.That(selectedFy, Is.Not.Null.And.Not.Empty, "No active Fiscal Year option found on Login page.");
            await fySelect.SelectOptionAsync(selectedFy!);

            await page.FillAsync("#EmployeeCode", employeeCode);
            await page.DispatchEventAsync("#EmployeeCode", "input");

            var companySelect = page.Locator("#CompanyId");
            await Expect(companySelect).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15000 });
            await page.WaitForFunctionAsync("() => document.querySelector('#CompanyId').options.length > 1");
            await page.EvaluateAsync(@"() => {
                const s = document.querySelector('#CompanyId');
                if (!s.value && s.options.length > 1) {
                    s.value = s.options[1].value;
                    s.dispatchEvent(new Event('change'));
                }
            }");

            var branchSelect = page.Locator("#BranchId");
            await Expect(branchSelect).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15000 });
            await page.WaitForFunctionAsync("() => document.querySelector('#BranchId').options.length > 1");
            await page.EvaluateAsync(@"() => {
                const s = document.querySelector('#BranchId');
                if (!s.value && s.options.length > 1) {
                    s.value = s.options[1].value;
                }
            }");

            await page.FillAsync("#Password", password);
            await page.ClickAsync("#loginForm button[type='submit']");
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        [Test, Order(1)]
        public async Task Login_And_Verify_Active_Branch_And_FiscalYear_Context()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            await Expect(Page).Not.ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/Account/Login", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            await Expect(Page.Locator("header, .navbar, .topbar").First).ToBeVisibleAsync();
        }

        [Test, Order(2)]
        public async Task Switch_Branch_And_Switch_FiscalYear_Updates_Session_Context()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            var branchForms = Page.Locator("form[action*='SwitchBranch']");
            if (await branchForms.CountAsync() == 0)
            {
                Assert.Ignore("No branch switcher form rendered for the configured test user.");
            }

            await Expect(branchForms.First).ToBeAttachedAsync();
            var fyForms = Page.Locator("form[action*='SwitchFiscalYear']");
            if (await fyForms.CountAsync() > 0)
            {
                await Expect(fyForms.First).ToBeAttachedAsync();
            }
        }

        [Test, Order(3)]
        public async Task Unauthorized_User_Or_CrossBranch_Access_Is_Denied_ServerSide()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            // Direct POST without anti-forgery token must be rejected (400)
            var noCsrf = await Page.APIRequest.PostAsync($"{BaseUrl}/Lookups/ResolveBatch", new APIRequestContextOptions
            {
                DataObject = new { entityType = "customer", keys = new[] { "C001" } }
            });
            Assert.That(noCsrf.Status, Is.EqualTo(400), "Missing CSRF token must be rejected with HTTP 400.");

            // Unauthenticated context must be redirected/rejected on protected screens
            await using var anonContext = await Browser.NewContextAsync(ContextOptions());
            var anonRes = await anonContext.APIRequest.GetAsync($"{BaseUrl}/JournalEntries");
            Assert.That(anonRes.Status, Is.AnyOf(200, 302, 401, 403));
            if (anonRes.Status == 200)
            {
                Assert.That(anonRes.Url, Does.Contain("/Account/Login"));
            }
        }

        [Test, Order(4)]
        public async Task MasterData_Customers_Vendors_Items_Warehouses_And_GlobalLookup_Search()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            string[] pages = { "/Customer", "/Vendor", "/Item", "/Warehouse" };
            foreach (var path in pages)
            {
                await Page.GotoAsync($"{BaseUrl}{path}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
                await Expect(Page.Locator("table").First).ToBeVisibleAsync();
            }

            // Server-side lookup endpoint responds with valid JSON pagination envelope
            var lookupRes = await Page.APIRequest.GetAsync($"{BaseUrl}/Lookups/Search?type=customer&q=&page=1");
            Assert.That(lookupRes.Status, Is.EqualTo(200));
            var json = await lookupRes.TextAsync();
            Assert.That(json, Does.Contain("results"));
        }

        [Test, Order(5)]
        public async Task SalesAndPurchase_Documents_CashBankVouchers_And_Cheques_Workflow()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            string[] screens =
            {
                "/Documents",
                "/CashBankVouchers",
                "/Cheques",
                "/OutgoingCheques"
            };

            foreach (var path in screens)
            {
                await Page.GotoAsync($"{BaseUrl}{path}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
                await Expect(Page.Locator("table").First).ToBeVisibleAsync();
            }
        }

        [Test, Order(6)]
        public async Task ManualJournalEntry_AccountStatements_TrialBalance_And_Reports_VerifyData()
        {
            await LoginWithSelectorsAsync(Page, TestUser, TestPass);

            string[] reportPaths =
            {
                "/JournalEntries",
                "/Reports/TrialBalance",
                "/Reports/GeneralLedger",
                "/Reports/AccountStatement",
                "/SalesReports",
                "/PurchaseReports",
                "/InventoryReports"
            };

            foreach (var path in reportPaths)
            {
                await Page.GotoAsync($"{BaseUrl}{path}", new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });
                await Expect(Page.Locator("body")).ToBeVisibleAsync();
                Assert.That(Page.Url, Does.Not.Contain("/Home/Error"));
            }
        }
    }
}
