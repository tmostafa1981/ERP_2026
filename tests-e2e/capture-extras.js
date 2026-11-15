const { chromium } = require('playwright');
const path = require('path');
const fs = require('fs');

const BASE_URL = 'https://localhost:7119';
const OUT_DIR = path.join(__dirname, 'manual-screenshots');

async function sleep(ms) {
    return new Promise(r => setTimeout(r, ms));
}

async function snap(page, filename, fullPage = false) {
    const filePath = path.join(OUT_DIR, filename);
    await page.screenshot({ path: filePath, fullPage });
    console.log(`Saved: ${filename}`);
}

(async () => {
    const browser = await chromium.launch({ channel: 'msedge', headless: true });
    const context = await browser.newContext({
        ignoreHTTPSErrors: true,
        viewport: { width: 1440, height: 920 }
    });
    const page = await context.newPage();

    try {
        await page.goto(`${BASE_URL}/Account/Login`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#FiscalYearId');
        await page.selectOption('#FiscalYearId', '1');
        await page.fill('#EmployeeCode', 'admin');
        await page.dispatchEvent('#EmployeeCode', 'input');

        await page.waitForFunction(() => {
            const el = document.querySelector('#CompanyId');
            return el && !el.disabled && el.options.length > 1;
        }, { timeout: 15000 });
        const companyVal = await page.evaluate(() => document.querySelector('#CompanyId').options[1].value);
        await page.selectOption('#CompanyId', companyVal);
        await page.dispatchEvent('#CompanyId', 'change');

        await page.waitForFunction(() => {
            const el = document.querySelector('#BranchId');
            return el && !el.disabled && el.options.length > 1;
        }, { timeout: 15000 });

        const branchOptions = await page.evaluate(() => {
            const el = document.querySelector('#BranchId');
            return Array.from(el.options).filter(o => o.value && o.value.trim() !== '').map(o => ({ value: o.value, text: o.text }));
        });
        const b001 = branchOptions.find(b => b.text.includes('B001')) || branchOptions[0];
        await page.selectOption('#BranchId', b001.value);
        await page.fill('#Password', '123456');

        await Promise.all([
            page.waitForNavigation({ waitUntil: 'domcontentloaded', timeout: 20000 }),
            page.click('#loginForm button[type="submit"]')
        ]);

        // 1. Purchase Invoice (transactionTypeId=6) with Serialized Sewing Machine (ماكينة CC)
        await page.goto(`${BASE_URL}/Documents/Create?module=Purchase&transactionTypeId=6`, { waitUntil: 'networkidle' });
        await sleep(1000);
        // Select USD Vendor or EGP Vendor
        const partySelect = page.locator('#Header_PartyId');
        if (await partySelect.count() > 0) {
            const opts = await partySelect.locator('option').all();
            for (const o of opts) {
                const txt = await o.textContent();
                if (txt && txt.includes('تامر مصطفي')) {
                    const val = await o.getAttribute('value');
                    await partySelect.selectOption(val);
                    break;
                }
            }
            await sleep(800);
        }
        const whSelect = page.locator('#Header_WarehouseId');
        if (await whSelect.count() > 0) {
            const opts = await whSelect.locator('option').all();
            if (opts.length > 1) {
                const val = await opts[1].getAttribute('value');
                if (val) await whSelect.selectOption(val);
            }
            await sleep(500);
        }
        const notesInput = page.locator('#Header_Notes');
        if (await notesInput.count() > 0) {
            await notesInput.fill('فاتورة استيراد ماكينات خياطة صناعية بالسيريال نمبر - عملة دولار أمريكي USD');
        }

        // Fill line 1 with ماكينة CC (Serialized)
        const itemInput = page.locator('.item-search-input').first();
        if (await itemInput.count() > 0) {
            await itemInput.click();
            await itemInput.fill('ماكينة CC');
            await sleep(1000);
            const dropdownItem = page.locator('.item-search-results .dropdown-item, .autocomplete-suggestions div, .list-group-item').first();
            if (await dropdownItem.isVisible().catch(() => false)) {
                await dropdownItem.click();
                await sleep(800);
            }
            const qtyInput = page.locator('.line-qty').first();
            if (await qtyInput.count() > 0) {
                await qtyInput.fill('2');
                await qtyInput.dispatchEvent('change');
            }
            const priceInput = page.locator('.line-price').first();
            if (await priceInput.count() > 0) {
                await priceInput.fill('1000');
                await priceInput.dispatchEvent('change');
            }
            await sleep(600);

            // Click serial button
            const serialBtn = page.locator('.btn-serials').first();
            if (await serialBtn.isVisible().catch(() => false)) {
                await serialBtn.click();
                await sleep(800);
                const bulkText = page.locator('#bulkSerialsInput, #serialsModal textarea').first();
                if (await bulkText.isVisible().catch(() => false)) {
                    const ts = Date.now().toString().slice(-4);
                    await bulkText.fill(`JUKI-DDL9000-${ts}-01\nJUKI-DDL9000-${ts}-02`);
                    await sleep(400);
                }
                await snap(page, '25_purchase_serials_modal.png');
                const confirmSerialBtn = page.locator('#btnSaveSerials, #serialsModal .btn-primary').first();
                if (await confirmSerialBtn.isVisible().catch(() => false)) {
                    await confirmSerialBtn.click();
                    await sleep(600);
                } else {
                    await page.keyboard.press('Escape');
                    await sleep(400);
                }
            }
        }
        await snap(page, '26_purchase_invoice_filled.png');

        // Look at an existing Purchase Document Details
        await page.goto(`${BASE_URL}/Documents?module=2`, { waitUntil: 'networkidle' });
        await sleep(800);
        const pDetailLink = page.locator('table tbody tr a[href*="/Documents/Details"]').first();
        if (await pDetailLink.count() > 0) {
            const href = await pDetailLink.getAttribute('href');
            await page.goto(`${BASE_URL}${href}`, { waitUntil: 'networkidle' });
            await sleep(800);
            await snap(page, '29_purchase_invoice_details.png');
        }

        // 2. Sales Invoice (transactionTypeId=1) with Serialized Sewing Machine (ماكينة CC)
        await page.goto(`${BASE_URL}/Documents/Create?module=Sales&transactionTypeId=1`, { waitUntil: 'networkidle' });
        await sleep(1000);
        const sPartySelect = page.locator('#Header_PartyId');
        if (await sPartySelect.count() > 0) {
            const opts = await sPartySelect.locator('option').all();
            for (const o of opts) {
                const txt = await o.textContent();
                if (txt && txt.includes('كريم')) {
                    const val = await o.getAttribute('value');
                    await sPartySelect.selectOption(val);
                    break;
                }
            }
            await sleep(800);
        }
        const sWhSelect = page.locator('#Header_WarehouseId');
        if (await sWhSelect.count() > 0) {
            const opts = await sWhSelect.locator('option').all();
            if (opts.length > 1) {
                const val = await opts[1].getAttribute('value');
                if (val) await sWhSelect.selectOption(val);
            }
            await sleep(500);
        }
        const sNotesInput = page.locator('#Header_Notes');
        if (await sNotesInput.count() > 0) {
            await sNotesInput.fill('فاتورة بيع ماكينات خياطة صناعية وقطع غيار بالضمان والسيريال نمبر');
        }

        const sItemInput = page.locator('.item-search-input').first();
        if (await sItemInput.count() > 0) {
            await sItemInput.click();
            await sItemInput.fill('ماكينة CC');
            await sleep(1000);
            const dropdownItem = page.locator('.item-search-results .dropdown-item, .autocomplete-suggestions div, .list-group-item').first();
            if (await dropdownItem.isVisible().catch(() => false)) {
                await dropdownItem.click();
                await sleep(1000);
            }
            const qtyInput = page.locator('.line-qty').first();
            if (await qtyInput.count() > 0) {
                await qtyInput.fill('1');
                await qtyInput.dispatchEvent('change');
            }
            const priceInput = page.locator('.line-price').first();
            if (await priceInput.count() > 0) {
                await priceInput.fill('68500');
                await priceInput.dispatchEvent('change');
            }
            await sleep(600);

            const issueSerialBtn = page.locator('.btn-issue-serials, .btn-serials').first();
            if (await issueSerialBtn.isVisible().catch(() => false)) {
                await issueSerialBtn.click();
                await sleep(1000);
                const firstAvailSerial = page.locator('#issueSerialsModal input[type="checkbox"], #serialsModal input[type="checkbox"], .serial-checkbox').first();
                if (await firstAvailSerial.isVisible().catch(() => false)) {
                    await firstAvailSerial.check();
                    await sleep(400);
                }
                await snap(page, '30_sales_issue_serials_modal.png');
                const confirmIssueBtn = page.locator('#btnConfirmIssueSerials, #issueSerialsModal .btn-primary, #btnSaveSerials').first();
                if (await confirmIssueBtn.isVisible().catch(() => false)) {
                    await confirmIssueBtn.click();
                    await sleep(600);
                } else {
                    await page.keyboard.press('Escape');
                    await sleep(400);
                }
            }
        }
        await snap(page, '31_sales_invoice_filled.png');

        // Look at an existing Sales Document Details
        await page.goto(`${BASE_URL}/Documents?module=1`, { waitUntil: 'networkidle' });
        await sleep(800);
        const sDetailLink = page.locator('table tbody tr a[href*="/Documents/Details"]').first();
        if (await sDetailLink.count() > 0) {
            const href = await sDetailLink.getAttribute('href');
            await page.goto(`${BASE_URL}${href}`, { waitUntil: 'networkidle' });
            await sleep(800);
            await snap(page, '34_sales_invoice_details.png');
        }

        // 3. Vendor Statement in USD
        await page.goto(`${BASE_URL}/Reports/VendorStatement`, { waitUntil: 'networkidle' });
        await sleep(800);
        const vSel = page.locator('select[name="vendorId"], #vendorId').first();
        if (await vSel.count() > 0) {
            const opts = await vSel.locator('option').all();
            for (const o of opts) {
                const txt = await o.textContent();
                if (txt && txt.includes('تامر مصطفي')) {
                    const val = await o.getAttribute('value');
                    await vSel.selectOption(val);
                    break;
                }
            }
            const btnRun = page.locator('button[type="submit"], #btnSearch, #btnRun').first();
            if (await btnRun.count() > 0) {
                await btnRun.click();
                await sleep(1200);
            }
        }
        await snap(page, '50_report_vendor_statement.png');

        // 4. Sales Summary Report with filter submit
        await page.goto(`${BASE_URL}/SalesReports`, { waitUntil: 'networkidle' });
        await sleep(600);
        const btnSalesSearch = page.locator('button[type="submit"], #btnSearch').first();
        if (await btnSalesSearch.count() > 0) {
            await btnSalesSearch.click();
            await sleep(1000);
        }
        await snap(page, '54_sales_summary_report.png');

        // 5. Inventory Stock Balances Report with filter submit
        await page.goto(`${BASE_URL}/InventoryReports/StockBalances`, { waitUntil: 'networkidle' });
        await sleep(600);
        const btnStockSearch = page.locator('button[type="submit"], #btnSearch').first();
        if (await btnStockSearch.count() > 0) {
            await btnStockSearch.click();
            await sleep(1000);
        }
        await snap(page, '56_inventory_stock_balances_report.png');

        // 6. Inventory Serials Report with filter submit
        await page.goto(`${BASE_URL}/InventoryReports/SerialNumbers`, { waitUntil: 'networkidle' });
        await sleep(600);
        const btnSerialSearch = page.locator('button[type="submit"], #btnSearch').first();
        if (await btnSerialSearch.count() > 0) {
            await btnSerialSearch.click();
            await sleep(1000);
        }
        await snap(page, '57_inventory_serials_report.png');

        console.log('EXTRA SCREENSHOTS COMPLETED!');
    } catch (err) {
        console.error('Error:', err);
    } finally {
        await browser.close();
    }
})();
