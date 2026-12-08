using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using Xunit;
using UnitEntity = ERP.Domain.Entities.Unit;

namespace ERP.Tests.Unit
{
    public class DocumentAdjustmentsTests
    {
        private ErpDbContext CreateDbContext(string dbName, int branchId = 1, bool isSuperAdmin = false)
        {
            var userMock = new Mock<ICurrentUserService>();
            userMock.Setup(u => u.BranchId).Returns(branchId);
            userMock.Setup(u => u.IsSuperAdmin).Returns(isSuperAdmin);
            userMock.Setup(u => u.IsAuthenticated).Returns(true);

            var options = new DbContextOptionsBuilder<ErpDbContext>()
                .UseInMemoryDatabase(databaseName: dbName)
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            return new ErpDbContext(options, userMock.Object);
        }

        private (UniversalDocumentService docService, DocumentAdjustmentService adjService, TransactionTypeService ttService, DocumentConversionService convService)
            CreateServices(ErpDbContext context, string userId = "test-user-1", int branchId = 1, bool isSuperAdmin = false)
        {
            var auditMock = new Mock<IAuditService>();
            var codeSeqMock = new Mock<ICodeSequenceService>();

            var currentUserMock = new Mock<ICurrentUserContext>();
            currentUserMock.Setup(c => c.IsAuthenticated).Returns(true);
            currentUserMock.Setup(c => c.UserId).Returns(userId);
            currentUserMock.Setup(c => c.BranchId).Returns(branchId);
            currentUserMock.Setup(c => c.HasAllBranches).Returns(isSuperAdmin);

            var cache = new MemoryCache(new MemoryCacheOptions());

            var serialService = new SerialNumberService(context);
            var ttService = new TransactionTypeService(context, cache, currentUserMock.Object, auditMock.Object);
            var fiscalPeriodService = new FiscalPeriodService(context, auditMock.Object);
            var docService = new UniversalDocumentService(context, ttService, serialService, codeSeqMock.Object, currentUserMock.Object, auditMock.Object, fiscalPeriodService);
            var adjService = new DocumentAdjustmentService(context);
            var convService = new DocumentConversionService(context, docService, ttService, currentUserMock.Object);

            return (docService, adjService, ttService, convService);
        }

        private async Task SeedDataAsync(ErpDbContext context)
        {
            if (!await context.Branches.AnyAsync())
            {
                context.Branches.Add(new Branch { Id = 1, Code = "BR01", NameAr = "الفرع الرئيسي", NameEn = "Main Branch", IsActive = true });
            }

            if (!await context.FiscalYears.AnyAsync())
            {
                context.FiscalYears.Add(new FiscalYear
                {
                    Id = 1,
                    Year = "2026",
                    Name = "2026",
                    StartDate = new DateTime(2026, 1, 1),
                    EndDate = new DateTime(2026, 12, 31),
                    IsActive = true,
                    IsClosed = false
                });
            }

            if (!await context.Currencies.AnyAsync())
            {
                context.Currencies.Add(new Currency { Id = 1, Code = "EGP", NameAr = "جنيه مصري", NameEn = "EGP", ExchangeRate = 1.0m, IsActive = true });
            }

            if (!await context.GLAccounts.AnyAsync())
            {
                context.GLAccounts.AddRange(
                    new GLAccount { Id = 101, Code = "1101", NameAr = "العملاء", NameEn = "Accounts Receivable", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, BranchId = 1, IsActive = true },
                    new GLAccount { Id = 102, Code = "4101", NameAr = "المبيعات", NameEn = "Sales Revenue", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, BranchId = 1, IsActive = true },
                    new GLAccount { Id = 103, Code = "2105", NameAr = "ضريبة القيمة المضافة", NameEn = "VAT", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, BranchId = 1, IsActive = true },
                    new GLAccount { Id = 104, Code = "4201", NameAr = "إيرادات شحن ونقل", NameEn = "Shipping Revenue", AccountCategory = AccountCategory.Revenues, AccountNature = AccountNature.Credit, BranchId = 1, IsActive = true },
                    new GLAccount { Id = 105, Code = "5201", NameAr = "خصم تجاري مسموح به", NameEn = "Commercial Discount Given", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, BranchId = 1, IsActive = true }
                );
            }

            if (!await context.Warehouses.AnyAsync())
            {
                context.Warehouses.Add(new Warehouse { Id = 1, Code = "WH01", NameAr = "مخزن 1", NameEn = "WH 1", BranchId = 1, IsActive = true });
            }

            if (!await context.Units.AnyAsync())
            {
                context.Units.Add(new UnitEntity { Id = 1, Code = "PCS", NameAr = "قطعة", NameEn = "Piece", IsActive = true });
            }

            if (!await context.ItemGroups.AnyAsync())
            {
                context.ItemGroups.Add(new ItemGroup { Id = 1, Code = "G01", NameAr = "عام", NameEn = "General", IsActive = true });
            }

            if (!await context.Items.AnyAsync())
            {
                context.Items.Add(new Item
                {
                    Id = 1,
                    Code = "ITEM-001",
                    NameAr = "شاشة كمبيوتر",
                    NameEn = "Monitor",
                    ItemGroupId = 1,
                    TrackingType = ItemTrackingType.None,
                    IsActive = true
                });
            }

            if (!await context.Customers.AnyAsync())
            {
                context.Customers.Add(new Customer
                {
                    Id = 1,
                    Code = "CUST-001",
                    NameAr = "شركة الأمل",
                    NameEn = "Al Amal Co",
                    BranchId = 1,
                    FinancialAccountId = 101,
                    IsActive = true
                });
            }

            await context.SaveChangesAsync();
        }

