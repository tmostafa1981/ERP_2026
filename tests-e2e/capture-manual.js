/**
 * Comprehensive E2E Data Seeding & Screenshot Capture Script
 * For ERP 2026 User Manual (Sewing Machines & Spare Parts - EGP & USD)
 */
const { chromium } = require('playwright');
const path = require('path');
const fs = require('fs');

const baseUrl = process.env.BASE_URL || 'https://localhost:7119';
const outDir = path.join(__dirname, 'manual-screenshots');

if (!fs.existsSync(outDir)) {
    fs.mkdirSync(outDir, { recursive: true });
}

async function shot(page, name, fullPage = false) {
    const filePath = path.join(outDir, `${name}.png`);
    await page.waitForTimeout(600);
    await page.screenshot({ path: filePath, fullPage });
    console.log(`📸 Captured: ${name}.png`);
    return filePath;
}

(async () => {
    let browser;
    const summaryData = {};
    try {
        console.log('🚀 Starting Manual Capture & Seeding Script...');
        browser = await chromium.launch({
            channel: 'msedge',
            headless: true
        });

        const context = await browser.newContext({
            ignoreHTTPSErrors: true,
            viewport: { width: 1440, height: 920 },
            locale: 'ar-EG'
        });
        const page = await context.newPage();

        // 1. Login Page
        console.log('1. Navigating to Login...');
        await page.goto(`${baseUrl}/Account/Login`, { waitUntil: 'domcontentloaded' });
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

        await shot(page, '01_login');

        await Promise.all([
            page.waitForNavigation({ waitUntil: 'domcontentloaded', timeout: 20000 }),
            page.click('#loginForm button[type="submit"]')
        ]);

        // 2. Dashboard
        console.log('2. Capturing Dashboard...');
        await shot(page, '02_dashboard');

        // 3. Organization: Company, Branch, FiscalYear
        console.log('3. Capturing Organization & Master Data...');
        await page.goto(`${baseUrl}/Company`, { waitUntil: 'domcontentloaded' });
        await shot(page, '03_companies');

        await page.goto(`${baseUrl}/Branch`, { waitUntil: 'domcontentloaded' });
        await shot(page, '04_branches');

        await page.goto(`${baseUrl}/FiscalYear`, { waitUntil: 'domcontentloaded' });
        await shot(page, '05_fiscal_years');

        // 4. Currencies & Exchange Rates
        await page.goto(`${baseUrl}/Currency`, { waitUntil: 'domcontentloaded' });
        await shot(page, '06_currencies');

        // Inspect currencies to find EGP and USD IDs
        const currenciesInfo = await page.evaluate(async () => {
            const res = await fetch('/api/lookup/currency?q=');
            return await res.json();
        });
        console.log('Currencies lookup:', JSON.stringify(currenciesInfo));

        await page.goto(`${baseUrl}/CurrencyRates`, { waitUntil: 'domcontentloaded' });
        await shot(page, '07_currency_rates_list');

        // Open create rate modal and ensure USD rate = 50.0000 for today
        const todayStr = new Date().toISOString().split('T')[0];
        await page.evaluate(() => { if (typeof openCreateModal === 'function') openCreateModal(); });
        await page.waitForTimeout(500);

        const usdOptionVal = await page.evaluate(() => {
            const sel = document.getElementById('rateCurrencyId');
            if (!sel) return null;
            const opt = Array.from(sel.options).find(o => o.text.includes('USD') || o.text.includes('دولار'));
            return opt ? opt.value : (sel.options.length > 1 ? sel.options[1].value : null);
        });

        if (usdOptionVal) {
            await page.selectOption('#rateCurrencyId', usdOptionVal);
            await page.fill('#rateDate', todayStr);
            await page.fill('#rateExchangeRate', '50.0000');
            await page.fill('#rateNotes', 'سعر صرف الدولار الرسمي المعتمد لمعاملات استيراد وتجارة ماكينات الخياطة');
            await shot(page, '08_currency_rate_modal');

            // Save rate via form submit
            await page.click('#btnSaveRate');
            await page.waitForTimeout(1500);
            await page.goto(`${baseUrl}/CurrencyRates`, { waitUntil: 'domcontentloaded' });
            await shot(page, '08b_currency_rates_updated');
        }

        // 5. Chart of Accounts (Tree & Table)
        console.log('5. Capturing Chart of Accounts...');
        await page.goto(`${baseUrl}/Accounts/Tree`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '09_coa_tree');

        await page.goto(`${baseUrl}/Accounts`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '10_coa_table');

        // 6. Warehouses, Units, ItemGroups, Items
        console.log('6. Capturing Warehouses, Units, ItemGroups, Items...');
        await page.goto(`${baseUrl}/Warehouse`, { waitUntil: 'domcontentloaded' });
        await shot(page, '11_warehouses');

        await page.goto(`${baseUrl}/Unit`, { waitUntil: 'domcontentloaded' });
        await shot(page, '12_units');

        await page.goto(`${baseUrl}/ItemGroup`, { waitUntil: 'domcontentloaded' });
        await shot(page, '13_item_groups');

        await page.goto(`${baseUrl}/Item`, { waitUntil: 'domcontentloaded' });
        await shot(page, '14_items_list');

        // Open Create Item Modal to show how to add a Sewing Machine (Serialized) & Spare Parts
        const addItemBtn = page.locator('button[data-bs-target="#createItemModal"]');
        if (await addItemBtn.count() > 0) {
            await addItemBtn.click();
            await page.waitForTimeout(800);
            await page.fill('#createItemModal input[name="NameAr"]', 'ماكينة خياطة صناعية جوكي كمبيوتر كامل DDL-9000C');
            await page.fill('#createItemModal input[name="NameEn"]', 'Juki Industrial Sewing Machine DDL-9000C');
            await page.fill('#createItemModal input[name="Barcode"]', '622100900001');
            await page.fill('#createItemModal input[name="StorageLocation"]', 'ممر A - رف الماكينات الصناعية 1');
            await page.selectOption('#createItemModal select[name="TrackingType"]', '1'); // Serial Number
            await page.fill('#createItemModal input[name="salesPrice"]', '26000.00');
            await page.fill('#createItemModal input[name="purchasePrice"]', '20000.00');
            await shot(page, '15_item_create_modal');
            await page.click('#createItemModal button[data-bs-dismiss="modal"]');
            await page.waitForTimeout(500);
        }

        // 7. Customers & Multi-Currency Customer Creation
        console.log('7. Capturing Customers...');
        await page.goto(`${baseUrl}/CustomerCategory`, { waitUntil: 'domcontentloaded' });
        await shot(page, '16_customer_categories');

        await page.goto(`${baseUrl}/Customer`, { waitUntil: 'domcontentloaded' });
        await shot(page, '17_customers_list');

        const addCustBtn = page.locator('button[data-bs-target="#createCustomerModal"]');
        if (await addCustBtn.count() > 0) {
            await addCustBtn.click();
            await page.waitForTimeout(800);
            await page.fill('#createCustNameAr', 'مصنع النور للملابس الجاهزة والتريكو');
            await page.fill('#createCustNameEn', 'Al-Noor Ready Garments Factory');
            await page.dispatchEvent('#createCustNameAr', 'input');
            await page.fill('#createCustomerModal input[name="TaxNumber"]', '412-889-301');
            await page.fill('#createCustomerModal input[name="CommercialRegister"]', '984512');
            await page.fill('#createCustomerModal input[name="Mobile"]', '01005558899');
            await page.fill('#createCustomerModal input[name="Address"]', 'المنطقة الصناعية الثالثة - العاشر من رمضان');

            // Check EGP and USD checkboxes in multi-currency section
            await page.evaluate(() => {
                const chks = document.querySelectorAll('.cust-multi-curr-chk');
                chks.forEach(c => {
                    const code = c.getAttribute('data-code');
                    if (code === 'EGP' || code === 'USD') {
                        c.checked = true;
                        c.dispatchEvent(new Event('change'));
                    }
                });
                if (typeof updateMultiCurrencyNamePreview === 'function') updateMultiCurrencyNamePreview();
            });
            await page.waitForTimeout(500);
            await shot(page, '18_customer_create_multicurrency_modal');
            await page.click('#createCustomerModal button[data-bs-dismiss="modal"]');
            await page.waitForTimeout(500);
        }

        // 8. Vendors
        console.log('8. Capturing Vendors...');
        await page.goto(`${baseUrl}/VendorCategory`, { waitUntil: 'domcontentloaded' });
        await shot(page, '19_vendor_categories');

        await page.goto(`${baseUrl}/Vendor`, { waitUntil: 'domcontentloaded' });
        await shot(page, '20_vendors_list');

        const addVendorBtn = page.locator('button[data-bs-target="#createVendorModal"]');
        if (await addVendorBtn.count() > 0) {
            await addVendorBtn.click();
            await page.waitForTimeout(800);
            await page.fill('#createVendorModal input[name="NameAr"]', 'شركة جاك العالمية لماكينات الخياطة (استيراد دولار)');
            await page.fill('#createVendorModal input[name="NameEn"]', 'Jack International Sewing Machines Co. (USD)');
            await page.fill('#createVendorModal input[name="TaxNumber"]', '510-224-900');
            await page.fill('#createVendorModal input[name="Mobile"]', '01223344556');
            await page.fill('#createVendorModal input[name="Address"]', 'المنطقة الحرة - ميناء الإسكندرية / شنغهاي');
            await shot(page, '21_vendor_create_modal');
            await page.click('#createVendorModal button[data-bs-dismiss="modal"]');
            await page.waitForTimeout(500);
        }

        // 9. Transaction Types Configuration
        console.log('9. Capturing Transaction Types & Settings...');
        await page.goto(`${baseUrl}/TransactionTypes`, { waitUntil: 'domcontentloaded' });
        await shot(page, '22_transaction_types');

        await page.goto(`${baseUrl}/DocumentAdjustments`, { waitUntil: 'domcontentloaded' });
        await shot(page, '23_document_adjustments');

        // 10. Purchases (EGP Local Purchase & USD Foreign Import Purchase with Serials)
        console.log('10. Creating & Capturing Purchase Invoices...');
        await page.goto(`${baseUrl}/Documents/Create?module=2`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#docApp', { timeout: 15000 });
        await page.waitForTimeout(800);

        // Inspect Vue data in Documents/Create
        const docSetupInfo = await page.evaluate(() => {
            return {
                url: window.location.href,
                title: document.title
            };
        });
        console.log('Purchase Create loaded:', docSetupInfo);

        // Select Vendor 1
        const vendorSelect = page.locator('select').filter({ hasText: 'المورد' });
        if (await vendorSelect.count() > 0) {
            await vendorSelect.selectOption({ index: 1 });
            await vendorSelect.dispatchEvent('change');
            await page.waitForTimeout(500);
        }

        // Select Cash Account if visible
        const cashAccSelect = page.locator('select').filter({ hasText: 'حساب السداد' });
        if (await cashAccSelect.count() > 0) {
            await cashAccSelect.selectOption({ index: 1 });
            await cashAccSelect.dispatchEvent('change');
            await page.waitForTimeout(300);
        }

        // Select Warehouse
        const whSelect = page.locator('select').filter({ hasText: 'المستودع' });
        if (await whSelect.count() > 0) {
            await whSelect.selectOption({ index: 1 });
            await whSelect.dispatchEvent('change');
            await page.waitForTimeout(400);
        }

        // Search and Select Item (ماكينة)
        const itemInput = page.locator('tbody tr:first-child input[placeholder*="كود، اسم، أو باركود"]');
        await itemInput.fill('ماكينة');
        await itemInput.dispatchEvent('input');
        await page.waitForSelector('.dropdown-menu.show a.dropdown-item', { timeout: 10000 });
        await shot(page, '24_purchase_item_search_dropdown');
        await page.click('.dropdown-menu.show a.dropdown-item:first-child');
        await page.waitForTimeout(600);

        // Set Quantity = 2, Price = 18000
        const row = page.locator('#docApp tbody tr').first();
        const qtyInput = row.locator('input[type="number"]').nth(0);
        await qtyInput.fill('2');
        await qtyInput.dispatchEvent('input');

        const priceInput = row.locator('input[type="number"]').nth(1);
        await priceInput.fill('18000');
        await priceInput.dispatchEvent('input');
        await page.waitForTimeout(400);

        // Open Serials Modal
        const serialBtn = row.locator('button:has-text("سيريالات")');
        const uniquePrefix = 'JUKI-' + Date.now().toString().slice(-5);
        const sn1 = `${uniquePrefix}-001`;
        const sn2 = `${uniquePrefix}-002`;
        summaryData.serial1 = sn1;
        summaryData.serial2 = sn2;

        if (await serialBtn.count() > 0) {
            await serialBtn.click();
            await page.waitForSelector('#serialsModal.show', { timeout: 5000 });
            await page.fill('#serialInputBox', sn1);
            await page.click('#serialsModal button:has-text("إضافة")');
            await page.waitForTimeout(300);
            await page.fill('#serialInputBox', sn2);
            await page.click('#serialsModal button:has-text("إضافة")');
            await page.waitForTimeout(400);
            await shot(page, '25_purchase_serials_modal');
            await page.click('#serialsModal .btn-close, #serialsModal button:has-text("إغلاق")');
            await page.waitForTimeout(500);
        }

        await shot(page, '26_purchase_invoice_filled');

        // Save Purchase Invoice
        await page.locator('button:has-text("حفظ")').click();
        await page.waitForSelector('.swal2-popup', { timeout: 25000 });
        await shot(page, '27_purchase_invoice_saved_popup');
        await page.click('.swal2-confirm');
        await page.waitForNavigation({ waitUntil: 'domcontentloaded', timeout: 15000 }).catch(() => {});
        await page.waitForTimeout(800);
        await shot(page, '28_purchases_index_list');

        // Click on the first purchase document details
        const firstDocLink = page.locator('table tbody tr:first-child a[href*="/Documents/Details"]').first();
        if (await firstDocLink.count() > 0) {
            await firstDocLink.click();
            await page.waitForLoadState('domcontentloaded');
            await page.waitForTimeout(800);
            await shot(page, '29_purchase_invoice_details');
        }

        // 11. Sales Invoice (with Stock Availability Check, Serial Selection & COGS)
        console.log('11. Creating & Capturing Sales Invoice...');
        await page.goto(`${baseUrl}/Documents/Create?module=1`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#docApp', { timeout: 15000 });
        await page.waitForTimeout(800);

        const custSelect = page.locator('select').filter({ hasText: 'العميل' });
        if (await custSelect.count() > 0) {
            await custSelect.selectOption({ index: 1 });
            await custSelect.dispatchEvent('change');
            await page.waitForTimeout(400);
        }

        const salesCashSelect = page.locator('select').filter({ hasText: 'حساب السداد' });
        if (await salesCashSelect.count() > 0) {
            await salesCashSelect.selectOption({ index: 1 });
            await salesCashSelect.dispatchEvent('change');
            await page.waitForTimeout(300);
        }

        const salesWhSelect = page.locator('select').filter({ hasText: 'المستودع' });
        if (await salesWhSelect.count() > 0) {
            await salesWhSelect.selectOption({ index: 1 });
            await salesWhSelect.dispatchEvent('change');
            await page.waitForTimeout(400);
        }

        const salesItemInput = page.locator('tbody tr:first-child input[placeholder*="كود، اسم، أو باركود"]');
        await salesItemInput.fill('ماكينة');
        await salesItemInput.dispatchEvent('input');
        await page.waitForSelector('.dropdown-menu.show a.dropdown-item', { timeout: 10000 });
        await page.click('.dropdown-menu.show a.dropdown-item:first-child');
        await page.waitForTimeout(800);

        const salesRow = page.locator('#docApp tbody tr').first();
        const salesQtyInput = salesRow.locator('input[type="number"]').nth(0);
        await salesQtyInput.fill('1');
        await salesQtyInput.dispatchEvent('input');

        const salesPriceInput = salesRow.locator('input[type="number"]').nth(1);
        await salesPriceInput.fill('24500');
        await salesPriceInput.dispatchEvent('input');
        await page.waitForTimeout(600);

        // Open Serials Modal in Issue Mode
        const issueSerialBtn = salesRow.locator('.btn-open-serials');
        if (await issueSerialBtn.count() > 0) {
            await issueSerialBtn.click();
            await page.waitForSelector('#serialsModal.show', { timeout: 5000 });
            await page.waitForTimeout(1000);
            // Select the serial we just received (or first available)
            const targetRow = page.locator(`#availableSerialsTable tbody tr:has-text("${sn1}")`);
            if (await targetRow.count() > 0) {
                await targetRow.click();
            } else {
                const firstAvail = page.locator('#availableSerialsTable tbody tr.available-serial-row').first();
                if (await firstAvail.count() > 0) await firstAvail.click();
            }
            await page.waitForTimeout(400);
            await shot(page, '30_sales_issue_serials_modal');
            await page.click('#btnCloseSerialsModal');
            await page.waitForTimeout(500);
        }

        await shot(page, '31_sales_invoice_filled');

        // Save Sales Invoice
        await page.locator('button.btn-success:has-text("حفظ")').click();
        await page.waitForSelector('.swal2-popup', { timeout: 25000 });
        await shot(page, '32_sales_invoice_saved_popup');
        await page.click('.swal2-confirm');
        await page.waitForNavigation({ waitUntil: 'domcontentloaded', timeout: 15000 }).catch(() => {});
        await page.waitForTimeout(800);
        await shot(page, '33_sales_index_list');

        const firstSalesLink = page.locator('table tbody tr:first-child a[href*="/Documents/Details"]').first();
        if (await firstSalesLink.count() > 0) {
            await firstSalesLink.click();
            await page.waitForLoadState('domcontentloaded');
            await page.waitForTimeout(800);
            await shot(page, '34_sales_invoice_details');
        }

        // 12. Cash & Bank Vouchers (Receipt & Payment in EGP & USD + Cheque)
        console.log('12. Capturing Cash & Bank Vouchers...');
        await page.goto(`${baseUrl}/CashBankVouchers`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '35_vouchers_list');

        // Receipt Voucher Create
        await page.goto(`${baseUrl}/CashBankVouchers/Create?type=Receipt`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#voucherApp', { timeout: 15000 });
        await page.waitForTimeout(800);

        // Select Cash/Bank account
        const vCashSelect = page.locator('#voucherApp select').first();
        if (await vCashSelect.count() > 0) {
            await vCashSelect.selectOption({ index: 1 });
            await vCashSelect.dispatchEvent('change');
        }
        await page.fill('#voucherApp input[placeholder*="ملاحظات أو سبب السند"]', 'تحصيل دفعة من حساب مصنع الملابس مقابل توريد ماكينات خياطة وقطع غيار');

        // Search Customer in Line 1
        const subLedgerInput = page.locator('#voucherLinesTable tbody tr:first-child input[placeholder*="العميل"]');
        if (await subLedgerInput.count() > 0) {
            await subLedgerInput.focus();
            await page.waitForTimeout(600);
            const dropItem = page.locator('.dropdown-menu.show a.dropdown-item').first();
            if (await dropItem.count() > 0) {
                await dropItem.click();
                await page.waitForTimeout(500);
            }
        }

        // Enter Amount = 15000
        const amtInput = page.locator('#voucherLinesTable tbody tr:first-child input[type="number"]').first();
        await amtInput.fill('15000');
        await amtInput.dispatchEvent('input');
        await page.fill('#voucherLinesTable tbody tr:first-child input[placeholder*="بيان البند"]', 'دفعة نقدية تحت الحساب - ماكينات جوكي');
        await page.waitForTimeout(400);
        await shot(page, '36_receipt_voucher_create');

        // Also show Cheque payment method sub-row
        const pmSelect = page.locator('#voucherLinesTable tbody tr:first-child td:nth-child(5) select');
        if (await pmSelect.count() > 0) {
            await pmSelect.selectOption('2'); // Cheque
            await pmSelect.dispatchEvent('change');
            await page.waitForTimeout(400);
            await page.fill('input[placeholder*="12345"]', 'CHQ-908812');
            await page.fill('input[placeholder*="اسم محرر الشيك"]', 'شركة النور للملابس الجاهزة');
            await shot(page, '37_receipt_voucher_cheque_details');
            // Switch back to Cash to save cleanly without needing bank lookup if none
            await pmSelect.selectOption('1');
            await pmSelect.dispatchEvent('change');
            await page.waitForTimeout(300);
        }

        // Save & Post Receipt Voucher
        const savePostVoucherBtn = page.locator('button:has-text("حفظ وترحيل فوري")');
        if (await savePostVoucherBtn.count() > 0) {
            await savePostVoucherBtn.click();
            await page.waitForSelector('.swal2-popup', { timeout: 15000 }).catch(() => {});
            if (await page.locator('.swal2-confirm').count() > 0) {
                await page.click('.swal2-confirm');
                await page.waitForTimeout(800);
            }
        }

        // Payment Voucher Create (USD Foreign Supplier Payment example)
        await page.goto(`${baseUrl}/CashBankVouchers/Create?type=Payment`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#voucherApp', { timeout: 15000 });
        await page.waitForTimeout(800);
        const vPayCashSelect = page.locator('#voucherApp select').first();
        if (await vPayCashSelect.count() > 0) {
            await vPayCashSelect.selectOption({ index: 1 });
            await vPayCashSelect.dispatchEvent('change');
        }
        await page.fill('#voucherApp input[placeholder*="ملاحظات أو سبب السند"]', 'سداد دفعة للمورد الخارجي مقابل استيراد ماكينات خياطة وقطع غيار بالدولار');
        const vendSubInput = page.locator('#voucherLinesTable tbody tr:first-child input[placeholder*="المورد"]');
        if (await vendSubInput.count() > 0) {
            await vendSubInput.focus();
            await page.waitForTimeout(600);
            const dropItem = page.locator('.dropdown-menu.show a.dropdown-item').first();
            if (await dropItem.count() > 0) {
                await dropItem.click();
                await page.waitForTimeout(500);
            }
        }
        const payAmtInput = page.locator('#voucherLinesTable tbody tr:first-child input[type="number"]').first();
        await payAmtInput.fill('1000');
        await payAmtInput.dispatchEvent('input');
        await page.fill('#voucherLinesTable tbody tr:first-child input[placeholder*="بيان البند"]', 'دفعة تحويل بنكي تحت حساب الشحنة الاستيرادية');
        await page.waitForTimeout(400);
        await shot(page, '38_payment_voucher_create');

        // 13. Journal Entries & Foreign Currency Revaluation
        console.log('13. Capturing Journal Entries & Currency Revaluation...');
        await page.goto(`${baseUrl}/JournalEntries`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '39_journal_entries_list');

        const firstJvLink = page.locator('table tbody tr:first-child a[href*="/JournalEntries/Details"]').first();
        if (await firstJvLink.count() > 0) {
            await firstJvLink.click();
            await page.waitForLoadState('domcontentloaded');
            await page.waitForTimeout(800);
            await shot(page, '40_journal_entry_details');
        }

        await page.goto(`${baseUrl}/JournalEntries/Create`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#journalEntryApp', { timeout: 15000 });
        await page.waitForTimeout(800);
        await shot(page, '41_journal_entry_create');

        // Currency Revaluation
        await page.goto(`${baseUrl}/CurrencyRevaluations`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '42_currency_revaluations_list');

        await page.goto(`${baseUrl}/CurrencyRevaluations/Create`, { waitUntil: 'domcontentloaded' });
        await page.waitForSelector('#revaluationApp', { timeout: 15000 });
        await page.waitForTimeout(800);
        const loadBalBtn = page.locator('button:has-text("تحميل الأرصدة المفتوحة")');
        if (await loadBalBtn.count() > 0) {
            await loadBalBtn.click();
            await page.waitForTimeout(1500);
            if (await page.locator('.swal2-confirm').count() > 0) {
                await page.click('.swal2-confirm');
            }
        }
        await shot(page, '43_currency_revaluation_create');

        // 14. Serial Number 360 Inquiry & Inventory Costing
        console.log('14. Capturing Serial Inquiry & Inventory Costing...');
        await page.goto(`${baseUrl}/SerialNumbers/Inquiry?serial=${encodeURIComponent(sn1)}`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1200);
        const btnQuickSearch = page.locator('#btnQuickSearch');
        if (await btnQuickSearch.count() > 0) {
            await page.fill('#txtQuickSerial', sn1);
            await btnQuickSearch.click();
            await page.waitForTimeout(1200);
        }
        await shot(page, '44_serial_360_inquiry');

        await page.goto(`${baseUrl}/InventoryCosting`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '45_inventory_moving_average_costing');

        await page.goto(`${baseUrl}/InventoryCosting/Profitability`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '46_sales_profitability_cogs');

        // 15. Financial, Sales, Purchase & Inventory Reports
        console.log('15. Capturing Reports...');
        await page.goto(`${baseUrl}/Reports`, { waitUntil: 'domcontentloaded' });
        await shot(page, '47_reports_catalog');

        // SubLedger Summary (Customers & Vendors Balances)
        await page.goto(`${baseUrl}/Reports/SubLedgerSummary?submitted=true&PartyType=All`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '48_report_subledger_summary');

        // Customer Statement (Both Local & Foreign Mode = 0)
        await page.goto(`${baseUrl}/Reports/CustomerStatement`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(600);
        // Find first customer ID via API
        const firstCustId = await page.evaluate(async () => {
            const r = await fetch('/api/lookup/customer?q=');
            const j = await r.json();
            return (j && j.results && j.results.length > 0) ? j.results[0].id : 1;
        });
        await page.goto(`${baseUrl}/Reports/CustomerStatement?submitted=true&CustomerId=${firstCustId}&Mode=0`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '49_report_customer_statement');

        // Vendor Statement (Both Local & Foreign Mode = 0)
        const firstVendId = await page.evaluate(async () => {
            const r = await fetch('/api/lookup/vendor?q=');
            const j = await r.json();
            return (j && j.results && j.results.length > 0) ? j.results[0].id : 1;
        });
        await page.goto(`${baseUrl}/Reports/VendorStatement?submitted=true&VendorId=${firstVendId}&Mode=0`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '50_report_vendor_statement');

        // Trial Balance (Local Mode = 1)
        await page.goto(`${baseUrl}/Reports/TrialBalance?submitted=true&Mode=1&OnlyWithTransactions=true`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1000);
        await shot(page, '51_report_trial_balance_local');

        // General Ledger (Both Mode = 0)
        await page.goto(`${baseUrl}/Reports/GeneralLedger?submitted=true&Mode=0&OnlyWithTransactions=true`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(1200);
        await shot(page, '52_report_general_ledger');

        // Sales Reports
        await page.goto(`${baseUrl}/SalesReports`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(600);
        await shot(page, '53_sales_reports_catalog');

        await page.goto(`${baseUrl}/SalesReports/SalesSummary`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '54_sales_summary_report');

        // Purchase Reports
        await page.goto(`${baseUrl}/PurchaseReports`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(600);
        await shot(page, '55_purchase_reports_catalog');

        // Inventory Reports
        await page.goto(`${baseUrl}/InventoryReports/StockBalances`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '56_inventory_stock_balances_report');

        await page.goto(`${baseUrl}/InventoryReports/SerialNumbers`, { waitUntil: 'domcontentloaded' });
        await page.waitForTimeout(800);
        await shot(page, '57_inventory_serials_report');

        fs.writeFileSync(path.join(outDir, 'summary.json'), JSON.stringify(summaryData, null, 2));
        console.log('✅ All screenshots captured successfully!');
    } catch (err) {
        console.error('❌ Error in capture script:', err);
        process.exit(1);
    } finally {
        if (browser) await browser.close();
    }
})();
