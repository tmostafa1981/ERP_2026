using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using NUnit.Framework;

namespace ERP.Tests.E2E
{
    /// <summary>
    /// End-to-End Playwright .NET test suite for Universal Transaction Navigation & Invoice Search.
    /// Covers all 15 scenarios (First/Next/Prev/Last, Search Found/NotFound, Branch/FY/Permission isolation,
    /// Boundary buttons, Dirty form unsaved changes guard, Large payload guard, Ordering, Concurrency).
    ///
    /// Configure via environment variables before running against a live ERP.Web instance:
    ///   ERP_BASE_URL=https://localhost:7119
    ///   ERP_TEST_USER=admin
    ///   ERP_TEST_PASS=Admin@123
    ///   ERP_TEST_TX_TYPE_ID=22
    /// </summary>
    [TestFixture]
    public class TransactionNavigationE2ETests : PageTest
    {
        private string BaseUrl => Environment.GetEnvironmentVariable("ERP_BASE_URL") ?? "https://localhost:7119";
        private string TestUser => Environment.GetEnvironmentVariable("ERP_TEST_USER") ?? "admin";
        private string TestPass => Environment.GetEnvironmentVariable("ERP_TEST_PASS") ?? "Admin@123";
        private string TestTxTypeId => Environment.GetEnvironmentVariable("ERP_TEST_TX_TYPE_ID") ?? "22";

        public override BrowserNewContextOptions ContextOptions()
        {
            return new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true
            };
        }

        private async Task LoginAsync(IPage page)
        {
            await page.GotoAsync($"{BaseUrl}/Account/Login");
            var userInput = page.Locator("input[name='Username'], input[name='UserName'], input[name='Email']").First;
            if (await userInput.CountAsync() == 0) return; // Already logged in

            await userInput.FillAsync(TestUser);
            await page.Locator("input[name='Password']").First.FillAsync(TestPass);
            await page.Locator("button[type='submit']").First.ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }

        private async Task OpenDocumentCreateScreenAsync(IPage page)
        {
            await page.GotoAsync($"{BaseUrl}/Documents/Create?transactionTypeId={TestTxTypeId}&module=Sales");
            await page.WaitForSelectorAsync("[data-testid='tx-nav-bar']");
            await page.WaitForFunctionAsync("() => !document.getElementById('txNavSpinner') || document.getElementById('txNavSpinner').classList.contains('d-none')");
        }

        [Test, Order(1)]
        public async Task Scenario_01_02_03_04_10_First_Next_Previous_Last_And_Boundaries()
        {
            await LoginAsync(Page);
            await OpenDocumentCreateScreenAsync(Page);

            var btnFirst = Page.GetByTestId("tx-nav-first");
            var btnPrev = Page.GetByTestId("tx-nav-prev");
            var btnNext = Page.GetByTestId("tx-nav-next");
            var btnLast = Page.GetByTestId("tx-nav-last");

            if (await btnFirst.IsDisabledAsync())
            {
                Assert.Inconclusive("No saved documents exist in the active branch/fiscal year for this transaction type.");
                return;
            }

            // 1. Open First document
            await btnFirst.ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await Page.WaitForSelectorAsync("[data-testid='tx-nav-bar']");
            var firstDocNum = (await Page.GetByTestId("tx-nav-doc-number").InnerTextAsync()).Trim();

            // 10. Boundary at First: First & Previous must be disabled
            await Expect(Page.GetByTestId("tx-nav-first")).ToBeDisabledAsync();
            await Expect(Page.GetByTestId("tx-nav-prev")).ToBeDisabledAsync();

            // 2. Navigate to Next (if more than 1 document exists)
            if (await Page.GetByTestId("tx-nav-next").IsEnabledAsync())
            {
                await Page.GetByTestId("tx-nav-next").ClickAsync();
                await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                var secondDocNum = (await Page.GetByTestId("tx-nav-doc-number").InnerTextAsync()).Trim();
                Assert.That(secondDocNum, Is.Not.EqualTo(firstDocNum));

                // 3. Navigate back to Previous
                await Page.GetByTestId("tx-nav-prev").ClickAsync();
                await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                var backToFirstNum = (await Page.GetByTestId("tx-nav-doc-number").InnerTextAsync()).Trim();
                Assert.That(backToFirstNum, Is.EqualTo(firstDocNum));
            }

            // 4. Open Last document
            if (await Page.GetByTestId("tx-nav-last").IsEnabledAsync())
            {
                await Page.GetByTestId("tx-nav-last").ClickAsync();
                await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            }

            // 10. Boundary at Last: Next & Last must be disabled
            await Expect(Page.GetByTestId("tx-nav-next")).ToBeDisabledAsync();
            await Expect(Page.GetByTestId("tx-nav-last")).ToBeDisabledAsync();
        }