        [Fact]
        public async Task FlexibleChargesAndDiscounts_ConfigurationAndCalculation_Succeeds()
        {
            var dbName = Guid.NewGuid().ToString();
            using var context = CreateDbContext(dbName);
            var (docService, adjService, ttService, _) = CreateServices(context);
            await SeedDataAsync(context);

            // 1. Create Transaction Type
            var tt = new TransactionType
            {
                Code = "INV-SLS",
                NameAr = "فاتورة مبيعات قابلة للتعديل",
                NameEn = "Flexible Sales Invoice",
                Module = TransactionModule.Sales,
                BaseNature = DocumentBaseNature.Invoice,
                InventoryEffect = InventoryEffect.None,
                AccountingEffect = AccountingEffect.FullInvoiceAndCOGS,
                IsCreditAllowed = true,
                AutoPost = true,
                DefaultCreditAccountId = 102, // Revenue
                DefaultDebitAccountId = 101,  // Party/AR
                DefaultTaxAccountId = 103,    // Tax
                IsActive = true
            };
            await ttService.CreateTransactionTypeAsync(tt);

            // 2. Create Master Adjustments: Shipping (Addition) and Commercial Discount (Discount)
            var shipping = await adjService.CreateAdjustmentAsync(new CreateDocumentAdjustmentDto
            {
                Code = "CHG_SHIPPING",
                NameAr = "مصاريف شحن ونقل",
                NameEn = "Shipping Charges",
                AdjustmentType = AdjustmentType.Addition,
                CalculationMethod = AdjustmentCalculationMethod.Amount,
                DefaultValue = 150m,
                GLAccountId = 104,
                IsActive = true
            });

            var discount = await adjService.CreateAdjustmentAsync(new CreateDocumentAdjustmentDto
            {
                Code = "DISC_COMM",
                NameAr = "خصم تجاري خاص",
                NameEn = "Special Commercial Discount",
                AdjustmentType = AdjustmentType.Discount,
                CalculationMethod = AdjustmentCalculationMethod.Amount,
                DefaultValue = 50m,
                GLAccountId = 105,
                IsActive = true
            });

            // 3. Configure Transaction Type Adjustments
            await adjService.SaveTransactionTypeAdjustmentConfigAsync(new TransactionTypeAdjustmentConfigDto
            {
                TransactionTypeId = tt.Id,
                Adjustments = new List<DocumentAdjustmentSelectionDto>
                {
                    new() { DocumentAdjustmentId = shipping.Id, IsAllowed = true, DefaultValue = 150m },
                    new() { DocumentAdjustmentId = discount.Id, IsAllowed = true, DefaultValue = 50m }
                }
            });

            var allowed = await adjService.GetAllowedAdjustmentsByTransactionTypeAsync(tt.Id);
            Assert.Equal(2, allowed.Count);

            // 4. Create Document with item: Qty 2 * 1000 = 2000, Tax 14% = 280
            // Plus Shipping 150 (Addition), Minus Discount 50 (Discount)
            // Totals formula:
            // Subtotal = 2000
            // Additions = 150
            // Discounts = 50
            // Tax = 280
            // Net = 2000 - 50 + 150 + 280 = 2380
            var createDocDto = new DocumentHeaderDto
            {
                BranchId = 1,
                FiscalYearId = 1,
                TransactionTypeId = tt.Id,
                DocumentDate = DateTime.UtcNow,
                PartyType = DocumentPartyType.Customer,
                PartyId = 1,
                PaymentMethod = VoucherPaymentMethod.Cash,
                CurrencyId = 1,
                ExchangeRate = 1.0m,
                Lines = new List<DocumentLineDto>
                {
                    new()
                    {
                        LineNumber = 1,
                        ItemId = 1,
                        UnitId = 1,
                        Quantity = 2,
                        UnitPrice = 1000m,
                        TaxRate = 14m
                    }
                },
                Adjustments = new List<DocumentAdjustmentLineDto>
                {
                    new()
                    {
                        DocumentAdjustmentId = shipping.Id,
                        AdjustmentType = AdjustmentType.Addition,
                        CalculationMethod = AdjustmentCalculationMethod.Amount,
                        Amount = 150m,
                        GLAccountId = 104
                    },
                    new()
                    {
                        DocumentAdjustmentId = discount.Id,
                        AdjustmentType = AdjustmentType.Discount,
                        CalculationMethod = AdjustmentCalculationMethod.Amount,
                        Amount = 50m,
                        GLAccountId = 105
                    }
                }
            };

            var res = await docService.CreateDocumentAsync(createDocDto, "test-user-1", postImmediately: true);
            Assert.True(res.Success, res.Message);
            Assert.NotNull(res.DocumentId);

            var doc = await docService.GetDocumentByIdAsync(res.DocumentId.Value);
            Assert.NotNull(doc);
            Assert.Equal(2000m, doc.TotalAmountBeforeTax);
            Assert.Equal(50m, doc.DiscountAmount);
            Assert.Equal(150m, doc.TotalAdditions);
            Assert.Equal(280m, doc.TaxAmount);
            Assert.Equal(2380m, doc.TotalAmountNet);
            Assert.Equal(DocumentStatus.Posted, doc.Status);
            Assert.NotNull(doc.JournalEntryHeaderId);

            // 5. Verify Accounting Journal Entry
            var je = await context.JournalEntryHeaders
                .Include(j => j.Lines)
                .FirstOrDefaultAsync(j => j.Id == doc.JournalEntryHeaderId.Value);

            Assert.NotNull(je);
            Assert.Equal(JournalEntryStatus.Posted, je.Status);

            // Journal Entry Balances (Option 2 - Cash with Customer passes through customer subledger and settles immediately against cash):
            // Debit:
            //   - Customer/Party: 2380 (Net)
            //   - Cash Box: 2380 (Immediate Cash Collection)
            //   - Discount Expense (GL 105): 50
            //   Total Debit = 4810
            // Credit:
            //   - Customer/Party: 2380 (Immediate Settlement Offset)
            //   - Revenue (GL 102): 2000
            //   - Shipping Revenue (GL 104): 150
            //   - VAT (GL 103): 280
            //   Total Credit = 4810
            var sumDebit = je.Lines.Sum(l => l.DebitLocal);
            var sumCredit = je.Lines.Sum(l => l.CreditLocal);

            Assert.Equal(4810m, sumDebit);
            Assert.Equal(4810m, sumCredit);
            Assert.Equal(sumDebit, sumCredit);

            // Verify individual lines
            var customerDebitLine = je.Lines.FirstOrDefault(l => l.AccountId == 101 && l.DebitLocal > 0);
            Assert.NotNull(customerDebitLine);
            Assert.Equal(2380m, customerDebitLine.DebitLocal);
            Assert.Equal(SubLedgerType.Customer, customerDebitLine.SubLedgerType);
            Assert.Equal(1, customerDebitLine.SubLedgerId);

            var customerCreditLine = je.Lines.FirstOrDefault(l => l.AccountId == 101 && l.CreditLocal > 0);
            Assert.NotNull(customerCreditLine);
            Assert.Equal(2380m, customerCreditLine.CreditLocal);
            Assert.Equal(SubLedgerType.Customer, customerCreditLine.SubLedgerType);
            Assert.Equal(1, customerCreditLine.SubLedgerId);

            var revenueLine = je.Lines.FirstOrDefault(l => l.AccountId == 102);
            Assert.NotNull(revenueLine);
            Assert.Equal(2000m, revenueLine.CreditLocal);

            var vatLine = je.Lines.FirstOrDefault(l => l.AccountId == 103);
            Assert.NotNull(vatLine);
            Assert.Equal(280m, vatLine.CreditLocal);

            var shippingLine = je.Lines.FirstOrDefault(l => l.AccountId == 104);
            Assert.NotNull(shippingLine);
            Assert.Equal(150m, shippingLine.CreditLocal);

            var discountLine = je.Lines.FirstOrDefault(l => l.AccountId == 105);
            Assert.NotNull(discountLine);
            Assert.Equal(50m, discountLine.DebitLocal);
        }

        private async Task<(int poTypeId, int grTypeId, int piTypeId, int vendorId, int shippingAdjId)> SeedPurchaseFlowAsync(
            ErpDbContext context,
            DocumentAdjustmentService adjService,
            TransactionTypeService ttService)
        {
            await SeedDataAsync(context);

            context.GLAccounts.AddRange(
                new GLAccount { Id = 201, Code = "120301", NameAr = "مخزون", NameEn = "Inventory", AccountCategory = AccountCategory.Assets, AccountNature = AccountNature.Debit, BranchId = 1, IsActive = true },
                new GLAccount { Id = 202, Code = "210501", NameAr = "بضائع مستلمة بدون فاتورة", NameEn = "GRNI", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, BranchId = 1, IsActive = true },
                new GLAccount { Id = 203, Code = "210103", NameAr = "الموردين الأجانب", NameEn = "Foreign Vendors", AccountCategory = AccountCategory.Liabilities, AccountNature = AccountNature.Credit, SubLedgerType = SubLedgerType.Vendor, BranchId = 1, IsActive = true },
                new GLAccount { Id = 204, Code = "510301", NameAr = "مصروف شحن مشتريات", NameEn = "Purchase Freight Expense", AccountCategory = AccountCategory.Expenses, AccountNature = AccountNature.Debit, BranchId = 1, IsActive = true }
            );

            if (!await context.VendorCategories.AnyAsync())
            {
                context.VendorCategories.Add(new VendorCategory { Id = 1, Code = "VC1", NameAr = "موردين خارجيين", NameEn = "Foreign Vendors", IsActive = true });
            }

            var vendor = new Vendor
            {
                Id = 10,
                Code = "VEND-EXT",
                NameAr = "مورد خارجي",
                NameEn = "Foreign Supplier",
                VendorCategoryId = 1,
                BranchId = 1,
                FinancialAccountId = 203,
                IsActive = true
            };
            context.Vendors.Add(vendor);
            await context.SaveChangesAsync();

            var poType = new TransactionType
            {
                Code = "PO_EXT",
                NameAr = "أمر شراء",
                NameEn = "Purchase Order",
                Module = TransactionModule.Purchase,
                BaseNature = DocumentBaseNature.Order,
                InventoryEffect = InventoryEffect.None,
                AccountingEffect = AccountingEffect.None,
                DefaultTaxAccountId = 103,
                IsCreditAllowed = true,
                IsActive = true
            };
            var grType = new TransactionType
            {
                Code = "GR_EXT",
                NameAr = "إذن استلام مخزني",
                NameEn = "Goods Receipt",
                Module = TransactionModule.Purchase,
                BaseNature = DocumentBaseNature.ReceiptVoucher,
                InventoryEffect = InventoryEffect.ReceiveStock,
                AccountingEffect = AccountingEffect.COGSAndInventoryOnly,
                DefaultDebitAccountId = 201,
                DefaultCreditAccountId = 202,
                DefaultWarehouseId = 1,
                IsCreditAllowed = true,
                IsActive = true
            };
            var piType = new TransactionType
            {
                Code = "PI_EXT",
                NameAr = "فاتورة مشتريات",
                NameEn = "Purchase Invoice",
                Module = TransactionModule.Purchase,
                BaseNature = DocumentBaseNature.Invoice,
                InventoryEffect = InventoryEffect.None,
                AccountingEffect = AccountingEffect.InvoiceARAPOnly,
                DefaultDebitAccountId = 202,
                DefaultCreditAccountId = 203,
                DefaultTaxAccountId = 103,
                IsCreditAllowed = true,
                IsActive = true
            };

            await ttService.CreateTransactionTypeAsync(poType);
            await ttService.CreateTransactionTypeAsync(grType);
            await ttService.CreateTransactionTypeAsync(piType);

            context.TransactionTypeConversions.AddRange(
                new TransactionTypeConversion { SourceTransactionTypeId = poType.Id, TargetTransactionTypeId = grType.Id, IsActive = true, AllowMultipleSources = true },
                new TransactionTypeConversion { SourceTransactionTypeId = grType.Id, TargetTransactionTypeId = piType.Id, IsActive = true, AllowMultipleSources = true }
            );

            var shipping = await adjService.CreateAdjustmentAsync(new CreateDocumentAdjustmentDto
            {
                Code = "PUR_SHIPPING",
                NameAr = "شحن على حساب المورد",
                NameEn = "Vendor Freight",
                AdjustmentType = AdjustmentType.Addition,
                CalculationMethod = AdjustmentCalculationMethod.Amount,
                DefaultValue = 1000m,
                GLAccountId = 204,
                AffectsPartyBalance = true,
                IsActive = true
            });

            await context.SaveChangesAsync();
            return (poType.Id, grType.Id, piType.Id, vendor.Id, shipping.Id);
        }