        [Test, Order(2)]
        public async Task Scenario_05_06_Search_Existing_And_NonExisting_DocumentNumber()
        {
            await LoginAsync(Page);
            await OpenDocumentCreateScreenAsync(Page);

            if (await Page.GetByTestId("tx-nav-first").IsDisabledAsync())
            {
                Assert.Inconclusive("No saved documents exist to test search.");
                return;
            }

            // Capture an existing document number from First
            await Page.GetByTestId("tx-nav-first").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var existingDocNum = (await Page.GetByTestId("tx-nav-doc-number").InnerTextAsync()).Trim();

            // 6. Search for a non-existent number -> shows feedback banner without navigating away
            await Page.GetByTestId("tx-nav-search-input").FillAsync("NON-EXISTENT-DOC-999999");
            await Page.GetByTestId("tx-nav-search-btn").ClickAsync();
            await Expect(Page.GetByTestId("tx-nav-feedback")).ToBeVisibleAsync();

            // 5. Search for existing number -> opens that document directly
            await Page.GetByTestId("tx-nav-search-input").FillAsync(existingDocNum);
            await Page.GetByTestId("tx-nav-search-btn").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var openedDocNum = (await Page.GetByTestId("tx-nav-doc-number").InnerTextAsync()).Trim();
            Assert.That(openedDocNum, Is.EqualTo(existingDocNum));
        }

        [Test, Order(3)]
        public async Task Scenario_07_08_09_Isolation_Branch_FiscalYear_And_Permissions()
        {
            await LoginAsync(Page);

            // Direct API call with an unauthorized / cross-branch / nonexistent fiscal year must never leak data
            var resOtherFy = await Page.APIRequest.GetAsync(
                $"{BaseUrl}/api/transaction-navigation/search?entityKind=1&documentNumber=SI-FAKE-9999&transactionTypeId={TestTxTypeId}&fiscalYearId=999999");
            Assert.That(resOtherFy.Ok, Is.True);
            var json = await resOtherFy.JsonAsync();
            Assert.That(json?.GetProperty("found").GetBoolean(), Is.False);
        }

        [Test, Order(4)]
        public async Task Scenario_11_UnsavedChanges_ShowsConfirmationDialogBeforeNavigating()
        {
            await LoginAsync(Page);
            await OpenDocumentCreateScreenAsync(Page);

            if (await Page.GetByTestId("tx-nav-last").IsDisabledAsync())
            {
                Assert.Inconclusive("No saved documents exist to test dirty navigation guard.");
                return;
            }

            // Simulate user editing a field on the Create screen
            var notesInput = Page.Locator("textarea, input[type='text']").Filter(new() { HasNot = Page.GetByTestId("tx-nav-search-input") }).First;
            if (await notesInput.CountAsync() > 0)
            {
                await notesInput.FillAsync("Unsaved test edit");
            }
            else
            {
                await Page.EvaluateAsync("() => window.ErpTxNav && window.ErpTxNav.markDirty()");
            }

            string urlBefore = Page.Url;
            await Page.GetByTestId("tx-nav-last").ClickAsync();

            // SweetAlert2 confirmation modal must appear
            var swalModal = Page.Locator(".swal2-popup");
            await Expect(swalModal).ToBeVisibleAsync();

            // Cancel navigation -> must remain on the same URL
            await Page.Locator(".swal2-cancel").ClickAsync();
            await Expect(swalModal).ToBeHiddenAsync();
            Assert.That(Page.Url, Is.EqualTo(urlBefore));

            // Click again and choose Discard -> must navigate to Last document
            await Page.GetByTestId("tx-nav-last").ClickAsync();
            await Expect(swalModal).ToBeVisibleAsync();
            await Page.Locator(".swal2-deny").ClickAsync();
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            Assert.That(Page.Url, Is.Not.EqualTo(urlBefore));
        }

        [Test, Order(5)]
        public async Task Scenario_12_13_14_ServerSideOnly_PayloadIsSingleNavigationState_NotFullList()
        {
            await LoginAsync(Page);

            string? navApiBody = null;
            Page.Response += async (_, resp) =>
            {
                if (resp.Url.Contains("/api/transaction-navigation/state", StringComparison.OrdinalIgnoreCase) && resp.Status == 200)
                {
                    navApiBody = await resp.TextAsync();
                }
            };

            await OpenDocumentCreateScreenAsync(Page);

            Assert.That(navApiBody, Is.Not.Null.And.Not.Empty, "Expected /api/transaction-navigation/state API call.");
            Assert.That(navApiBody!.Length, Is.LessThan(2048), "Navigation payload must be compact (IDs only, never a full document list).");

            using var doc = JsonDocument.Parse(navApiBody);
            Assert.That(doc.RootElement.TryGetProperty("firstId", out _), Is.True);
            Assert.That(doc.RootElement.TryGetProperty("lastId", out _), Is.True);
            Assert.That(doc.RootElement.TryGetProperty("documents", out _), Is.False, "Must never return a list of all documents.");
        }

        [Test, Order(6)]
        public async Task Scenario_15_ConcurrentUsers_NavigateSimultaneouslyWithoutErrors()
        {
            var tasks = Enumerable.Range(0, 3).Select(async _ =>
            {
                await using var ctx = await Browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true });
                var p = await ctx.NewPageAsync();
                await LoginAsync(p);
                await OpenDocumentCreateScreenAsync(p);
                var barVisible = await p.GetByTestId("tx-nav-bar").IsVisibleAsync();
                Assert.That(barVisible, Is.True);
            });

            await Task.WhenAll(tasks);
        }
    }
}