        [Fact]
        public async Task ForeignPurchaseFlow_PO_To_GR_To_PI_WithShippingAndZeroTax_ClearsGRNIAndCreditsVendor()
        {
            var dbName = Guid.NewGuid().ToString();
            using var context = CreateDbContext(dbName, isSuperAdmin: true);
            var (docService, adjService, ttService, convService) = CreateServices(context, isSuperAdmin: true);
            var (poTypeId, grTypeId, piTypeId, vendorId, shippingAdjId) = await SeedPurchaseFlowAsync(context, adjService, ttService);

            // 1. PO: 70,000 + 1,000 shipping, 0% tax
            var poRes = await docService.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                FiscalYearId = 1,
                TransactionTypeId = poTypeId,
                DocumentDate = DateTime.UtcNow,
                PartyType = DocumentPartyType.Vendor,
                PartyId = vendorId,
                PaymentMethod = VoucherPaymentMethod.Cheque,
                CurrencyId = 1,
                ExchangeRate = 1m,
                WarehouseId = 1,
                Lines = new List<DocumentLineDto>
                {
                    new() { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 10, UnitPrice = 7000m, TaxRate = 0m, WarehouseId = 1 }
                },
                Adjustments = new List<DocumentAdjustmentLineDto>
                {
                    new() { DocumentAdjustmentId = shippingAdjId, AdjustmentType = AdjustmentType.Addition, CalculationMethod = AdjustmentCalculationMethod.Amount, Amount = 1000m, GLAccountId = 204 }
                }
            }, "test-user-1");
            Assert.True(poRes.Success, poRes.Message);
            var poDoc = await docService.GetDocumentByIdAsync(poRes.DocumentId!.Value);

            // 2. PO -> GR
            var grRes = await convService.ConvertDocumentsAsync(new ConvertDocumentRequestDto
            {
                SourceDocumentIds = new List<int> { poDoc!.Id },
                TargetTransactionTypeId = grTypeId,
                DocumentDate = DateTime.UtcNow,
                WarehouseId = 1,
                SelectedLines = new List<ConvertDocumentLineSelectionDto>
                {
                    new() { SourceDocumentLineId = poDoc.Lines[0].Id, QuantityToConvert = 10 }
                }
            }, "test-user-1", 1);
            Assert.True(grRes.Success, grRes.Message);

            var grDoc = await docService.GetDocumentByIdAsync(grRes.NewDocumentId!.Value);
            Assert.Equal(1000m, grDoc!.TotalAdditions);
            Assert.Equal(71000m, grDoc.TotalAmountNet);

            var grJe = await context.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == grDoc.JournalEntryHeaderId);
            Assert.NotNull(grJe);
            Assert.Equal(71000m, grJe!.Lines.Single(l => l.AccountId == 201).DebitLocal);  // Inventory
            Assert.Equal(71000m, grJe.Lines.Single(l => l.AccountId == 202).CreditLocal); // GRNI

            // 3. GR -> PI (must stay 0% tax and clear all 71,000 from GRNI)
            var piRes = await convService.ConvertDocumentsAsync(new ConvertDocumentRequestDto
            {
                SourceDocumentIds = new List<int> { grDoc.Id },
                TargetTransactionTypeId = piTypeId,
                DocumentDate = DateTime.UtcNow,
                WarehouseId = 1,
                SelectedLines = new List<ConvertDocumentLineSelectionDto>
                {
                    new() { SourceDocumentLineId = grDoc.Lines[0].Id, QuantityToConvert = 10 }
                }
            }, "test-user-1", 1);
            Assert.True(piRes.Success, piRes.Message);

            var piDoc = await docService.GetDocumentByIdAsync(piRes.NewDocumentId!.Value);
            Assert.Equal(0m, piDoc!.Lines[0].TaxRate);
            Assert.Equal(0m, piDoc.TaxAmount);
            Assert.Equal(1000m, piDoc.TotalAdditions);
            Assert.Equal(71000m, piDoc.TotalAmountNet);

            var piJe = await context.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == piDoc.JournalEntryHeaderId);
            Assert.NotNull(piJe);
            Assert.Equal(piJe!.Lines.Sum(l => l.DebitLocal), piJe.Lines.Sum(l => l.CreditLocal));

            // GRNI (202) total Debits in PI = 70,000 + 1,000 = 71,000 -> net GRNI balance across GR + PI = 0!
            decimal piGrniDebit = piJe.Lines.Where(l => l.AccountId == 202).Sum(l => l.DebitLocal);
            decimal grGrniCredit = grJe.Lines.Where(l => l.AccountId == 202).Sum(l => l.CreditLocal);
            Assert.Equal(71000m, piGrniDebit);
            Assert.Equal(0m, grGrniCredit - piGrniDebit);

            // Freight GL (204) is NOT double-debited in PI
            Assert.DoesNotContain(piJe.Lines, l => l.AccountId == 204);

            // Vendor (203) credited 71,000
            var vendorLine = piJe.Lines.Single(l => l.AccountId == 203);
            Assert.Equal(71000m, vendorLine.CreditLocal);
            Assert.Equal(SubLedgerType.Vendor, vendorLine.SubLedgerType);
            Assert.Equal(vendorId, vendorLine.SubLedgerId);
        }

        [Fact]
        public async Task DomesticPurchaseFlow_PO_With14PercentTax_To_GR_To_PI_Restores14PercentTax()
        {
            var dbName = Guid.NewGuid().ToString();
            using var context = CreateDbContext(dbName, isSuperAdmin: true);
            var (docService, adjService, ttService, convService) = CreateServices(context, isSuperAdmin: true);
            var (poTypeId, grTypeId, piTypeId, vendorId, _) = await SeedPurchaseFlowAsync(context, adjService, ttService);

            var poRes = await docService.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                FiscalYearId = 1,
                TransactionTypeId = poTypeId,
                DocumentDate = DateTime.UtcNow,
                PartyType = DocumentPartyType.Vendor,
                PartyId = vendorId,
                PaymentMethod = VoucherPaymentMethod.Cheque,
                CurrencyId = 1,
                ExchangeRate = 1m,
                WarehouseId = 1,
                Lines = new List<DocumentLineDto>
                {
                    new() { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 2, UnitPrice = 1000m, TaxRate = 14m, WarehouseId = 1 }
                }
            }, "test-user-1");
            Assert.True(poRes.Success, poRes.Message);
            var poDoc = await docService.GetDocumentByIdAsync(poRes.DocumentId!.Value);

            var grRes = await convService.ConvertDocumentsAsync(new ConvertDocumentRequestDto
            {
                SourceDocumentIds = new List<int> { poDoc!.Id },
                TargetTransactionTypeId = grTypeId,
                DocumentDate = DateTime.UtcNow,
                WarehouseId = 1,
                SelectedLines = new List<ConvertDocumentLineSelectionDto>
                {
                    new() { SourceDocumentLineId = poDoc.Lines[0].Id, QuantityToConvert = 2 }
                }
            }, "test-user-1", 1);
            Assert.True(grRes.Success, grRes.Message);
            var grDoc = await docService.GetDocumentByIdAsync(grRes.NewDocumentId!.Value);
            Assert.Equal(0m, grDoc!.TaxAmount);

            var piRes = await convService.ConvertDocumentsAsync(new ConvertDocumentRequestDto
            {
                SourceDocumentIds = new List<int> { grDoc.Id },
                TargetTransactionTypeId = piTypeId,
                DocumentDate = DateTime.UtcNow,
                WarehouseId = 1,
                SelectedLines = new List<ConvertDocumentLineSelectionDto>
                {
                    new() { SourceDocumentLineId = grDoc.Lines[0].Id, QuantityToConvert = 2 }
                }
            }, "test-user-1", 1);
            Assert.True(piRes.Success, piRes.Message);

            var piDoc = await docService.GetDocumentByIdAsync(piRes.NewDocumentId!.Value);
            Assert.Equal(14m, piDoc!.Lines[0].TaxRate);
            Assert.Equal(280m, piDoc.TaxAmount);
            Assert.Equal(2280m, piDoc.TotalAmountNet);
        }

        [Fact]
        public async Task PartialConversion_PO_To_GR_CopiesProportionalFixedShipping()
        {
            var dbName = Guid.NewGuid().ToString();
            using var context = CreateDbContext(dbName, isSuperAdmin: true);
            var (docService, adjService, ttService, convService) = CreateServices(context, isSuperAdmin: true);
            var (poTypeId, grTypeId, _, vendorId, shippingAdjId) = await SeedPurchaseFlowAsync(context, adjService, ttService);

            var poRes = await docService.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                FiscalYearId = 1,
                TransactionTypeId = poTypeId,
                DocumentDate = DateTime.UtcNow,
                PartyType = DocumentPartyType.Vendor,
                PartyId = vendorId,
                PaymentMethod = VoucherPaymentMethod.Cheque,
                CurrencyId = 1,
                ExchangeRate = 1m,
                WarehouseId = 1,
                Lines = new List<DocumentLineDto>
                {
                    new() { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 10, UnitPrice = 1000m, TaxRate = 0m, WarehouseId = 1 }
                },
                Adjustments = new List<DocumentAdjustmentLineDto>
                {
                    new() { DocumentAdjustmentId = shippingAdjId, AdjustmentType = AdjustmentType.Addition, CalculationMethod = AdjustmentCalculationMethod.Amount, Amount = 1000m, GLAccountId = 204 }
                }
            }, "test-user-1");
            Assert.True(poRes.Success, poRes.Message);
            var poDoc = await docService.GetDocumentByIdAsync(poRes.DocumentId!.Value);

            var grRes = await convService.ConvertDocumentsAsync(new ConvertDocumentRequestDto
            {
                SourceDocumentIds = new List<int> { poDoc!.Id },
                TargetTransactionTypeId = grTypeId,
                DocumentDate = DateTime.UtcNow,
                WarehouseId = 1,
                SelectedLines = new List<ConvertDocumentLineSelectionDto>
                {
                    new() { SourceDocumentLineId = poDoc.Lines[0].Id, QuantityToConvert = 5 } // 50%
                }
            }, "test-user-1", 1);
            Assert.True(grRes.Success, grRes.Message);

            var grDoc = await docService.GetDocumentByIdAsync(grRes.NewDocumentId!.Value);
            Assert.Equal(500m, grDoc!.TotalAdditions);
            Assert.Equal(5500m, grDoc.TotalAmountNet);
        }

        [Fact]
        public async Task Adjustment_AffectsPartyBalanceFalse_DoesNotAffectVendorOrCustomerBalance()
        {
            var dbName = Guid.NewGuid().ToString();
            using var context = CreateDbContext(dbName, isSuperAdmin: true);
            var (docService, adjService, ttService, _) = CreateServices(context, isSuperAdmin: true);
            var (_, _, piTypeId, vendorId, _) = await SeedPurchaseFlowAsync(context, adjService, ttService);

            var statFee = await adjService.CreateAdjustmentAsync(new CreateDocumentAdjustmentDto
            {
                Code = "STAT_FEE",
                NameAr = "رسوم إحصائية لا تدخل حساب المورد",
                NameEn = "Non-Party Stat Fee",
                AdjustmentType = AdjustmentType.Addition,
                CalculationMethod = AdjustmentCalculationMethod.Amount,
                DefaultValue = 300m,
                GLAccountId = 204,
                AffectsPartyBalance = false,
                IsActive = true
            });

            var piRes = await docService.CreateDocumentAsync(new DocumentHeaderDto
            {
                BranchId = 1,
                FiscalYearId = 1,
                TransactionTypeId = piTypeId,
                DocumentDate = DateTime.UtcNow,
                PartyType = DocumentPartyType.Vendor,
                PartyId = vendorId,
                PaymentMethod = VoucherPaymentMethod.Cheque,
                CurrencyId = 1,
                ExchangeRate = 1m,
                WarehouseId = 1,
                Lines = new List<DocumentLineDto>
                {
                    new() { LineNumber = 1, ItemId = 1, UnitId = 1, Quantity = 1, UnitPrice = 2000m, TaxRate = 0m, WarehouseId = 1 }
                },
                Adjustments = new List<DocumentAdjustmentLineDto>
                {
                    new() { DocumentAdjustmentId = statFee.Id, AdjustmentType = AdjustmentType.Addition, CalculationMethod = AdjustmentCalculationMethod.Amount, Amount = 300m, GLAccountId = 204 }
                }
            }, "test-user-1");

            Assert.True(piRes.Success, piRes.Message);
            var piDoc = await docService.GetDocumentByIdAsync(piRes.DocumentId!.Value);
            Assert.Equal(300m, piDoc!.TotalAdditions);
            Assert.Equal(2000m, piDoc.TotalAmountNet); // Stat fee NOT added to vendor payable
            Assert.False(piDoc.Adjustments[0].AffectsPartyBalance);

            var je = await context.JournalEntryHeaders.Include(j => j.Lines).FirstOrDefaultAsync(j => j.Id == piDoc.JournalEntryHeaderId);
            Assert.NotNull(je);
            Assert.Equal(je!.Lines.Sum(l => l.DebitLocal), je.Lines.Sum(l => l.CreditLocal));

            var vendorLine = je.Lines.Single(l => l.AccountId == 203);
            Assert.Equal(2000m, vendorLine.CreditLocal);
            Assert.DoesNotContain(je.Lines, l => l.AccountId == 204);
        }
    }
}
