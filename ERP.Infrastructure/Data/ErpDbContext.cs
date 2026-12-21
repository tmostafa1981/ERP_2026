using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Domain.Interfaces;
using ERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ERP.Infrastructure.Data
{
    public class ErpDbContext : IdentityDbContext<ApplicationUser, ApplicationRole, string>
    {
        private readonly ICurrentUserService? _currentUserService;
        private readonly ICurrentUserContext? _currentUserContext;

        private static readonly HashSet<string> _auditSensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
        {
            "Password", "ConfirmPassword", "PasswordHash", "SecurityStamp",
            "ConcurrencyStamp", "Token", "RefreshToken", "AccessToken",
            "SecretKey", "ApiSecret", "PrivateKey", "ConnectionString"
        };

        /// <summary>When true, disables automatic IAuditableEntity ChangeTracker audit logging for this DbContext instance.</summary>
        public bool SuppressAutoAudit { get; set; }

        public ErpDbContext(
            DbContextOptions<ErpDbContext> options,
            ICurrentUserService? currentUserService = null,
            ICurrentUserContext? currentUserContext = null) : base(options)
        {
            _currentUserService = currentUserService;
            _currentUserContext = currentUserContext;
        }

        public int CurrentBranchId => _currentUserService?.BranchId ?? 0;
        public bool IsSuperAdmin => _currentUserService?.IsSuperAdmin ?? true;

        public DbSet<Company> Companies { get; set; } = null!;
        public DbSet<Branch> Branches { get; set; } = null!;
        public DbSet<FiscalYear> FiscalYears { get; set; } = null!;
        public DbSet<FiscalPeriod> FiscalPeriods { get; set; } = null!;
        public DbSet<UserBranch> UserBranches { get; set; } = null!;
        public DbSet<Permission> Permissions { get; set; } = null!;
        public DbSet<RolePermission> RolePermissions { get; set; } = null!;

        /// <summary>Central audit trail. BIGINT PK supports tens of millions of records.</summary>
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;

        // ─── Phase 3 – Master Data DbSets ──────────────────────────────────────────
        public DbSet<Governorate> Governorates { get; set; } = null!;
        public DbSet<City> Cities { get; set; } = null!;
        public DbSet<Salesman> Salesmen { get; set; } = null!;
        public DbSet<Driver> Drivers { get; set; } = null!;
        public DbSet<Vehicle> Vehicles { get; set; } = null!;
        public DbSet<Currency> Currencies { get; set; } = null!;
        public DbSet<CurrencyDailyRate> CurrencyDailyRates { get; set; } = null!;
        public DbSet<CustomerCategory> CustomerCategories { get; set; } = null!;
        public DbSet<Customer> Customers { get; set; } = null!;
        public DbSet<VendorCategory> VendorCategories { get; set; } = null!;
        public DbSet<Vendor> Vendors { get; set; } = null!;
        public DbSet<PartyGroup> PartyGroups { get; set; } = null!;
        public DbSet<Unit> Units { get; set; } = null!;
        public DbSet<TaxRate> TaxRates { get; set; } = null!;
        public DbSet<ItemGroup> ItemGroups { get; set; } = null!;
        public DbSet<Item> Items { get; set; } = null!;
        public DbSet<ItemUnit> ItemUnits { get; set; } = null!;
        public DbSet<Warehouse> Warehouses { get; set; } = null!;
        public DbSet<CodeSequence> CodeSequences { get; set; } = null!;

        // ─── Phase 4 – Core Accounting DbSets ──────────────────────────────────────
        public DbSet<GLAccount> GLAccounts { get; set; } = null!;
        public DbSet<AccountPermission> AccountPermissions { get; set; } = null!;
        public DbSet<CostCenter> CostCenters { get; set; } = null!;
        public DbSet<JournalEntryHeader> JournalEntryHeaders { get; set; } = null!;
        public DbSet<JournalEntryLine> JournalEntryLines { get; set; } = null!;

        // ─── Phase 5 – Cash & Bank Voucher Module ──────────────────────────────────
        public DbSet<Bank> Banks { get; set; } = null!;
        public DbSet<VoucherHeader> VoucherHeaders { get; set; } = null!;
        public DbSet<VoucherLine> VoucherLines { get; set; } = null!;
        public DbSet<UserPaymentMethodPermission> UserPaymentMethodPermissions { get; set; } = null!;

        // ─── Cheque Lifecycle Module ───────────────────────────────────────────────
        public DbSet<IncomingChequeReceipt> IncomingChequeReceipts { get; set; } = null!;
        public DbSet<OutgoingChequeIssue> OutgoingChequeIssues { get; set; } = null!;
        public DbSet<OutgoingCheque> OutgoingCheques { get; set; } = null!;
        public DbSet<Cheque> Cheques { get; set; } = null!;
        public DbSet<ChequeDeposit> ChequeDeposits { get; set; } = null!;
        public DbSet<ChequeDepositLine> ChequeDepositLines { get; set; } = null!;
        public DbSet<ChequeCollection> ChequeCollections { get; set; } = null!;
        public DbSet<ChequeReturn> ChequeReturns { get; set; } = null!;
        public DbSet<ChequeHistory> ChequeHistories { get; set; } = null!;

        // ─── Phase 7 – Universal Transaction Types & Document Engine ───────────────
        public DbSet<TransactionType> TransactionTypes { get; set; } = null!;
        public DbSet<UserTransactionTypePermission> UserTransactionTypePermissions { get; set; } = null!;
        public DbSet<RoleTransactionTypePermission> RoleTransactionTypePermissions { get; set; } = null!;
        public DbSet<TransactionTypeConversion> TransactionTypeConversions { get; set; } = null!;
        public DbSet<ItemSerialNumber> ItemSerialNumbers { get; set; } = null!;
        public DbSet<ItemSerialMovement> ItemSerialMovements { get; set; } = null!;
        public DbSet<DocumentHeader> DocumentHeaders { get; set; } = null!;
        public DbSet<DocumentLine> DocumentLines { get; set; } = null!;
        public DbSet<DocumentLineSerial> DocumentLineSerials { get; set; } = null!;
        public DbSet<DocumentConversionLink> DocumentConversionLinks { get; set; } = null!;
        public DbSet<DocumentLineLink> DocumentLineLinks { get; set; } = null!;
        public DbSet<DocumentAdjustment> DocumentAdjustments { get; set; } = null!;
        public DbSet<TransactionTypeAdjustment> TransactionTypeAdjustments { get; set; } = null!;
        public DbSet<DocumentAdjustmentLine> DocumentAdjustmentLines { get; set; } = null!;
        public DbSet<SystemFeedback> SystemFeedbacks { get; set; } = null!;
        public DbSet<SystemSetting> SystemSettings { get; set; } = null!;
        public DbSet<PrintTemplate> PrintTemplates { get; set; } = null!;
        public DbSet<PrintProfile> PrintProfiles { get; set; } = null!;

        // ─── Phase 8 – Foreign Currency Revaluation Module ──────────────────────────
        public DbSet<RevaluationHeader> RevaluationHeaders { get; set; } = null!;
        public DbSet<RevaluationLine> RevaluationLines { get; set; } = null!;

        // ─── Phase 9 – Fixed Assets & Depreciation Module ──────────────────────────
        public DbSet<AssetCategory> AssetCategories { get; set; } = null!;
        public DbSet<FixedAsset> FixedAssets { get; set; } = null!;
        public DbSet<AssetDepreciationRun> AssetDepreciationRuns { get; set; } = null!;
        public DbSet<AssetDepreciationHistory> AssetDepreciationHistories { get; set; } = null!;
        public DbSet<AssetTransaction> AssetTransactions { get; set; } = null!;

        // ─── Phase 10 – Inventory Costing & COGS Module ──────────────────────────
        public DbSet<ItemWarehouseCost> ItemWarehouseCosts { get; set; } = null!;
        public DbSet<ItemCostHistory> ItemCostHistories { get; set; } = null!;
        public DbSet<CostAdjustmentRecord> CostAdjustmentRecords { get; set; } = null!;

        // ─── Phase 12 – Import Shipments & Landed Cost Allocation ───────────────
        public DbSet<ImportShipment> ImportShipments { get; set; } = null!;
        public DbSet<ImportShipmentPurchaseOrder> ImportShipmentPurchaseOrders { get; set; } = null!;
        public DbSet<ImportShipmentReceipt> ImportShipmentReceipts { get; set; } = null!;
        public DbSet<ImportShipmentExpense> ImportShipmentExpenses { get; set; } = null!;
        public DbSet<LandedCostAllocation> LandedCostAllocations { get; set; } = null!;
        public DbSet<LandedCostAllocationLine> LandedCostAllocationLines { get; set; } = null!;
        public DbSet<LandedCostAllocationDetail> LandedCostAllocationDetails { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            // ─── Existing entity configurations ────────────────────────────────────
            builder.Entity<Branch>(b =>
            {
                b.Property(br => br.BranchCode).HasMaxLength(20).IsRequired();
                b.HasIndex(br => br.BranchCode).IsUnique().HasDatabaseName("IX_Branches_BranchCode");

                b.HasOne(br => br.Company)
                    .WithMany(c => c.Branches)
                    .HasForeignKey(br => br.CompanyId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<UserBranch>()
                .HasOne(ub => ub.Branch)
                .WithMany()
                .HasForeignKey(ub => ub.BranchId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Entity<Permission>()
                .HasIndex(p => p.Code)
                .IsUnique();

            builder.Entity<RolePermission>()
                .HasOne(rp => rp.Permission)
                .WithMany()
                .HasForeignKey(rp => rp.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);

            // ─── Phase 3 – Master Data Fluent API Configurations ──────────────────

            // 1. Governorate (Global)
            builder.Entity<Governorate>(b =>
            {
                b.ToTable("Governorates");
                b.HasKey(g => g.Id);
                b.Property(g => g.Code).HasMaxLength(50).IsRequired();
                b.Property(g => g.NameAr).HasMaxLength(200).IsRequired();
                b.Property(g => g.NameEn).HasMaxLength(200).IsRequired();
                b.HasIndex(g => g.Code).IsUnique().HasDatabaseName("IX_Governorates_Code");
            });

            // 2. City (Global)
            builder.Entity<City>(b =>
            {
                b.ToTable("Cities");
                b.HasKey(c => c.Id);
                b.Property(c => c.Code).HasMaxLength(50).IsRequired();
                b.Property(c => c.NameAr).HasMaxLength(200).IsRequired();
                b.Property(c => c.NameEn).HasMaxLength(200).IsRequired();
                b.HasIndex(c => c.Code).IsUnique().HasDatabaseName("IX_Cities_Code");

                b.HasOne(c => c.Governorate)
                    .WithMany(g => g.Cities)
                    .HasForeignKey(c => c.GovernorateId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 3. Salesman (Branch-Based)
            builder.Entity<Salesman>(b =>
            {
                b.ToTable("Salesmen");
                b.HasKey(s => s.Id);
                b.Property(s => s.Code).HasMaxLength(50).IsRequired();
                b.Property(s => s.NameAr).HasMaxLength(200).IsRequired();
                b.Property(s => s.NameEn).HasMaxLength(200).IsRequired();
                b.Property(s => s.Mobile).HasMaxLength(50);
                b.Property(s => s.Phone).HasMaxLength(50);

                b.HasIndex(s => new { s.BranchId, s.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Salesmen_BranchId_Code");

                b.HasOne(s => s.Branch)
                    .WithMany()
                    .HasForeignKey(s => s.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 3.1 Driver (Branch-Based)
            builder.Entity<Driver>(b =>
            {
                b.ToTable("Drivers");
                b.HasKey(d => d.Id);
                b.Property(d => d.RowVersion).IsRowVersion();
                b.Property(d => d.Code).HasMaxLength(50).IsRequired();
                b.Property(d => d.NameAr).HasMaxLength(200).IsRequired();
                b.Property(d => d.NameEn).HasMaxLength(200).IsRequired();
                b.Property(d => d.Phone).HasMaxLength(50);
                b.Property(d => d.Address).HasMaxLength(500);
                b.Property(d => d.Notes).HasMaxLength(1000);

                b.HasIndex(d => new { d.BranchId, d.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Drivers_BranchId_Code");

                b.HasIndex(d => new { d.BranchId, d.IsActive })
                    .HasDatabaseName("IX_Drivers_BranchId_IsActive");

                b.HasOne(d => d.Branch)
                    .WithMany()
                    .HasForeignKey(d => d.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 3.2 Vehicle (Branch-Based)
            builder.Entity<Vehicle>(b =>
            {
                b.ToTable("Vehicles");
                b.HasKey(v => v.Id);
                b.Property(v => v.RowVersion).IsRowVersion();
                b.Property(v => v.Code).HasMaxLength(50).IsRequired();
                b.Property(v => v.NameAr).HasMaxLength(200).IsRequired();
                b.Property(v => v.NameEn).HasMaxLength(200).IsRequired();
                b.Property(v => v.PlateNumber).HasMaxLength(50).IsRequired();
                b.Property(v => v.VehicleType).HasMaxLength(100);
                b.Property(v => v.Model).HasMaxLength(100);
                b.Property(v => v.Notes).HasMaxLength(1000);

                b.HasIndex(v => new { v.BranchId, v.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Vehicles_BranchId_Code");

                b.HasIndex(v => new { v.BranchId, v.PlateNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_Vehicles_BranchId_PlateNumber");

                b.HasIndex(v => new { v.BranchId, v.IsActive })
                    .HasDatabaseName("IX_Vehicles_BranchId_IsActive");

                b.HasOne(v => v.Branch)
                    .WithMany()
                    .HasForeignKey(v => v.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 4. Currency (Global)
            builder.Entity<Currency>(b =>
            {
                b.ToTable("Currencies");
                b.HasKey(c => c.Id);
                b.Property(c => c.Code).HasMaxLength(10).IsRequired();
                b.Property(c => c.NameAr).HasMaxLength(100).IsRequired();
                b.Property(c => c.NameEn).HasMaxLength(100).IsRequired();
                b.Property(c => c.Symbol).HasMaxLength(10);
                b.Property(c => c.ExchangeRate).HasColumnType("decimal(18, 4)").HasDefaultValue(1.0m);
                b.Property(c => c.IsBaseCurrency).HasDefaultValue(false);
                b.HasIndex(c => c.Code).IsUnique().HasDatabaseName("IX_Currencies_Code");
            });

            // 4.1 CurrencyDailyRate (Daily Exchange Rates)
            builder.Entity<CurrencyDailyRate>(b =>
            {
                b.ToTable("CurrencyDailyRates");
                b.HasKey(r => r.Id);
                b.Property(r => r.RateDate).HasColumnType("date").IsRequired();
                b.Property(r => r.ExchangeRate).HasColumnType("decimal(18, 6)").IsRequired();
                b.Property(r => r.Notes).HasMaxLength(500);
                b.Property(r => r.CreatedByUserId).HasMaxLength(100);
                b.Property(r => r.UpdatedByUserId).HasMaxLength(100);

                b.HasIndex(r => new { r.CurrencyId, r.RateDate }).IsUnique().HasDatabaseName("IX_CurrencyDailyRates_Currency_Date");
                b.HasIndex(r => r.RateDate).HasDatabaseName("IX_CurrencyDailyRates_RateDate");

                b.HasOne(r => r.Currency)
                    .WithMany()
                    .HasForeignKey(r => r.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 5. CustomerCategory (Branch-Based)
            builder.Entity<CustomerCategory>(b =>
            {
                b.ToTable("CustomerCategories");
                b.HasKey(cc => cc.Id);
                b.Property(cc => cc.Code).HasMaxLength(50).IsRequired();
                b.Property(cc => cc.NameAr).HasMaxLength(200).IsRequired();
                b.Property(cc => cc.NameEn).HasMaxLength(200).IsRequired();
                b.Property(cc => cc.IsDefault).HasDefaultValue(false);

                b.HasIndex(cc => new { cc.BranchId, cc.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_CustomerCategories_BranchId_Code");

                b.HasOne(cc => cc.Branch)
                    .WithMany()
                    .HasForeignKey(cc => cc.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(cc => cc.ControlAccount)
                    .WithMany()
                    .HasForeignKey(cc => cc.ControlAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 6. Customer (Branch-Based)
            builder.Entity<Customer>(b =>
            {
                b.ToTable("Customers");
                b.HasKey(c => c.Id);
                b.Property(c => c.Code).HasMaxLength(50).IsRequired();
                b.Property(c => c.NameAr).HasMaxLength(200).IsRequired();
                b.Property(c => c.NameEn).HasMaxLength(200).IsRequired();
                b.Property(c => c.Address).HasMaxLength(500);
                b.Property(c => c.TaxNumber).HasMaxLength(50);
                b.Property(c => c.CommercialRegister).HasMaxLength(50);
                b.Property(c => c.TaxPayerType).HasMaxLength(50);
                b.Property(c => c.Phone).HasMaxLength(50);
                b.Property(c => c.Mobile).HasMaxLength(50);
                b.Ignore(c => c.Mobile1);
                b.Property(c => c.Mobile2).HasMaxLength(50);
                b.Property(c => c.Email).HasMaxLength(100);
                b.Property(c => c.Notes).HasMaxLength(1000);

                b.HasIndex(c => new { c.BranchId, c.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Customers_BranchId_Code");

                b.HasOne(c => c.Branch)
                    .WithMany()
                    .HasForeignKey(c => c.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.CustomerCategory)
                    .WithMany(cc => cc.Customers)
                    .HasForeignKey(c => c.CustomerCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.TaxRate)
                    .WithMany()
                    .HasForeignKey(c => c.TaxRateId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.Governorate)
                    .WithMany()
                    .HasForeignKey(c => c.GovernorateId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.City)
                    .WithMany()
                    .HasForeignKey(c => c.CityId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.Salesman)
                    .WithMany()
                    .HasForeignKey(c => c.SalesmanId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.Currency)
                    .WithMany()
                    .HasForeignKey(c => c.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.FinancialAccount)
                    .WithMany()
                    .HasForeignKey(c => c.FinancialAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.PartyGroup)
                    .WithMany(pg => pg.Customers)
                    .HasForeignKey(c => c.PartyGroupId)
                    .OnDelete(DeleteBehavior.SetNull);

                b.HasIndex(c => c.PartyGroupId)
                    .HasDatabaseName("IX_Customers_PartyGroupId");
            });

            // 6b. PartyGroup (Multi-Currency Customer & Vendor Group Linking)
            builder.Entity<PartyGroup>(b =>
            {
                b.ToTable("PartyGroups");
                b.HasKey(pg => pg.Id);
                b.Property(pg => pg.Code).HasMaxLength(50).IsRequired();
                b.Property(pg => pg.NameAr).HasMaxLength(200).IsRequired();
                b.Property(pg => pg.NameEn).HasMaxLength(200).IsRequired();
                b.Property(pg => pg.Notes).HasMaxLength(1000);

                b.HasIndex(pg => pg.Code)
                    .IsUnique()
                    .HasDatabaseName("IX_PartyGroups_Code");

                b.HasOne(pg => pg.Branch)
                    .WithMany()
                    .HasForeignKey(pg => pg.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 7. VendorCategory (Branch-Based)
            builder.Entity<VendorCategory>(b =>
            {
                b.ToTable("VendorCategories");
                b.HasKey(vc => vc.Id);
                b.Property(vc => vc.Code).HasMaxLength(50).IsRequired();
                b.Property(vc => vc.NameAr).HasMaxLength(200).IsRequired();
                b.Property(vc => vc.NameEn).HasMaxLength(200).IsRequired();
                b.Property(vc => vc.IsDefault).HasDefaultValue(false);

                b.HasIndex(vc => new { vc.BranchId, vc.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_VendorCategories_BranchId_Code");

                b.HasOne(vc => vc.Branch)
                    .WithMany()
                    .HasForeignKey(vc => vc.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(vc => vc.ControlAccount)
                    .WithMany()
                    .HasForeignKey(vc => vc.ControlAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 8. Vendor (Branch-Based)
            builder.Entity<Vendor>(b =>
            {
                b.ToTable("Vendors");
                b.HasKey(v => v.Id);
                b.Property(v => v.Code).HasMaxLength(50).IsRequired();
                b.Property(v => v.NameAr).HasMaxLength(200).IsRequired();
                b.Property(v => v.NameEn).HasMaxLength(200).IsRequired();
                b.Property(v => v.Address).HasMaxLength(500);
                b.Property(v => v.TaxNumber).HasMaxLength(50);
                b.Property(v => v.CommercialRegister).HasMaxLength(50);
                b.Property(v => v.TaxPayerType).HasMaxLength(50);
                b.Property(v => v.Phone).HasMaxLength(50);
                b.Property(v => v.Mobile).HasMaxLength(50);
                b.Ignore(v => v.Mobile1);
                b.Property(v => v.Mobile2).HasMaxLength(50);
                b.Property(v => v.Email).HasMaxLength(100);
                b.Property(v => v.Notes).HasMaxLength(1000);

                b.HasIndex(v => new { v.BranchId, v.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Vendors_BranchId_Code");

                b.HasOne(v => v.Branch)
                    .WithMany()
                    .HasForeignKey(v => v.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.VendorCategory)
                    .WithMany(vc => vc.Vendors)
                    .HasForeignKey(v => v.VendorCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.TaxRate)
                    .WithMany()
                    .HasForeignKey(v => v.TaxRateId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.Governorate)
                    .WithMany()
                    .HasForeignKey(v => v.GovernorateId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.City)
                    .WithMany()
                    .HasForeignKey(v => v.CityId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.Currency)
                    .WithMany()
                    .HasForeignKey(v => v.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.FinancialAccount)
                    .WithMany()
                    .HasForeignKey(v => v.FinancialAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(v => v.PartyGroup)
                    .WithMany(pg => pg.Vendors)
                    .HasForeignKey(v => v.PartyGroupId)
                    .OnDelete(DeleteBehavior.SetNull);

                b.HasIndex(v => v.PartyGroupId)
                    .HasDatabaseName("IX_Vendors_PartyGroupId");
            });

            // 9. Unit (Global)
            builder.Entity<Unit>(b =>
            {
                b.ToTable("Units");
                b.HasKey(u => u.Id);
                b.Property(u => u.Code).HasMaxLength(50).IsRequired();
                b.Property(u => u.NameAr).HasMaxLength(100).IsRequired();
                b.Property(u => u.NameEn).HasMaxLength(100).IsRequired();
                b.HasIndex(u => u.Code).IsUnique().HasDatabaseName("IX_Units_Code");
            });

            // 10. ItemGroup (Global - Hierarchical)
            builder.Entity<ItemGroup>(b =>
            {
                b.ToTable("ItemGroups");
                b.HasKey(ig => ig.Id);
                b.Property(ig => ig.Code).HasMaxLength(50).IsRequired();
                b.Property(ig => ig.NameAr).HasMaxLength(200).IsRequired();
                b.Property(ig => ig.NameEn).HasMaxLength(200).IsRequired();
                b.HasIndex(ig => ig.Code).IsUnique().HasDatabaseName("IX_ItemGroups_Code");

                b.HasOne(ig => ig.ParentGroup)
                    .WithMany(ig => ig.SubGroups)
                    .HasForeignKey(ig => ig.ParentId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 11. Item (Global - StorageLocation field, NO BranchId, NO WarehouseLocation)
            builder.Entity<Item>(b =>
            {
                b.ToTable("Items");
                b.HasKey(i => i.Id);
                b.Property(i => i.Code).HasMaxLength(50).IsRequired();
                b.Property(i => i.Barcode).HasMaxLength(100);
                b.Property(i => i.TaxCode).HasMaxLength(50);
                b.Property(i => i.NameAr).HasMaxLength(200).IsRequired();
                b.Property(i => i.NameEn).HasMaxLength(200).IsRequired();
                b.Property(i => i.StorageLocation).HasMaxLength(200);

                b.HasIndex(i => i.Code).IsUnique().HasDatabaseName("IX_Items_Code");
                b.HasIndex(i => i.Barcode).HasDatabaseName("IX_Items_Barcode");

                b.HasOne(i => i.ItemGroup)
                    .WithMany(ig => ig.Items)
                    .HasForeignKey(i => i.ItemGroupId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(i => i.TaxRate)
                    .WithMany()
                    .HasForeignKey(i => i.TaxRateId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 11b. TaxRate (Global Tax Rates lookup table)
            builder.Entity<TaxRate>(b =>
            {
                b.ToTable("TaxRates");
                b.HasKey(t => t.Id);
                b.Property(t => t.Code).HasMaxLength(50).IsRequired();
                b.Property(t => t.NameAr).HasMaxLength(200).IsRequired();
                b.Property(t => t.NameEn).HasMaxLength(200).IsRequired();
                b.Property(t => t.Rate).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.HasIndex(t => t.Code).IsUnique().HasDatabaseName("IX_TaxRates_Code");
            });

            // 12. ItemUnit (Global - ItemId + UnitId Unique)
            builder.Entity<ItemUnit>(b =>
            {
                b.ToTable("ItemUnits");
                b.HasKey(iu => iu.Id);
                b.Property(iu => iu.ConversionFactor).HasColumnType("decimal(18, 4)").IsRequired();
                b.Property(iu => iu.SalesPrice).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(iu => iu.PurchasePrice).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(iu => new { iu.ItemId, iu.UnitId })
                    .IsUnique()
                    .HasDatabaseName("IX_ItemUnits_ItemId_UnitId");

                b.HasOne(iu => iu.Item)
                    .WithMany(i => i.ItemUnits)
                    .HasForeignKey(iu => iu.ItemId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(iu => iu.Unit)
                    .WithMany(u => u.ItemUnits)
                    .HasForeignKey(iu => iu.UnitId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 13. Warehouse (Branch-Based)
            builder.Entity<Warehouse>(b =>
            {
                b.ToTable("Warehouses");
                b.HasKey(w => w.Id);
                b.Property(w => w.Code).HasMaxLength(50).IsRequired();
                b.Property(w => w.NameAr).HasMaxLength(200).IsRequired();
                b.Property(w => w.NameEn).HasMaxLength(200).IsRequired();

                b.HasIndex(w => new { w.BranchId, w.Code })
                    .IsUnique()
                    .HasDatabaseName("IX_Warehouses_BranchId_Code");

                b.HasOne(w => w.Branch)
                    .WithMany()
                    .HasForeignKey(w => w.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── AuditLog configuration ────────────────────────────────────────────
            builder.Entity<AuditLog>(b =>
            {
                b.ToTable("AuditLogs");

                // BIGINT IDENTITY primary key
                b.HasKey(a => a.Id);
                b.Property(a => a.Id)
                    .UseIdentityColumn()
                    .ValueGeneratedOnAdd();

                // Column types and max lengths
                b.Property(a => a.TimestampUtc).HasColumnType("datetime2").IsRequired();
                b.Property(a => a.UserId).HasMaxLength(450);
                b.Property(a => a.EmployeeCode).HasMaxLength(50);
                b.Property(a => a.UserName).HasMaxLength(256);
                b.Property(a => a.ScreenCode).HasMaxLength(20);
                b.Property(a => a.ScreenName).HasMaxLength(100);
                b.Property(a => a.ModuleName).HasMaxLength(100);
                b.Property(a => a.EntityName).HasMaxLength(100);
                b.Property(a => a.EntityId).HasMaxLength(100);
                b.Property(a => a.Action).HasMaxLength(50).IsRequired();
                b.Property(a => a.Description).HasMaxLength(500);
                b.Property(a => a.IpAddress).HasMaxLength(50);
                b.Property(a => a.UserAgent).HasMaxLength(500);
                b.Property(a => a.RequestId).HasMaxLength(100);
                b.Property(a => a.CorrelationId).HasMaxLength(100);
                b.Property(a => a.HttpMethod).HasMaxLength(10);
                b.Property(a => a.RequestPath).HasMaxLength(500);
                b.Property(a => a.ErrorMessage).HasMaxLength(2000);

                // JSON columns – nvarchar(max)
                b.Property(a => a.OldValues).HasColumnType("nvarchar(max)");
                b.Property(a => a.NewValues).HasColumnType("nvarchar(max)");
                b.Property(a => a.ChangedValues).HasColumnType("nvarchar(max)");

                // ─── Indexes ──────────────────────────────────────────────────────
                b.HasIndex(a => a.TimestampUtc).HasDatabaseName("IX_AuditLogs_TimestampUtc");
                b.HasIndex(a => a.Success).HasDatabaseName("IX_AuditLogs_Success");
                b.HasIndex(a => new { a.BranchId, a.TimestampUtc }).HasDatabaseName("IX_AuditLogs_Branch_Timestamp");
                b.HasIndex(a => new { a.UserId, a.TimestampUtc }).HasDatabaseName("IX_AuditLogs_User_Timestamp");
                b.HasIndex(a => new { a.ScreenCode, a.TimestampUtc }).HasDatabaseName("IX_AuditLogs_Screen_Timestamp");
                b.HasIndex(a => new { a.EntityName, a.EntityId }).HasDatabaseName("IX_AuditLogs_Entity");
                b.HasIndex(a => new { a.CompanyId, a.BranchId, a.TimestampUtc }).HasDatabaseName("IX_AuditLogs_Company_Branch_Timestamp");
                b.HasIndex(a => new { a.Action, a.Success, a.TimestampUtc }).HasDatabaseName("IX_AuditLogs_Action_Success_Timestamp");
            });

            // ─── CodeSequences ──────────────────────────────────────────────────
            builder.Entity<CodeSequence>(b =>
            {
                b.ToTable("CodeSequences");
                b.HasKey(cs => cs.Id);
                b.Property(cs => cs.EntityName).HasMaxLength(50).IsRequired();
                b.Property(cs => cs.Prefix).HasMaxLength(10).IsRequired();
                b.Property(cs => cs.LastNumber).HasDefaultValue(0);
                b.Property(cs => cs.PaddingLength).HasDefaultValue(6);
                b.Property(cs => cs.IsAuto).HasDefaultValue(true);
                b.Property(cs => cs.IsManualAllowed).HasDefaultValue(true);

                b.HasIndex(cs => new { cs.EntityName, cs.BranchId })
                    .IsUnique()
                    .HasDatabaseName("IX_CodeSequences_EntityName_BranchId");

                b.HasOne(cs => cs.Branch)
                    .WithMany()
                    .HasForeignKey(cs => cs.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 4 – Core Accounting Configurations ─────────────────────────────
            // 1. GLAccount (Unified Chart of Accounts - Hierarchical)
            builder.Entity<GLAccount>(b =>
            {
                b.ToTable("GLAccounts");
                b.HasKey(a => a.Id);
                b.Property(a => a.Code).HasMaxLength(50).IsRequired();
                b.Property(a => a.NameAr).HasMaxLength(200).IsRequired();
                b.Property(a => a.NameEn).HasMaxLength(200).IsRequired();
                b.Property(a => a.Level).HasDefaultValue(1);
                b.Property(a => a.IsGroup).HasDefaultValue(false);
                b.Property(a => a.IsControlAccount).HasDefaultValue(false);
                b.Property(a => a.IsReconciliationAccount).HasDefaultValue(false);
                b.Property(a => a.RequiresCostCenter).HasDefaultValue(false);
                b.Property(a => a.IsActive).HasDefaultValue(true);

                b.HasIndex(a => a.Code).IsUnique().HasDatabaseName("IX_GLAccounts_Code");
                b.HasIndex(a => a.ParentId).HasDatabaseName("IX_GLAccounts_ParentId");
                b.HasIndex(a => a.IsGroup).HasDatabaseName("IX_GLAccounts_IsGroup");
                b.HasIndex(a => a.BranchId).HasDatabaseName("IX_GLAccounts_BranchId");
                b.HasIndex(a => new { a.IsControlAccount, a.SubLedgerType }).HasDatabaseName("IX_GLAccounts_Control_SubLedger");

                b.HasOne(a => a.Parent)
                    .WithMany(a => a.Children)
                    .HasForeignKey(a => a.ParentId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Currency)
                    .WithMany()
                    .HasForeignKey(a => a.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Branch)
                    .WithMany()
                    .HasForeignKey(a => a.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(a => CurrentBranchId <= 0 || a.BranchId == null || a.BranchId == CurrentBranchId);
            });

            // 3. AccountPermission
            builder.Entity<AccountPermission>(b =>
            {
                b.ToTable("AccountPermissions");
                b.HasKey(p => p.Id);
                b.Property(p => p.UserId).HasMaxLength(450).IsRequired();
                b.HasIndex(p => new { p.AccountId, p.UserId }).IsUnique().HasDatabaseName("IX_AccountPermissions_Account_User");

                b.HasOne(p => p.Account)
                    .WithMany(a => a.Permissions)
                    .HasForeignKey(p => p.AccountId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            // 4. CostCenter (Hierarchical)
            builder.Entity<CostCenter>(b =>
            {
                b.ToTable("CostCenters");
                b.HasKey(c => c.Id);
                b.Property(c => c.Code).HasMaxLength(50).IsRequired();
                b.Property(c => c.NameAr).HasMaxLength(200).IsRequired();
                b.Property(c => c.NameEn).HasMaxLength(200).IsRequired();
                b.HasIndex(c => c.Code).IsUnique().HasDatabaseName("IX_CostCenters_Code");

                b.HasOne(c => c.Parent)
                    .WithMany(c => c.Children)
                    .HasForeignKey(c => c.ParentId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 5. JournalEntryHeader (Branch-Isolated & Auditable)
            builder.Entity<JournalEntryHeader>(b =>
            {
                b.ToTable("JournalEntryHeaders");
                b.HasKey(h => h.Id);
                b.Property(h => h.EntryNumber).HasMaxLength(50).IsRequired();
                b.Property(h => h.ReferenceNumber).HasMaxLength(100);
                b.Property(h => h.Description).HasMaxLength(500).IsRequired();
                b.Property(h => h.Notes).HasMaxLength(2000);
                b.Property(h => h.TotalDebitLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(h => h.TotalCreditLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(h => h.PostedByUserId).HasMaxLength(450);

                b.HasIndex(h => new { h.BranchId, h.EntryNumber }).IsUnique().HasDatabaseName("IX_JournalEntryHeaders_Branch_Number");
                b.HasIndex(h => new { h.BranchId, h.FiscalYearId, h.EntryDate }).HasDatabaseName("IX_JournalEntryHeaders_Branch_FY_Date");
                b.HasIndex(h => new { h.BranchId, h.Status, h.EntryDate }).HasDatabaseName("IX_JournalEntryHeaders_Branch_Status_Date");
                b.HasIndex(h => new { h.Status, h.EntryDate }).HasDatabaseName("IX_JournalEntryHeaders_Status_Date");
                b.HasIndex(h => new { h.SourceDocumentType, h.SourceDocumentId }).HasDatabaseName("IX_JournalEntryHeaders_SourceDoc");

                b.HasOne(h => h.Branch)
                    .WithMany()
                    .HasForeignKey(h => h.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.FiscalYear)
                    .WithMany()
                    .HasForeignKey(h => h.FiscalYearId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // 6. JournalEntryLine (Multi-Currency & Sub-Ledger)
            builder.Entity<JournalEntryLine>(b =>
            {
                b.ToTable("JournalEntryLines");
                b.HasKey(l => l.Id);
                b.Property(l => l.Description).HasMaxLength(500).IsRequired();
                b.Property(l => l.Notes).HasMaxLength(1000);

                b.Property(l => l.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(l => l.DebitForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(l => l.CreditForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(l => l.DebitLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(l => l.CreditLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(l => new { l.JournalEntryHeaderId, l.LineNumber }).IsUnique().HasDatabaseName("IX_JournalEntryLines_Header_LineNumber");
                b.HasIndex(l => new { l.AccountId, l.SubLedgerType, l.SubLedgerId }).HasDatabaseName("IX_JournalEntryLines_Account_SubLedger");
                b.HasIndex(l => new { l.AccountId, l.CurrencyId }).HasDatabaseName("IX_JournalEntryLines_Account_Currency");
                b.HasIndex(l => new { l.SubLedgerType, l.SubLedgerId, l.CurrencyId }).HasDatabaseName("IX_JournalEntryLines_SubLedger_Currency");

                b.HasOne(l => l.JournalEntryHeader)
                    .WithMany(h => h.Lines)
                    .HasForeignKey(l => l.JournalEntryHeaderId)
                    .OnDelete(DeleteBehavior.Cascade);

                b.HasOne(l => l.Account)
                    .WithMany(a => a.JournalEntryLines)
                    .HasForeignKey(l => l.AccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Currency)
                    .WithMany()
                    .HasForeignKey(l => l.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.CostCenter)
                    .WithMany(c => c.JournalEntryLines)
                    .HasForeignKey(l => l.CostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(l => CurrentBranchId <= 0 || (l.JournalEntryHeader != null && l.JournalEntryHeader.BranchId == CurrentBranchId));
            });

            // ─── Phase 5 – Cash & Bank Voucher Module Configurations ────────────────
            builder.Entity<Bank>(b =>
            {
                b.ToTable("Banks");
                b.HasKey(x => x.Id);
                b.Property(x => x.Code).HasMaxLength(20).IsRequired();
                b.Property(x => x.NameAr).HasMaxLength(150).IsRequired();
                b.Property(x => x.NameEn).HasMaxLength(150).IsRequired();
                b.Property(x => x.SwiftCode).HasMaxLength(20);
                b.HasIndex(x => x.Code).IsUnique().HasDatabaseName("IX_Banks_Code");
                b.HasIndex(x => x.IsActive).HasDatabaseName("IX_Banks_IsActive");
            });

            builder.Entity<VoucherHeader>(b =>
            {
                b.ToTable("VoucherHeaders");
                b.HasKey(h => h.Id);

                b.Property(h => h.VoucherNumber).HasMaxLength(50).IsRequired();
                b.Property(h => h.ReferenceNumber).HasMaxLength(100);
                b.Property(h => h.Notes).HasMaxLength(1000);
                b.Property(h => h.ChequeNumber).HasMaxLength(50);
                b.Property(h => h.BankName).HasMaxLength(150);

                b.Property(h => h.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(h => h.TotalAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(h => h.TotalAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                // Uniqueness per Branch + Fiscal Year + Voucher Type + Voucher Number
                b.HasIndex(h => new { h.BranchId, h.FiscalYearId, h.VoucherType, h.VoucherNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_VoucherHeaders_Branch_Fiscal_Type_Num");

                // Keyset Navigation composite index (First/Previous/Next/Last)
                b.HasIndex(h => new { h.BranchId, h.FiscalYearId, h.VoucherType, h.VoucherDate, h.Id })
                    .HasDatabaseName("IX_VoucherHeaders_Nav");

                b.HasIndex(h => h.VoucherDate).HasDatabaseName("IX_VoucherHeaders_VoucherDate");
                b.HasIndex(h => h.Status).HasDatabaseName("IX_VoucherHeaders_Status");
                b.HasIndex(h => h.CashBankAccountId).HasDatabaseName("IX_VoucherHeaders_CashBankAccountId");
                b.HasIndex(h => h.JournalEntryHeaderId).HasDatabaseName("IX_VoucherHeaders_JournalEntryHeaderId");

                b.HasOne(h => h.Branch)
                    .WithMany()
                    .HasForeignKey(h => h.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.FiscalYear)
                    .WithMany()
                    .HasForeignKey(h => h.FiscalYearId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.CashBankAccount)
                    .WithMany()
                    .HasForeignKey(h => h.CashBankAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.Currency)
                    .WithMany()
                    .HasForeignKey(h => h.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.JournalEntryHeader)
                    .WithMany()
                    .HasForeignKey(h => h.JournalEntryHeaderId)
                    .OnDelete(DeleteBehavior.SetNull);

                b.HasMany(h => h.Lines)
                    .WithOne(l => l.VoucherHeader)
                    .HasForeignKey(l => l.VoucherHeaderId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<VoucherLine>(b =>
            {
                b.ToTable("VoucherLines");
                b.HasKey(l => l.Id);

                b.Property(l => l.Description).HasMaxLength(500);
                b.Property(l => l.Notes).HasMaxLength(500);
                b.Property(l => l.ChequeNumber).HasMaxLength(50);
                b.Property(l => l.BankName).HasMaxLength(150);
                b.Property(l => l.DrawerName).HasMaxLength(200);

                b.Property(l => l.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(l => l.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(l => new { l.VoucherHeaderId, l.LineNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_VoucherLines_Header_LineNumber");

                b.HasIndex(l => l.AccountId).HasDatabaseName("IX_VoucherLines_AccountId");
                b.HasIndex(l => new { l.LineType, l.SubLedgerId }).HasDatabaseName("IX_VoucherLines_LineType_SubLedgerId");
                b.HasIndex(l => new { l.ChequeNumber, l.BankId }).HasDatabaseName("IX_VoucherLines_ChequeNumber_BankId");
                b.HasIndex(l => new { l.PaymentMethod, l.ChequeStatus, l.DueDate }).HasDatabaseName("IX_VoucherLines_PaymentMethod_Status_DueDate");

                b.HasOne(l => l.VoucherHeader)
                    .WithMany(h => h.Lines)
                    .HasForeignKey(l => l.VoucherHeaderId)
                    .OnDelete(DeleteBehavior.Cascade);

                b.HasOne(l => l.Account)
                    .WithMany()
                    .HasForeignKey(l => l.AccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.CostCenter)
                    .WithMany()
                    .HasForeignKey(l => l.CostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Bank)
                    .WithMany()
                    .HasForeignKey(l => l.BankId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(l => CurrentBranchId <= 0 || (l.VoucherHeader != null && l.VoucherHeader.BranchId == CurrentBranchId));
            });

            // 4. UserPaymentMethodPermission
            builder.Entity<UserPaymentMethodPermission>(b =>
            {
                b.ToTable("UserPaymentMethodPermissions");
                b.HasKey(p => p.Id);
                b.Property(p => p.UserId).HasMaxLength(450).IsRequired();
                b.HasIndex(p => new { p.UserId, p.VoucherType, p.PaymentMethod })
                    .IsUnique()
                    .HasDatabaseName("IX_UserPaymentMethodPermissions_User_Type_Method");
            });

            // ─── Cheque Lifecycle Module Configurations ────────────────────────────
            builder.Entity<IncomingChequeReceipt>(b =>
            {
                b.ToTable("IncomingChequeReceipts");
                b.HasKey(r => r.Id);

                b.Property(r => r.ReceiptNumber).HasMaxLength(50).IsRequired();
                b.Property(r => r.Notes).HasMaxLength(1000);
                b.Property(r => r.AttachmentPath).HasMaxLength(500);
                b.Property(r => r.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(r => r.TotalAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(r => r.TotalAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(r => new { r.BranchId, r.FiscalYearId, r.ReceiptNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_IncomingChequeReceipts_Branch_FY_Number");
                b.HasIndex(r => new { r.BranchId, r.ReceiptDate }).HasDatabaseName("IX_IncomingChequeReceipts_Branch_Date");
                b.HasIndex(r => r.CustomerId).HasDatabaseName("IX_IncomingChequeReceipts_CustomerId");

                b.HasOne(r => r.Branch).WithMany().HasForeignKey(r => r.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.FiscalYear).WithMany().HasForeignKey(r => r.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Customer).WithMany().HasForeignKey(r => r.CustomerId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.CustomerAccount).WithMany().HasForeignKey(r => r.CustomerAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.ReceivedAccount).WithMany().HasForeignKey(r => r.ReceivedAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Currency).WithMany().HasForeignKey(r => r.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.JournalEntryHeader).WithMany().HasForeignKey(r => r.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<Cheque>(b =>
            {
                b.ToTable("Cheques");
                b.HasKey(c => c.Id);

                b.Property(c => c.ChequeNumber).HasMaxLength(50).IsRequired();
                b.Property(c => c.BankName).HasMaxLength(150);
                b.Property(c => c.BankBranchName).HasMaxLength(150);
                b.Property(c => c.DrawerName).HasMaxLength(200);
                b.Property(c => c.CancellationReason).HasMaxLength(500);
                b.Property(c => c.Notes).HasMaxLength(1000);
                b.Property(c => c.AttachmentPath).HasMaxLength(500);

                b.Property(c => c.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(c => c.OriginalAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.OriginalAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.CollectedAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.CollectedAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.ReturnedAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.ReturnedAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.RemainingAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.RemainingAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(c => c.VoucherLineId)
                    .IsUnique()
                    .HasFilter("[VoucherLineId] IS NOT NULL")
                    .HasDatabaseName("IX_Cheques_VoucherLineId");
                b.HasIndex(c => c.IncomingChequeReceiptId).HasDatabaseName("IX_Cheques_IncomingChequeReceiptId");
                b.HasIndex(c => new { c.BranchId, c.Status, c.DueDate }).HasDatabaseName("IX_Cheques_Branch_Status_DueDate");
                b.HasIndex(c => new { c.BranchId, c.ChequeNumber }).HasDatabaseName("IX_Cheques_Branch_ChequeNumber");
                b.HasIndex(c => c.VoucherHeaderId).HasDatabaseName("IX_Cheques_VoucherHeaderId");
                b.HasIndex(c => c.CustomerId).HasDatabaseName("IX_Cheques_CustomerId");
                b.HasIndex(c => c.ChequeDate).HasDatabaseName("IX_Cheques_ChequeDate");
                b.HasIndex(c => c.DepositBankAccountId).HasDatabaseName("IX_Cheques_DepositBankAccountId");

                b.HasOne(c => c.Branch).WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.FiscalYear).WithMany().HasForeignKey(c => c.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.VoucherHeader).WithMany().HasForeignKey(c => c.VoucherHeaderId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.VoucherLine).WithMany().HasForeignKey(c => c.VoucherLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.IncomingChequeReceipt).WithMany(r => r.Cheques).HasForeignKey(c => c.IncomingChequeReceiptId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Customer).WithMany().HasForeignKey(c => c.CustomerId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.CustomerAccount).WithMany().HasForeignKey(c => c.CustomerAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.ReceivedAccount).WithMany().HasForeignKey(c => c.ReceivedAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Bank).WithMany().HasForeignKey(c => c.BankId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Currency).WithMany().HasForeignKey(c => c.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.CurrentDeposit).WithMany().HasForeignKey(c => c.CurrentDepositId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.DepositBank).WithMany().HasForeignKey(c => c.DepositBankId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.DepositBankAccount).WithMany().HasForeignKey(c => c.DepositBankAccountId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ChequeDeposit>(b =>
            {
                b.ToTable("ChequeDeposits");
                b.HasKey(d => d.Id);

                b.Property(d => d.DepositNumber).HasMaxLength(50).IsRequired();
                b.Property(d => d.DepositSlipNumber).HasMaxLength(100);
                b.Property(d => d.AttachmentPath).HasMaxLength(500);
                b.Property(d => d.Notes).HasMaxLength(1000);
                b.Property(d => d.TotalAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(d => d.TotalAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(d => new { d.BranchId, d.FiscalYearId, d.DepositNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_ChequeDeposits_Branch_FY_Number");
                b.HasIndex(d => new { d.BranchId, d.DepositDate }).HasDatabaseName("IX_ChequeDeposits_Branch_Date");

                b.HasOne(d => d.Branch).WithMany().HasForeignKey(d => d.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.FiscalYear).WithMany().HasForeignKey(d => d.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.Bank).WithMany().HasForeignKey(d => d.BankId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.BankAccount).WithMany().HasForeignKey(d => d.BankAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.UnderCollectionAccount).WithMany().HasForeignKey(d => d.UnderCollectionAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.JournalEntryHeader).WithMany().HasForeignKey(d => d.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ChequeDepositLine>(b =>
            {
                b.ToTable("ChequeDepositLines");
                b.HasKey(l => l.Id);

                b.Property(l => l.Notes).HasMaxLength(500);
                b.Property(l => l.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(l => l.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(l => new { l.ChequeDepositId, l.ChequeId })
                    .IsUnique()
                    .HasDatabaseName("IX_ChequeDepositLines_Deposit_Cheque");

                b.HasOne(l => l.ChequeDeposit).WithMany(d => d.Lines).HasForeignKey(l => l.ChequeDepositId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(l => l.Cheque).WithMany(c => c.DepositLines).HasForeignKey(l => l.ChequeId).OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(l => CurrentBranchId <= 0 || (l.ChequeDeposit != null && l.ChequeDeposit.BranchId == CurrentBranchId));
            });

            builder.Entity<ChequeCollection>(b =>
            {
                b.ToTable("ChequeCollections");
                b.HasKey(c => c.Id);

                b.Property(c => c.CollectionNumber).HasMaxLength(50).IsRequired();
                b.Property(c => c.BankReferenceNumber).HasMaxLength(100);
                b.Property(c => c.Notes).HasMaxLength(1000);
                b.Property(c => c.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(c => c.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.ReturnedAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.ReturnedAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(c => new { c.BranchId, c.FiscalYearId, c.CollectionNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_ChequeCollections_Branch_FY_Number");
                b.HasIndex(c => new { c.ChequeId, c.CollectionDate }).HasDatabaseName("IX_ChequeCollections_Cheque_Date");

                b.HasOne(c => c.Branch).WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.FiscalYear).WithMany().HasForeignKey(c => c.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Cheque).WithMany(ch => ch.Collections).HasForeignKey(c => c.ChequeId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.TargetAccount).WithMany().HasForeignKey(c => c.TargetAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.SourceAccount).WithMany().HasForeignKey(c => c.SourceAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Currency).WithMany().HasForeignKey(c => c.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.JournalEntryHeader).WithMany().HasForeignKey(c => c.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ChequeReturn>(b =>
            {
                b.ToTable("ChequeReturns");
                b.HasKey(r => r.Id);

                b.Property(r => r.ReturnNumber).HasMaxLength(50).IsRequired();
                b.Property(r => r.ReturnReason).HasMaxLength(500).IsRequired();
                b.Property(r => r.Notes).HasMaxLength(1000);
                b.Property(r => r.AttachmentPath).HasMaxLength(500);
                b.Property(r => r.BankFeeAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(r => r.BankFeeAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(r => r.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(r => r.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(r => r.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(r => new { r.BranchId, r.FiscalYearId, r.ReturnNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_ChequeReturns_Branch_FY_Number");
                b.HasIndex(r => new { r.ChequeId, r.ReturnDate }).HasDatabaseName("IX_ChequeReturns_Cheque_Date");

                b.HasOne(r => r.Branch).WithMany().HasForeignKey(r => r.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.FiscalYear).WithMany().HasForeignKey(r => r.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Cheque).WithMany(ch => ch.Returns).HasForeignKey(r => r.ChequeId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.ChequeCollection).WithMany().HasForeignKey(r => r.ChequeCollectionId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Bank).WithMany().HasForeignKey(r => r.BankId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.BankFeeAccount).WithMany().HasForeignKey(r => r.BankFeeAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Currency).WithMany().HasForeignKey(r => r.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.JournalEntryHeader).WithMany().HasForeignKey(r => r.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ChequeHistory>(b =>
            {
                b.ToTable("ChequeHistories");
                b.HasKey(h => h.Id);

                b.Property(h => h.ReferenceType).HasMaxLength(50);
                b.Property(h => h.ReferenceNumber).HasMaxLength(50);
                b.Property(h => h.Notes).HasMaxLength(1000);
                b.Property(h => h.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(h => h.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(h => new { h.ChequeId, h.OperationDate }).HasDatabaseName("IX_ChequeHistories_Cheque_Date");

                b.HasOne(h => h.Cheque).WithMany(c => c.Histories).HasForeignKey(h => h.ChequeId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(h => h.Account).WithMany().HasForeignKey(h => h.AccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.JournalEntryHeader).WithMany().HasForeignKey(h => h.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(h => CurrentBranchId <= 0 || h.BranchId == CurrentBranchId);
            });

            // ─── Outgoing Vendor Cheques (أوراق الدفع) ────────────────────────────
            builder.Entity<OutgoingChequeIssue>(b =>
            {
                b.ToTable("OutgoingChequeIssues");
                b.HasKey(i => i.Id);

                b.Property(i => i.IssueNumber).HasMaxLength(50).IsRequired();
                b.Property(i => i.Notes).HasMaxLength(1000);
                b.Property(i => i.AttachmentPath).HasMaxLength(500);
                b.Property(i => i.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(i => i.TotalAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(i => i.TotalAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(i => new { i.BranchId, i.FiscalYearId, i.IssueNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_OutgoingChequeIssues_Branch_FY_Number");
                b.HasIndex(i => new { i.BranchId, i.IssueDate }).HasDatabaseName("IX_OutgoingChequeIssues_Branch_Date");
                b.HasIndex(i => i.VendorId).HasDatabaseName("IX_OutgoingChequeIssues_VendorId");

                b.HasOne(i => i.Branch).WithMany().HasForeignKey(i => i.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.FiscalYear).WithMany().HasForeignKey(i => i.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.Vendor).WithMany().HasForeignKey(i => i.VendorId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.VendorAccount).WithMany().HasForeignKey(i => i.VendorAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.NotesPayableAccount).WithMany().HasForeignKey(i => i.NotesPayableAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.Currency).WithMany().HasForeignKey(i => i.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(i => i.JournalEntryHeader).WithMany().HasForeignKey(i => i.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<OutgoingCheque>(b =>
            {
                b.ToTable("OutgoingCheques");
                b.HasKey(c => c.Id);

                b.Property(c => c.ChequeNumber).HasMaxLength(50).IsRequired();
                b.Property(c => c.BankName).HasMaxLength(150);
                b.Property(c => c.PayeeName).HasMaxLength(200);
                b.Property(c => c.ClearanceReference).HasMaxLength(100);
                b.Property(c => c.ReturnReason).HasMaxLength(500);
                b.Property(c => c.CancellationReason).HasMaxLength(500);
                b.Property(c => c.Notes).HasMaxLength(1000);
                b.Property(c => c.AttachmentPath).HasMaxLength(500);
                b.Property(c => c.ExchangeRate).HasColumnType("decimal(18, 6)").HasDefaultValue(1.000000m);
                b.Property(c => c.AmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.AmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.BankFeeAmountForeign).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);
                b.Property(c => c.BankFeeAmountLocal).HasColumnType("decimal(18, 4)").HasDefaultValue(0m);

                b.HasIndex(c => new { c.BranchId, c.Status, c.DueDate }).HasDatabaseName("IX_OutgoingCheques_Branch_Status_DueDate");
                b.HasIndex(c => new { c.BranchId, c.ChequeNumber }).HasDatabaseName("IX_OutgoingCheques_Branch_ChequeNumber");
                b.HasIndex(c => c.VendorId).HasDatabaseName("IX_OutgoingCheques_VendorId");

                b.HasOne(c => c.Branch).WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.FiscalYear).WithMany().HasForeignKey(c => c.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.OutgoingChequeIssue).WithMany(i => i.Cheques).HasForeignKey(c => c.OutgoingChequeIssueId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Vendor).WithMany().HasForeignKey(c => c.VendorId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.VendorAccount).WithMany().HasForeignKey(c => c.VendorAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.NotesPayableAccount).WithMany().HasForeignKey(c => c.NotesPayableAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Bank).WithMany().HasForeignKey(c => c.BankId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.BankAccount).WithMany().HasForeignKey(c => c.BankAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.ClearedBankAccount).WithMany().HasForeignKey(c => c.ClearedBankAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Currency).WithMany().HasForeignKey(c => c.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.ClearanceJournalEntry).WithMany().HasForeignKey(c => c.ClearanceJournalEntryId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.ReturnJournalEntry).WithMany().HasForeignKey(c => c.ReturnJournalEntryId).OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 7 – Universal Transaction Types & Document Engine ───────────────
            builder.Entity<TransactionType>(b =>
            {
                b.ToTable("TransactionTypes");
                b.HasKey(t => t.Id);
                b.Property(t => t.Code).HasMaxLength(50).IsRequired();
                b.Property(t => t.NameAr).HasMaxLength(150).IsRequired();
                b.Property(t => t.NameEn).HasMaxLength(150).IsRequired();
                b.Property(t => t.CodeSequencePrefix).HasMaxLength(20).IsRequired();
                b.Property(t => t.RowVersion).IsRowVersion();

                b.HasIndex(t => t.Code).IsUnique().HasDatabaseName("IX_TransactionTypes_Code");
                b.HasIndex(t => new { t.Module, t.IsActive }).HasDatabaseName("IX_TransactionTypes_Module_IsActive");

                b.HasOne(t => t.DefaultWarehouse).WithMany().HasForeignKey(t => t.DefaultWarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.Branch).WithMany().HasForeignKey(t => t.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultCustomer).WithMany().HasForeignKey(t => t.DefaultCustomerId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultVendor).WithMany().HasForeignKey(t => t.DefaultVendorId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultCashBankAccount).WithMany().HasForeignKey(t => t.DefaultCashBankAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultDebitAccount).WithMany().HasForeignKey(t => t.DefaultDebitAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultCreditAccount).WithMany().HasForeignKey(t => t.DefaultCreditAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultTaxAccount).WithMany().HasForeignKey(t => t.DefaultTaxAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultDiscountAccount).WithMany().HasForeignKey(t => t.DefaultDiscountAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultCogsAccount).WithMany().HasForeignKey(t => t.DefaultCogsAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(t => t.DefaultInventoryAccount).WithMany().HasForeignKey(t => t.DefaultInventoryAccountId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<UserTransactionTypePermission>(b =>
            {
                b.ToTable("UserTransactionTypePermissions");
                b.HasKey(p => p.Id);
                b.Property(p => p.UserId).HasMaxLength(450).IsRequired();
                b.HasIndex(p => new { p.UserId, p.TransactionTypeId }).IsUnique().HasDatabaseName("IX_UserTransactionTypePermissions_User_Type");

                b.HasOne(p => p.TransactionType)
                    .WithMany(t => t.UserPermissions)
                    .HasForeignKey(p => p.TransactionTypeId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<RoleTransactionTypePermission>(b =>
            {
                b.ToTable("RoleTransactionTypePermissions");
                b.HasKey(p => p.Id);
                b.Property(p => p.RoleId).HasMaxLength(450).IsRequired();
                b.HasIndex(p => new { p.RoleId, p.TransactionTypeId }).IsUnique().HasDatabaseName("IX_RoleTransactionTypePermissions_Role_Type");

                b.HasOne(p => p.TransactionType)
                    .WithMany(t => t.RolePermissions)
                    .HasForeignKey(p => p.TransactionTypeId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<TransactionTypeConversion>(b =>
            {
                b.ToTable("TransactionTypeConversions");
                b.HasKey(c => c.Id);
                b.HasIndex(c => new { c.SourceTransactionTypeId, c.TargetTransactionTypeId })
                    .IsUnique()
                    .HasDatabaseName("IX_TransactionTypeConversions_Source_Target");

                b.HasOne(c => c.SourceTransactionType)
                    .WithMany(t => t.SourceConversions)
                    .HasForeignKey(c => c.SourceTransactionTypeId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.TargetTransactionType)
                    .WithMany(t => t.TargetConversions)
                    .HasForeignKey(c => c.TargetTransactionTypeId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ItemSerialNumber>(b =>
            {
                b.ToTable("ItemSerialNumbers");
                b.HasKey(s => s.Id);
                b.Property(s => s.SerialNumber).HasMaxLength(100).IsRequired();
                b.Property(s => s.RowVersion).IsRowVersion();
                b.Property(s => s.CurrentPartyType).HasMaxLength(50);
                b.Property(s => s.CurrentPartyName).HasMaxLength(200);
                b.Property(s => s.AssetTag).HasMaxLength(100);
                b.Property(s => s.SourceDocType).HasMaxLength(50);
                b.Property(s => s.OutDocType).HasMaxLength(50);
                b.Property(s => s.UnitCost).HasPrecision(18, 4);
                b.Property(s => s.Notes).HasMaxLength(500);

                b.HasIndex(s => new { s.ItemId, s.SerialNumber }).IsUnique().HasDatabaseName("IX_ItemSerialNumbers_Item_Serial");
                b.HasIndex(s => new { s.BranchId, s.WarehouseId, s.ItemId, s.Status }).HasDatabaseName("IX_ItemSerialNumbers_Stock_Lookup");
                b.HasIndex(s => s.SerialNumber).HasDatabaseName("IX_ItemSerialNumbers_SerialNumber");
                b.HasIndex(s => s.SourceDocId).HasDatabaseName("IX_ItemSerialNumbers_SourceDocId");
                b.HasIndex(s => s.OutDocId).HasDatabaseName("IX_ItemSerialNumbers_OutDocId");

                b.HasOne(s => s.Item).WithMany().HasForeignKey(s => s.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(s => s.Branch).WithMany().HasForeignKey(s => s.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(s => s.Warehouse).WithMany().HasForeignKey(s => s.WarehouseId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ItemSerialMovement>(b =>
            {
                b.ToTable("ItemSerialMovements");
                b.HasKey(m => m.Id);
                b.Property(m => m.SerialNumber).HasMaxLength(100).IsRequired();
                b.Property(m => m.DocumentType).HasMaxLength(50);
                b.Property(m => m.DocumentNumber).HasMaxLength(50);
                b.Property(m => m.PartyName).HasMaxLength(200);
                b.Property(m => m.Notes).HasMaxLength(500);
                b.Property(m => m.UserId).HasMaxLength(100);

                b.HasIndex(m => new { m.ItemSerialNumberId, m.MovementDate }).HasDatabaseName("IX_ItemSerialMovements_Serial_Date");
                b.HasIndex(m => new { m.ItemId, m.SerialNumber }).HasDatabaseName("IX_ItemSerialMovements_Item_Serial");
                b.HasIndex(m => m.MovementDate).HasDatabaseName("IX_ItemSerialMovements_Date");

                b.HasOne(m => m.ItemSerialNumber)
                    .WithMany(s => s.Movements)
                    .HasForeignKey(m => m.ItemSerialNumberId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(m => m.Item).WithMany().HasForeignKey(m => m.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(m => m.FromBranch).WithMany().HasForeignKey(m => m.FromBranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(m => m.FromWarehouse).WithMany().HasForeignKey(m => m.FromWarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(m => m.ToBranch).WithMany().HasForeignKey(m => m.ToBranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(m => m.ToWarehouse).WithMany().HasForeignKey(m => m.ToWarehouseId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentHeader>(b =>
            {
                b.ToTable("DocumentHeaders");
                b.HasKey(h => h.Id);
                b.Property(h => h.DocumentNumber).HasMaxLength(50).IsRequired();
                b.Property(h => h.RowVersion).IsRowVersion();

                b.Property(h => h.ExchangeRate).HasPrecision(18, 6);
                b.Property(h => h.TotalAmountBeforeTax).HasPrecision(18, 4);
                b.Property(h => h.DiscountAmount).HasPrecision(18, 4);
                b.Property(h => h.TaxAmount).HasPrecision(18, 4);
                b.Property(h => h.TotalAmountNet).HasPrecision(18, 4);
                b.Property(h => h.PaymentMethod).HasColumnType("tinyint");
                b.Property(h => h.TotalAdditions).HasPrecision(18, 4).HasDefaultValue(0m);
                b.Property(h => h.AccountantNotes).HasMaxLength(2000);
                b.Property(h => h.CommissionAmount).HasPrecision(18, 4);

                b.HasIndex(h => h.SalesmanId).HasDatabaseName("IX_DocumentHeaders_SalesmanId");
                b.HasIndex(h => h.DriverId).HasDatabaseName("IX_DocumentHeaders_DriverId");
                b.HasIndex(h => h.VehicleId).HasDatabaseName("IX_DocumentHeaders_VehicleId");
                b.HasIndex(h => h.CommissionAccountId).HasDatabaseName("IX_DocumentHeaders_CommissionAccountId");

                b.HasIndex(h => new { h.BranchId, h.FiscalYearId, h.TransactionTypeId, h.DocumentNumber })
                    .IsUnique()
                    .HasDatabaseName("IX_DocumentHeaders_Branch_FY_Type_Number");

                // Keyset Navigation composite index (First/Previous/Next/Last)
                b.HasIndex(h => new { h.BranchId, h.FiscalYearId, h.TransactionTypeId, h.DocumentDate, h.Id })
                    .HasDatabaseName("IX_DocumentHeaders_Nav");
                b.HasIndex(h => new { h.DocumentDate, h.Status }).HasDatabaseName("IX_DocumentHeaders_Date_Status");
                b.HasIndex(h => new { h.PartyType, h.PartyId }).HasDatabaseName("IX_DocumentHeaders_Party");
                b.HasIndex(h => new { h.BranchId, h.DocumentDate, h.Id }).HasDatabaseName("IX_DocumentHeaders_Branch_Date_Id");
                b.HasIndex(h => new { h.BranchId, h.DocumentNumber }).HasDatabaseName("IX_DocumentHeaders_Branch_DocNumber");
                b.HasIndex(h => new { h.BranchId, h.Status, h.ConversionStatus }).HasDatabaseName("IX_DocumentHeaders_Branch_Status_Conv");

                b.HasOne(h => h.Branch).WithMany().HasForeignKey(h => h.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.FiscalYear).WithMany().HasForeignKey(h => h.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.TransactionType).WithMany().HasForeignKey(h => h.TransactionTypeId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Warehouse).WithMany().HasForeignKey(h => h.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Currency).WithMany().HasForeignKey(h => h.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.CashBankAccount).WithMany().HasForeignKey(h => h.CashBankAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.JournalEntryHeader).WithMany().HasForeignKey(h => h.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Salesman).WithMany().HasForeignKey(h => h.SalesmanId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Driver).WithMany().HasForeignKey(h => h.DriverId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Vehicle).WithMany().HasForeignKey(h => h.VehicleId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.CommissionAccount).WithMany().HasForeignKey(h => h.CommissionAccountId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentLine>(b =>
            {
                b.ToTable("DocumentLines");
                b.HasKey(l => l.Id);
                b.Property(l => l.ConversionRate).HasPrecision(18, 4);
                b.Property(l => l.Quantity).HasPrecision(18, 4);
                b.Property(l => l.ConvertedQuantity).HasPrecision(18, 4);
                b.Property(l => l.UnitPrice).HasPrecision(18, 4);
                b.Property(l => l.DiscountAmount).HasPrecision(18, 4);
                b.Property(l => l.TaxRate).HasPrecision(18, 4);
                b.Property(l => l.TaxAmount).HasPrecision(18, 4);
                b.Property(l => l.LineTotal).HasPrecision(18, 4);
                b.Property(l => l.UnitCost).HasPrecision(18, 4);
                b.Property(l => l.TotalCost).HasPrecision(18, 4);

                b.HasIndex(l => new { l.DocumentHeaderId, l.LineNumber }).HasDatabaseName("IX_DocumentLines_Header_LineNum");
                b.HasIndex(l => l.ItemId).HasDatabaseName("IX_DocumentLines_ItemId");
                b.HasIndex(l => new { l.ItemId, l.WarehouseId }).HasDatabaseName("IX_DocumentLines_Item_Warehouse");
                b.HasIndex(l => new { l.ItemId, l.DocumentHeaderId }).HasDatabaseName("IX_DocumentLines_Item_DocHeader");

                b.HasOne(l => l.DocumentHeader).WithMany(h => h.Lines).HasForeignKey(l => l.DocumentHeaderId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(l => l.Item).WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.Unit).WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.Warehouse).WithMany().HasForeignKey(l => l.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.CostCenter).WithMany().HasForeignKey(l => l.CostCenterId).OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(l => CurrentBranchId <= 0 || (l.DocumentHeader != null && l.DocumentHeader.BranchId == CurrentBranchId));
            });

            builder.Entity<DocumentLineSerial>(b =>
            {
                b.ToTable("DocumentLineSerials");
                b.HasKey(s => s.Id);
                b.Property(s => s.SerialNumber).HasMaxLength(100).IsRequired();

                b.HasOne(s => s.DocumentLine).WithMany(l => l.Serials).HasForeignKey(s => s.DocumentLineId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(s => s.ItemSerialNumber).WithMany().HasForeignKey(s => s.ItemSerialNumberId).IsRequired(false).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentConversionLink>(b =>
            {
                b.ToTable("DocumentConversionLinks");
                b.HasKey(c => c.Id);
                b.HasIndex(c => new { c.SourceDocumentId, c.TargetDocumentId }).HasDatabaseName("IX_DocumentConversionLinks_Source_Target");
                b.HasIndex(c => c.TargetDocumentId).HasDatabaseName("IX_DocumentConversionLinks_TargetDocumentId");

                b.HasOne(c => c.SourceDocument).WithMany(h => h.TargetLinks).HasForeignKey(c => c.SourceDocumentId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.TargetDocument).WithMany(h => h.SourceLinks).HasForeignKey(c => c.TargetDocumentId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentLineLink>(b =>
            {
                b.ToTable("DocumentLineLinks");
                b.HasKey(l => l.Id);
                b.Property(l => l.ConvertedQuantity).HasPrecision(18, 4);

                b.HasIndex(l => new { l.SourceDocumentLineId, l.TargetDocumentLineId }).HasDatabaseName("IX_DocumentLineLinks_Source_Target");
                b.HasIndex(l => l.TargetDocumentLineId).HasDatabaseName("IX_DocumentLineLinks_TargetDocumentLineId");

                b.HasOne(l => l.SourceDocumentLine).WithMany(sl => sl.TargetLineLinks).HasForeignKey(l => l.SourceDocumentLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.TargetDocumentLine).WithMany(tl => tl.SourceLineLinks).HasForeignKey(l => l.TargetDocumentLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.Item).WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentAdjustment>(b =>
            {
                b.ToTable("DocumentAdjustments");
                b.HasKey(a => a.Id);
                b.Property(a => a.Code).HasMaxLength(50).IsRequired();
                b.Property(a => a.NameAr).HasMaxLength(150).IsRequired();
                b.Property(a => a.NameEn).HasMaxLength(150).IsRequired();
                b.Property(a => a.DefaultValue).HasPrecision(18, 4);
                b.Property(a => a.ExchangeRate).HasPrecision(18, 6).HasDefaultValue(1.0m);
                b.Property(a => a.RowVersion).IsRowVersion();

                b.HasIndex(a => a.Code).IsUnique().HasDatabaseName("IX_DocumentAdjustments_Code");
                b.HasIndex(a => new { a.AdjustmentType, a.IsActive }).HasDatabaseName("IX_DocumentAdjustments_Type_IsActive");

                b.HasOne(a => a.Currency).WithMany().HasForeignKey(a => a.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(a => a.GLAccount).WithMany().HasForeignKey(a => a.GLAccountId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<TransactionTypeAdjustment>(b =>
            {
                b.ToTable("TransactionTypeAdjustments");
                b.HasKey(ta => ta.Id);
                b.Property(ta => ta.RowVersion).IsRowVersion();

                b.HasIndex(ta => new { ta.TransactionTypeId, ta.DocumentAdjustmentId }).IsUnique().HasDatabaseName("IX_TransactionTypeAdjustments_Type_Adj");

                b.HasOne(ta => ta.TransactionType).WithMany(t => t.AllowedAdjustments).HasForeignKey(ta => ta.TransactionTypeId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(ta => ta.DocumentAdjustment).WithMany(a => a.AllowedTransactionTypes).HasForeignKey(ta => ta.DocumentAdjustmentId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<DocumentAdjustmentLine>(b =>
            {
                b.ToTable("DocumentAdjustmentLines");
                b.HasKey(al => al.Id);
                b.Property(al => al.Percentage).HasPrecision(18, 4);
                b.Property(al => al.Amount).HasPrecision(18, 4);
                b.Property(al => al.AmountLocal).HasPrecision(18, 4);
                b.Property(al => al.ExchangeRate).HasPrecision(18, 6).HasDefaultValue(1.0m);
                b.Property(al => al.Notes).HasMaxLength(500);
                b.Property(al => al.RowVersion).IsRowVersion();

                b.HasIndex(al => new { al.DocumentHeaderId, al.LineNumber }).HasDatabaseName("IX_DocumentAdjustmentLines_Header_Line");

                b.HasOne(al => al.DocumentHeader).WithMany(h => h.Adjustments).HasForeignKey(al => al.DocumentHeaderId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(al => al.DocumentAdjustment).WithMany(a => a.DocumentLines).HasForeignKey(al => al.DocumentAdjustmentId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(al => al.Currency).WithMany().HasForeignKey(al => al.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(al => al.GLAccount).WithMany().HasForeignKey(al => al.GLAccountId).OnDelete(DeleteBehavior.Restrict);

                b.HasQueryFilter(al => CurrentBranchId <= 0 || (al.DocumentHeader != null && al.DocumentHeader.BranchId == CurrentBranchId));
            });

            builder.Entity<FiscalPeriod>(b =>
            {
                b.ToTable("FiscalPeriods");
                b.HasKey(p => p.Id);
                b.Property(p => p.NameAr).HasMaxLength(100).IsRequired();
                b.Property(p => p.NameEn).HasMaxLength(100).IsRequired();
                b.HasIndex(p => new { p.FiscalYearId, p.PeriodNumber }).IsUnique().HasDatabaseName("IX_FiscalPeriods_FY_PeriodNum");
                b.HasOne(p => p.FiscalYear)
                    .WithMany(y => y.Periods)
                    .HasForeignKey(p => p.FiscalYearId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Global Query Filters for IMustHaveBranch ──────────────────────
            var branchEntityTypes = builder.Model.GetEntityTypes()
                .Where(t => typeof(IMustHaveBranch).IsAssignableFrom(t.ClrType))
                .Select(t => t.ClrType)
                .ToList();

            foreach (var clrType in branchEntityTypes)
            {
                var method = typeof(ErpDbContext)
                    .GetMethod(nameof(ConfigureGlobalBranchFilter), BindingFlags.NonPublic | BindingFlags.Instance)?
                    .MakeGenericMethod(clrType);
                method?.Invoke(this, new object[] { builder });
            }

            // ─── Concurrency Token (RowVersion / Timestamp) for IConcurrencyAware ──
            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                if (typeof(IConcurrencyAware).IsAssignableFrom(entityType.ClrType))
                {
                    builder.Entity(entityType.ClrType)
                        .Property(nameof(IConcurrencyAware.RowVersion))
                        .IsRowVersion();
                }
            }

            // ─── SystemFeedback Configuration ──────────────────────────────────
            builder.Entity<SystemFeedback>(entity =>
            {
                entity.ToTable("SystemFeedbacks");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TicketCode).HasMaxLength(50).IsRequired();
                entity.Property(e => e.Title).HasMaxLength(250).IsRequired();
                entity.Property(e => e.Description).HasMaxLength(4000).IsRequired();
                entity.Property(e => e.AttachmentFileName).HasMaxLength(255);
                entity.Property(e => e.AttachmentPath).HasMaxLength(500);
                entity.Property(e => e.AttachmentContentType).HasMaxLength(100);
                entity.Property(e => e.CreatedByUserId).HasMaxLength(450);
                entity.Property(e => e.CreatedByUserName).HasMaxLength(256);
                entity.Property(e => e.DeveloperResponse).HasMaxLength(4000);
                entity.Property(e => e.RespondedByUserId).HasMaxLength(450);
                entity.Property(e => e.RespondedByUserName).HasMaxLength(256);

                entity.HasIndex(e => e.TicketCode).IsUnique();
                entity.HasIndex(e => e.Status);
                entity.HasIndex(e => e.RequestType);
                entity.HasIndex(e => e.BranchId);

                entity.HasOne(e => e.Branch)
                    .WithMany()
                    .HasForeignKey(e => e.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 8 – Foreign Currency Revaluation Module ──────────────────────────
            builder.Entity<RevaluationHeader>(b =>
            {
                b.ToTable("RevaluationHeaders");
                b.Property(h => h.RowVersion).IsRowVersion();
                b.Property(h => h.RevaluationNumber).HasMaxLength(50).IsRequired();
                b.Property(h => h.Notes).HasMaxLength(1000);
                b.Property(h => h.TotalGain).HasPrecision(18, 4);
                b.Property(h => h.TotalLoss).HasPrecision(18, 4);
                b.Property(h => h.NetDifference).HasPrecision(18, 4);

                b.HasIndex(h => h.RevaluationNumber).IsUnique().HasDatabaseName("IX_RevaluationHeaders_Number");
                b.HasIndex(h => new { h.CompanyId, h.BranchId, h.RevaluationDate }).HasDatabaseName("IX_RevaluationHeaders_Company_Branch_Date");
                b.HasIndex(h => new { h.Status, h.RevaluationDate }).HasDatabaseName("IX_RevaluationHeaders_Status_Date");

                b.HasOne(h => h.Company)
                    .WithMany()
                    .HasForeignKey(h => h.CompanyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.Branch)
                    .WithMany()
                    .HasForeignKey(h => h.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.FiscalYear)
                    .WithMany()
                    .HasForeignKey(h => h.FiscalYearId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.Currency)
                    .WithMany()
                    .HasForeignKey(h => h.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.UnrealizedGainAccount)
                    .WithMany()
                    .HasForeignKey(h => h.UnrealizedGainAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.UnrealizedLossAccount)
                    .WithMany()
                    .HasForeignKey(h => h.UnrealizedLossAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.JournalEntry)
                    .WithMany()
                    .HasForeignKey(h => h.JournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.ReversalJournalEntry)
                    .WithMany()
                    .HasForeignKey(h => h.ReversalJournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasMany(h => h.Lines)
                    .WithOne(l => l.RevaluationHeader)
                    .HasForeignKey(l => l.RevaluationHeaderId)
                    .OnDelete(DeleteBehavior.Cascade);
            });

            builder.Entity<RevaluationLine>(b =>
            {
                b.ToTable("RevaluationLines");
                b.Property(l => l.SourceCode).HasMaxLength(50).IsRequired();
                b.Property(l => l.SourceName).HasMaxLength(250).IsRequired();
                b.Property(l => l.Notes).HasMaxLength(500);

                b.Property(l => l.ForeignBalance).HasPrecision(18, 4);
                b.Property(l => l.CarryingLocalAmount).HasPrecision(18, 4);
                b.Property(l => l.ExchangeRate).HasPrecision(18, 6);
                b.Property(l => l.RevaluedLocalAmount).HasPrecision(18, 4);
                b.Property(l => l.DifferenceAmount).HasPrecision(18, 4);

                b.HasIndex(l => new { l.RevaluationHeaderId, l.LineNumber }).IsUnique().HasDatabaseName("IX_RevaluationLines_Header_LineNumber");
                b.HasIndex(l => new { l.SourceType, l.SourceId }).HasDatabaseName("IX_RevaluationLines_Source");
                b.HasIndex(l => new { l.AccountId, l.CurrencyId }).HasDatabaseName("IX_RevaluationLines_Account_Currency");
                b.HasIndex(l => l.BranchId).HasDatabaseName("IX_RevaluationLines_Branch");

                b.HasOne(l => l.Account)
                    .WithMany()
                    .HasForeignKey(l => l.AccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Customer)
                    .WithMany()
                    .HasForeignKey(l => l.CustomerId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Vendor)
                    .WithMany()
                    .HasForeignKey(l => l.VendorId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Branch)
                    .WithMany()
                    .HasForeignKey(l => l.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(l => l.Currency)
                    .WithMany()
                    .HasForeignKey(l => l.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 9 – Fixed Assets & Depreciation Module ──────────────────────────
            builder.Entity<AssetCategory>(b =>
            {
                b.ToTable("AssetCategories");
                b.HasKey(c => c.Id);
                b.HasIndex(c => c.Code).IsUnique();
                b.Property(c => c.Code).HasMaxLength(50).IsRequired();
                b.Property(c => c.NameAr).HasMaxLength(200).IsRequired();
                b.Property(c => c.NameEn).HasMaxLength(200).IsRequired();
                b.Property(c => c.Description).HasMaxLength(500);
                b.Property(c => c.DefaultResidualValueRate).HasPrecision(18, 4);

                b.HasOne(c => c.AssetCostAccount)
                    .WithMany()
                    .HasForeignKey(c => c.AssetCostAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.AccumulatedDepreciationAccount)
                    .WithMany()
                    .HasForeignKey(c => c.AccumulatedDepreciationAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.DepreciationExpenseAccount)
                    .WithMany()
                    .HasForeignKey(c => c.DepreciationExpenseAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.DisposalGainAccount)
                    .WithMany()
                    .HasForeignKey(c => c.DisposalGainAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.DisposalLossAccount)
                    .WithMany()
                    .HasForeignKey(c => c.DisposalLossAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.CipAccount)
                    .WithMany()
                    .HasForeignKey(c => c.CipAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(c => c.Branch)
                    .WithMany()
                    .HasForeignKey(c => c.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<FixedAsset>(b =>
            {
                b.ToTable("FixedAssets");
                b.HasKey(a => a.Id);
                b.HasIndex(a => a.AssetCode).IsUnique();
                b.HasIndex(a => new { a.BranchId, a.AssetCategoryId, a.Status });
                b.HasIndex(a => a.SerialNumber);
                b.HasIndex(a => a.Barcode);

                b.Property(a => a.AssetCode).HasMaxLength(50).IsRequired();
                b.Property(a => a.NameAr).HasMaxLength(200).IsRequired();
                b.Property(a => a.NameEn).HasMaxLength(200).IsRequired();
                b.Property(a => a.SerialNumber).HasMaxLength(100);
                b.Property(a => a.Barcode).HasMaxLength(100);
                b.Property(a => a.ImagePath).HasMaxLength(500);
                b.Property(a => a.Department).HasMaxLength(150);
                b.Property(a => a.CustodianEmployeeName).HasMaxLength(150);
                b.Property(a => a.PurchaseInvoiceReference).HasMaxLength(100);
                b.Property(a => a.DisposalReason).HasMaxLength(500);

                b.Property(a => a.PurchasePriceForeign).HasPrecision(18, 4);
                b.Property(a => a.ExchangeRate).HasPrecision(18, 6);
                b.Property(a => a.InitialCostLocal).HasPrecision(18, 4);
                b.Property(a => a.AdditionalExpensesLocal).HasPrecision(18, 4);
                b.Property(a => a.CurrentCostLocal).HasPrecision(18, 4);
                b.Property(a => a.ResidualValue).HasPrecision(18, 4);
                b.Property(a => a.DepreciationRate).HasPrecision(18, 4);
                b.Property(a => a.TotalExpectedUnits).HasPrecision(18, 4);
                b.Property(a => a.TotalProducedUnits).HasPrecision(18, 4);
                b.Property(a => a.OpeningCarryingValue).HasPrecision(18, 4);
                b.Property(a => a.OpeningAccumulatedDepreciation).HasPrecision(18, 4);
                b.Property(a => a.CurrentAccumulatedDepreciation).HasPrecision(18, 4);
                b.Property(a => a.CurrentBookValue).HasPrecision(18, 4);
                b.Property(a => a.DisposalProceeds).HasPrecision(18, 4);
                b.Property(a => a.DisposalExpenses).HasPrecision(18, 4);

                b.HasOne(a => a.AssetCategory)
                    .WithMany(c => c.Assets)
                    .HasForeignKey(a => a.AssetCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Branch)
                    .WithMany()
                    .HasForeignKey(a => a.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Warehouse)
                    .WithMany()
                    .HasForeignKey(a => a.WarehouseId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.CostCenter)
                    .WithMany()
                    .HasForeignKey(a => a.CostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Vendor)
                    .WithMany()
                    .HasForeignKey(a => a.VendorId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.Currency)
                    .WithMany()
                    .HasForeignKey(a => a.CurrencyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.PurchaseDocumentHeader)
                    .WithMany()
                    .HasForeignKey(a => a.PurchaseDocumentHeaderId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.DisposalJournalEntry)
                    .WithMany()
                    .HasForeignKey(a => a.DisposalJournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.AssetCostAccount)
                    .WithMany()
                    .HasForeignKey(a => a.AssetCostAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.AccumulatedDepreciationAccount)
                    .WithMany()
                    .HasForeignKey(a => a.AccumulatedDepreciationAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.DepreciationExpenseAccount)
                    .WithMany()
                    .HasForeignKey(a => a.DepreciationExpenseAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.DisposalGainAccount)
                    .WithMany()
                    .HasForeignKey(a => a.DisposalGainAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(a => a.DisposalLossAccount)
                    .WithMany()
                    .HasForeignKey(a => a.DisposalLossAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<AssetDepreciationRun>(b =>
            {
                b.ToTable("AssetDepreciationRuns");
                b.HasKey(r => r.Id);
                b.HasIndex(r => r.RunNumber).IsUnique();
                b.HasIndex(r => new { r.CompanyId, r.BranchId, r.RunDate, r.FiscalPeriodId });

                b.Property(r => r.RunNumber).HasMaxLength(50).IsRequired();
                b.Property(r => r.TotalDepreciationAmount).HasPrecision(18, 4);
                b.Property(r => r.Notes).HasMaxLength(1000);

                b.HasOne(r => r.Company)
                    .WithMany()
                    .HasForeignKey(r => r.CompanyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.Branch)
                    .WithMany()
                    .HasForeignKey(r => r.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.FiscalYear)
                    .WithMany()
                    .HasForeignKey(r => r.FiscalYearId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.FiscalPeriod)
                    .WithMany()
                    .HasForeignKey(r => r.FiscalPeriodId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.AssetCategory)
                    .WithMany()
                    .HasForeignKey(r => r.AssetCategoryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.JournalEntry)
                    .WithMany()
                    .HasForeignKey(r => r.JournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(r => r.ReversalJournalEntry)
                    .WithMany()
                    .HasForeignKey(r => r.ReversalJournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<AssetDepreciationHistory>(b =>
            {
                b.ToTable("AssetDepreciationHistories");
                b.HasKey(h => h.Id);
                b.HasIndex(h => new { h.AssetDepreciationRunId, h.AssetId, h.DepreciationDate });
                b.HasIndex(h => new { h.AssetId, h.FiscalPeriodId });

                b.Property(h => h.AssetCostAtRun).HasPrecision(18, 4);
                b.Property(h => h.PriorAccumulatedDepreciation).HasPrecision(18, 4);
                b.Property(h => h.DepreciationAmount).HasPrecision(18, 4);
                b.Property(h => h.PostAccumulatedDepreciation).HasPrecision(18, 4);
                b.Property(h => h.BookValueBefore).HasPrecision(18, 4);
                b.Property(h => h.BookValueAfter).HasPrecision(18, 4);

                b.HasOne(h => h.AssetDepreciationRun)
                    .WithMany(r => r.Histories)
                    .HasForeignKey(h => h.AssetDepreciationRunId)
                    .OnDelete(DeleteBehavior.Cascade);

                b.HasOne(h => h.Asset)
                    .WithMany(a => a.DepreciationHistories)
                    .HasForeignKey(h => h.AssetId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.Branch)
                    .WithMany()
                    .HasForeignKey(h => h.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.CostCenter)
                    .WithMany()
                    .HasForeignKey(h => h.CostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.ExpenseAccount)
                    .WithMany()
                    .HasForeignKey(h => h.ExpenseAccountId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(h => h.AccumulatedAccount)
                    .WithMany()
                    .HasForeignKey(h => h.AccumulatedAccountId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<AssetTransaction>(b =>
            {
                b.ToTable("AssetTransactions");
                b.HasKey(t => t.Id);
                b.HasIndex(t => new { t.AssetId, t.TransactionDate, t.TransactionType });

                b.Property(t => t.Amount).HasPrecision(18, 4);
                b.Property(t => t.FromDepartment).HasMaxLength(150);
                b.Property(t => t.ToDepartment).HasMaxLength(150);
                b.Property(t => t.FromCustodian).HasMaxLength(150);
                b.Property(t => t.ToCustodian).HasMaxLength(150);
                b.Property(t => t.Reason).HasMaxLength(500);

                b.HasOne(t => t.Asset)
                    .WithMany(a => a.Transactions)
                    .HasForeignKey(t => t.AssetId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.FromBranch)
                    .WithMany()
                    .HasForeignKey(t => t.FromBranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.ToBranch)
                    .WithMany()
                    .HasForeignKey(t => t.ToBranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.FromWarehouse)
                    .WithMany()
                    .HasForeignKey(t => t.FromWarehouseId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.ToWarehouse)
                    .WithMany()
                    .HasForeignKey(t => t.ToWarehouseId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.FromCostCenter)
                    .WithMany()
                    .HasForeignKey(t => t.FromCostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.ToCostCenter)
                    .WithMany()
                    .HasForeignKey(t => t.ToCostCenterId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.JournalEntry)
                    .WithMany()
                    .HasForeignKey(t => t.JournalEntryId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 10 – Inventory Costing & COGS Module Configurations ──────────
            builder.Entity<ItemWarehouseCost>(b =>
            {
                b.ToTable("ItemWarehouseCosts");
                b.HasKey(c => c.Id);
                b.HasIndex(c => new { c.ItemId, c.WarehouseId, c.BranchId }).IsUnique().HasDatabaseName("IX_ItemWarehouseCosts_Item_WH_Branch");
                b.Property(c => c.CurrentQuantity).HasPrecision(18, 4);
                b.Property(c => c.TotalCost).HasPrecision(18, 4);
                b.Property(c => c.MovingAverageCost).HasPrecision(18, 4);
                b.Property(c => c.RowVersion).IsRowVersion();

                b.HasOne(c => c.Item).WithMany().HasForeignKey(c => c.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Warehouse).WithMany().HasForeignKey(c => c.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.Branch).WithMany().HasForeignKey(c => c.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(c => c.LastDocument).WithMany().HasForeignKey(c => c.LastDocumentId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ItemCostHistory>(b =>
            {
                b.ToTable("ItemCostHistories");
                b.HasKey(h => h.Id);
                b.HasIndex(h => new { h.ItemId, h.WarehouseId, h.BranchId, h.MovementDate }).HasDatabaseName("IX_ItemCostHistories_Item_WH_Branch_Date");
                b.HasIndex(h => h.DocumentHeaderId).HasDatabaseName("IX_ItemCostHistories_DocumentHeaderId");

                b.Property(h => h.Quantity).HasPrecision(18, 4);
                b.Property(h => h.UnitCost).HasPrecision(18, 4);
                b.Property(h => h.TotalCost).HasPrecision(18, 4);
                b.Property(h => h.PreQuantity).HasPrecision(18, 4);
                b.Property(h => h.PreTotalCost).HasPrecision(18, 4);
                b.Property(h => h.PreAverageCost).HasPrecision(18, 4);
                b.Property(h => h.PostQuantity).HasPrecision(18, 4);
                b.Property(h => h.PostTotalCost).HasPrecision(18, 4);
                b.Property(h => h.PostAverageCost).HasPrecision(18, 4);
                b.Property(h => h.Notes).HasMaxLength(500);

                b.HasOne(h => h.Item).WithMany().HasForeignKey(h => h.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Warehouse).WithMany().HasForeignKey(h => h.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.Branch).WithMany().HasForeignKey(h => h.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.DocumentHeader).WithMany().HasForeignKey(h => h.DocumentHeaderId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(h => h.DocumentLine).WithMany().HasForeignKey(h => h.DocumentLineId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<CostAdjustmentRecord>(b =>
            {
                b.ToTable("CostAdjustmentRecords");
                b.HasKey(r => r.Id);
                b.Property(r => r.BatchNumber).HasMaxLength(50).IsRequired();
                b.Property(r => r.Reason).HasMaxLength(500);
                b.Property(r => r.CreatedByUserId).HasMaxLength(450);

                b.HasIndex(r => r.BatchNumber).HasDatabaseName("IX_CostAdjustmentRecords_BatchNumber");
                b.HasIndex(r => new { r.ItemId, r.WarehouseId, r.BranchId }).HasDatabaseName("IX_CostAdjustmentRecords_Item_WH_Branch");
                b.HasIndex(r => r.SourceDocumentHeaderId).HasDatabaseName("IX_CostAdjustmentRecords_SourceDoc");
                b.HasIndex(r => r.AffectedDocumentHeaderId).HasDatabaseName("IX_CostAdjustmentRecords_AffectedDoc");

                b.Property(r => r.OriginalUnitCost).HasPrecision(18, 4);
                b.Property(r => r.RecalculatedUnitCost).HasPrecision(18, 4);
                b.Property(r => r.OriginalTotalCost).HasPrecision(18, 4);
                b.Property(r => r.RecalculatedTotalCost).HasPrecision(18, 4);
                b.Property(r => r.CostDifference).HasPrecision(18, 4);

                b.HasOne(r => r.Item).WithMany().HasForeignKey(r => r.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Warehouse).WithMany().HasForeignKey(r => r.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.Branch).WithMany().HasForeignKey(r => r.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.SourceDocumentHeader).WithMany().HasForeignKey(r => r.SourceDocumentHeaderId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.AffectedDocumentHeader).WithMany().HasForeignKey(r => r.AffectedDocumentHeaderId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.AffectedDocumentLine).WithMany().HasForeignKey(r => r.AffectedDocumentLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(r => r.AdjustmentJournalEntry).WithMany().HasForeignKey(r => r.AdjustmentJournalEntryId).OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 11 – Centralized System Format & Precision Settings ──────────────
            builder.Entity<SystemSetting>(b =>
            {
                b.ToTable("SystemSettings");
                b.HasKey(s => s.Id);
                b.Property(s => s.SettingKey).IsRequired().HasMaxLength(120);
                b.Property(s => s.SettingValue).IsRequired().HasMaxLength(500);
                b.Property(s => s.ValueType).IsRequired().HasMaxLength(30).HasDefaultValue("string");
                b.Property(s => s.UpdatedByUserId).HasMaxLength(450);
                b.HasIndex(s => new { s.SettingKey, s.CompanyId }).IsUnique();
                b.HasOne(s => s.Company).WithMany().HasForeignKey(s => s.CompanyId).OnDelete(DeleteBehavior.Restrict);
            });

            // ─── Phase 12 – Import Shipments & Landed Cost Allocation ───────────────
            builder.Entity<ImportShipment>(b =>
            {
                b.ToTable("ImportShipments");
                b.HasKey(s => s.Id);
                b.Property(s => s.RowVersion).IsRowVersion();
                b.Property(s => s.ShipmentNumber).HasMaxLength(50).IsRequired();
                b.Property(s => s.OriginCountry).HasMaxLength(100);
                b.Property(s => s.Notes).HasMaxLength(1000);
                b.Property(s => s.CreatedByUserId).HasMaxLength(450);

                b.HasIndex(s => new { s.BranchId, s.ShipmentNumber }).IsUnique().HasDatabaseName("IX_ImportShipments_Branch_Number");
                b.HasIndex(s => new { s.BranchId, s.ShipmentDate, s.Status }).HasDatabaseName("IX_ImportShipments_Branch_Date_Status");

                b.HasOne(s => s.Branch).WithMany().HasForeignKey(s => s.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(s => s.FiscalYear).WithMany().HasForeignKey(s => s.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(s => s.MainVendor).WithMany().HasForeignKey(s => s.MainVendorId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(s => s.Currency).WithMany().HasForeignKey(s => s.CurrencyId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<ImportShipmentPurchaseOrder>(b =>
            {
                b.ToTable("ImportShipmentPurchaseOrders");
                b.HasKey(p => p.Id);
                b.Property(p => p.LinkedByUserId).HasMaxLength(450);
                b.HasIndex(p => new { p.ImportShipmentId, p.PurchaseOrderId }).IsUnique().HasDatabaseName("IX_ImportShipmentPOs_Shipment_PO");
                b.HasOne(p => p.ImportShipment).WithMany(s => s.PurchaseOrders).HasForeignKey(p => p.ImportShipmentId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(p => p.PurchaseOrder).WithMany().HasForeignKey(p => p.PurchaseOrderId).OnDelete(DeleteBehavior.Restrict);
                b.HasQueryFilter(p => CurrentBranchId <= 0 || (p.ImportShipment != null && p.ImportShipment.BranchId == CurrentBranchId));
            });

            builder.Entity<ImportShipmentReceipt>(b =>
            {
                b.ToTable("ImportShipmentReceipts");
                b.HasKey(r => r.Id);
                b.Property(r => r.LinkedByUserId).HasMaxLength(450);
                b.Property(r => r.Notes).HasMaxLength(500);
                b.HasIndex(r => new { r.ImportShipmentId, r.ReceiptDocumentId }).IsUnique().HasDatabaseName("IX_ImportShipmentReceipts_Shipment_Receipt");
                b.HasIndex(r => r.ReceiptDocumentId).HasDatabaseName("IX_ImportShipmentReceipts_ReceiptId");
                b.HasOne(r => r.ImportShipment).WithMany(s => s.Receipts).HasForeignKey(r => r.ImportShipmentId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(r => r.ReceiptDocument).WithMany().HasForeignKey(r => r.ReceiptDocumentId).OnDelete(DeleteBehavior.Restrict);
                b.HasQueryFilter(r => CurrentBranchId <= 0 || (r.ImportShipment != null && r.ImportShipment.BranchId == CurrentBranchId));
            });

            builder.Entity<ImportShipmentExpense>(b =>
            {
                b.ToTable("ImportShipmentExpenses");
                b.HasKey(e => e.Id);
                b.Property(e => e.RowVersion).IsRowVersion();
                b.Property(e => e.Description).HasMaxLength(300).IsRequired();
                b.Property(e => e.InvoiceNumber).HasMaxLength(100);
                b.Property(e => e.ReferenceNumber).HasMaxLength(100);
                b.Property(e => e.Notes).HasMaxLength(500);
                b.Property(e => e.CreatedByUserId).HasMaxLength(450);

                b.HasIndex(e => new { e.ImportShipmentId, e.LineNumber }).HasDatabaseName("IX_ImportShipmentExpenses_Shipment_Line");
                b.HasIndex(e => e.LinkedVendorInvoiceId).HasDatabaseName("IX_ImportShipmentExpenses_LinkedInvoice");

                b.HasOne(e => e.Branch).WithMany().HasForeignKey(e => e.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.ImportShipment).WithMany(s => s.Expenses).HasForeignKey(e => e.ImportShipmentId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(e => e.Vendor).WithMany().HasForeignKey(e => e.VendorId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.LinkedVendorInvoice).WithMany().HasForeignKey(e => e.LinkedVendorInvoiceId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.GeneratedVendorInvoice).WithMany().HasForeignKey(e => e.GeneratedVendorInvoiceId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.GLAccount).WithMany().HasForeignKey(e => e.GLAccountId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.Currency).WithMany().HasForeignKey(e => e.CurrencyId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(e => e.JournalEntryHeader).WithMany().HasForeignKey(e => e.JournalEntryHeaderId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<LandedCostAllocation>(b =>
            {
                b.ToTable("LandedCostAllocations");
                b.HasKey(a => a.Id);
                b.Property(a => a.RowVersion).IsRowVersion();
                b.Property(a => a.AllocationNumber).HasMaxLength(50).IsRequired();
                b.Property(a => a.ApprovedByUserId).HasMaxLength(450);
                b.Property(a => a.CreatedByUserId).HasMaxLength(450);
                b.Property(a => a.Notes).HasMaxLength(1000);

                b.HasIndex(a => new { a.BranchId, a.AllocationNumber }).IsUnique().HasDatabaseName("IX_LandedCostAllocations_Branch_Number");
                b.HasIndex(a => new { a.ImportShipmentId, a.RevisionNumber }).IsUnique().HasDatabaseName("IX_LandedCostAllocations_Shipment_Rev");
                b.HasIndex(a => new { a.ImportShipmentId, a.IsCurrent }).HasDatabaseName("IX_LandedCostAllocations_Shipment_Current");

                b.HasOne(a => a.Branch).WithMany().HasForeignKey(a => a.BranchId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(a => a.FiscalYear).WithMany().HasForeignKey(a => a.FiscalYearId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(a => a.ImportShipment).WithMany(s => s.Allocations).HasForeignKey(a => a.ImportShipmentId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(a => a.CapitalizationJournalEntry).WithMany().HasForeignKey(a => a.CapitalizationJournalEntryId).OnDelete(DeleteBehavior.Restrict);
            });

            builder.Entity<LandedCostAllocationLine>(b =>
            {
                b.ToTable("LandedCostAllocationLines");
                b.HasKey(l => l.Id);
                b.HasIndex(l => new { l.LandedCostAllocationId, l.ReceiptDocumentLineId }).IsUnique().HasDatabaseName("IX_LandedCostAllocLines_Alloc_DocLine");
                b.HasOne(l => l.LandedCostAllocation).WithMany(a => a.Lines).HasForeignKey(l => l.LandedCostAllocationId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(l => l.ReceiptDocument).WithMany().HasForeignKey(l => l.ReceiptDocumentId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.ReceiptDocumentLine).WithMany().HasForeignKey(l => l.ReceiptDocumentLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.Item).WithMany().HasForeignKey(l => l.ItemId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(l => l.Warehouse).WithMany().HasForeignKey(l => l.WarehouseId).OnDelete(DeleteBehavior.Restrict);
                b.HasQueryFilter(l => CurrentBranchId <= 0 || (l.LandedCostAllocation != null && l.LandedCostAllocation.BranchId == CurrentBranchId));
            });

            builder.Entity<LandedCostAllocationDetail>(b =>
            {
                b.ToTable("LandedCostAllocationDetails");
                b.HasKey(d => d.Id);
                b.HasIndex(d => new { d.LandedCostAllocationId, d.ImportShipmentExpenseId, d.ReceiptDocumentLineId }).IsUnique().HasDatabaseName("IX_LandedCostAllocDetails_Alloc_Exp_Line");
                b.HasOne(d => d.LandedCostAllocation).WithMany(a => a.Details).HasForeignKey(d => d.LandedCostAllocationId).OnDelete(DeleteBehavior.Cascade);
                b.HasOne(d => d.ImportShipmentExpense).WithMany(e => e.AllocationDetails).HasForeignKey(d => d.ImportShipmentExpenseId).OnDelete(DeleteBehavior.Restrict);
                b.HasOne(d => d.ReceiptDocumentLine).WithMany().HasForeignKey(d => d.ReceiptDocumentLineId).OnDelete(DeleteBehavior.Restrict);
                b.HasQueryFilter(d => CurrentBranchId <= 0 || (d.LandedCostAllocation != null && d.LandedCostAllocation.BranchId == CurrentBranchId));
            });

            // ─── Flexible Print Templates & Print Profiles Module ────────────────────
            builder.Entity<PrintProfile>(b =>
            {
                b.ToTable("PrintProfiles");
                b.HasKey(p => p.Id);
                b.Property(p => p.Code).HasMaxLength(50).IsRequired();
                b.Property(p => p.NameAr).HasMaxLength(150).IsRequired();
                b.Property(p => p.NameEn).HasMaxLength(150).IsRequired();
                b.Property(p => p.Description).HasMaxLength(500);
                b.Property(p => p.RequiredPermissionCode).HasMaxLength(150);

                b.HasIndex(p => p.Code)
                    .IsUnique()
                    .HasDatabaseName("UX_PrintProfiles_Code");
            });

            builder.Entity<PrintTemplate>(b =>
            {
                b.ToTable("PrintTemplates");
                b.HasKey(t => t.Id);
                b.Property(t => t.RowVersion).IsRowVersion();
                b.Property(t => t.ReportKey).HasMaxLength(150).IsRequired();
                b.Property(t => t.DocumentType).HasMaxLength(100);
                b.Property(t => t.DocumentSubType).HasMaxLength(50);
                b.Property(t => t.ReportType).HasMaxLength(100);
                b.Property(t => t.DefaultScopeKey).HasMaxLength(350);
                b.Property(t => t.NameAr).HasMaxLength(200).IsRequired();
                b.Property(t => t.NameEn).HasMaxLength(200);
                b.Property(t => t.Description).HasMaxLength(500);
                b.Property(t => t.ConfigJson).IsRequired();
                b.Property(t => t.CreatedByUserId).HasMaxLength(450);
                b.Property(t => t.UpdatedByUserId).HasMaxLength(450);
                b.Property(t => t.ApprovedByUserId).HasMaxLength(450);

                b.HasIndex(t => new { t.ReportKey, t.CompanyId, t.BranchId })
                    .HasDatabaseName("IX_PrintTemplates_Report_Company_Branch");

                b.HasIndex(t => new { t.DocumentType, t.TransactionTypeId, t.DocumentSubType, t.ReportType, t.PrintProfileId, t.CompanyId, t.BranchId })
                    .HasDatabaseName("IX_PrintTemplates_Scope_Resolution");

                b.HasIndex(t => t.DefaultScopeKey)
                    .IsUnique()
                    .HasFilter("[DefaultScopeKey] IS NOT NULL")
                    .HasDatabaseName("UX_PrintTemplates_DefaultScopeKey");

                b.HasOne(t => t.Company)
                    .WithMany()
                    .HasForeignKey(t => t.CompanyId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.Branch)
                    .WithMany()
                    .HasForeignKey(t => t.BranchId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.TransactionType)
                    .WithMany()
                    .HasForeignKey(t => t.TransactionTypeId)
                    .OnDelete(DeleteBehavior.Restrict);

                b.HasOne(t => t.PrintProfile)
                    .WithMany()
                    .HasForeignKey(t => t.PrintProfileId)
                    .OnDelete(DeleteBehavior.Restrict);
            });

            // Widen all decimal/decimal? columns to decimal(24, 8) to safely support 0..8 display decimals without truncation
            foreach (var entityType in builder.Model.GetEntityTypes())
            {
                foreach (var property in entityType.GetProperties())
                {
                    if (property.ClrType == typeof(decimal) || property.ClrType == typeof(decimal?))
                    {
                        property.SetPrecision(null);
                        property.SetScale(null);
                        property.SetColumnType("decimal(24, 8)");
                    }
                }
            }
        }

        private void ConfigureGlobalBranchFilter<T>(ModelBuilder builder) where T : class, IMustHaveBranch
        {
            builder.Entity<T>().HasQueryFilter(e => CurrentBranchId <= 0 || e.BranchId == CurrentBranchId);
        }

        public override int SaveChanges()
        {
            ApplyBranchSecurity();
            var pendingAudits = CapturePendingAuditEntries();
            var result = base.SaveChanges();
            if (pendingAudits.Count > 0)
            {
                PersistAutoAuditLogs(pendingAudits);
            }
            return result;
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            ApplyBranchSecurity();
            var pendingAudits = CapturePendingAuditEntries();
            var result = await base.SaveChangesAsync(cancellationToken);
            if (pendingAudits.Count > 0)
            {
                await PersistAutoAuditLogsAsync(pendingAudits, cancellationToken);
            }
            return result;
        }

        private sealed class PendingAutoAuditEntry
        {
            public EntityEntry Entry { get; init; } = null!;
            public string EntityName { get; init; } = string.Empty;
            public string Action { get; init; } = string.Empty;
            public string? Description { get; init; }
            public int? BranchId { get; init; }
            public Dictionary<string, object?>? OldValues { get; init; }
            public Dictionary<string, object?>? NewValues { get; init; }
            public Dictionary<string, object?>? ChangedValues { get; init; }
        }

        private List<PendingAutoAuditEntry> CapturePendingAuditEntries()
        {
            var pending = new List<PendingAutoAuditEntry>();
            if (SuppressAutoAudit) return pending;

            // Skip auto-audit if this SaveChanges is directly writing an AuditLog entry
            if (ChangeTracker.Entries<AuditLog>().Any(e => e.State == EntityState.Added))
                return pending;

            var entries = ChangeTracker.Entries()
                .Where(e => e.Entity is IAuditableEntity &&
                            e.Entity is not AuditLog &&
                            (e.State == EntityState.Added || e.State == EntityState.Modified || e.State == EntityState.Deleted))
                .ToList();

            if (entries.Count == 0) return pending;

            if (entries.Count > 250)
            {
                int? bulkBranchId = _currentUserContext?.BranchId > 0
                    ? _currentUserContext.BranchId
                    : (_currentUserService?.BranchId > 0 ? _currentUserService.BranchId : null);
                pending.Add(new PendingAutoAuditEntry
                {
                    Entry = entries[0],
                    EntityName = "BulkBatch",
                    Action = "Update",
                    BranchId = bulkBranchId,
                    Description = $"Bulk SaveChanges affecting {entries.Count} auditable entities"
                });
                return pending;
            }

            foreach (var entry in entries)
            {
                var action = entry.State switch
                {
                    EntityState.Added => "Create",
                    EntityState.Modified => "Update",
                    EntityState.Deleted => "Delete",
                    _ => string.Empty
                };

                var oldVals = new Dictionary<string, object?>();
                var newVals = new Dictionary<string, object?>();
                var changedVals = new Dictionary<string, object?>();

                foreach (var prop in entry.Properties)
                {
                    var propName = prop.Metadata.Name;
                    if (_auditSensitiveProperties.Contains(propName)) continue;

                    // Skip byte[] RowVersion blobs in audit snapshots
                    if (prop.Metadata.ClrType == typeof(byte[])) continue;

                    if (entry.State == EntityState.Added)
                    {
                        newVals[propName] = NormalizeAuditValue(prop.CurrentValue);
                    }
                    else if (entry.State == EntityState.Deleted)
                    {
                        oldVals[propName] = NormalizeAuditValue(prop.OriginalValue);
                    }
                    else if (entry.State == EntityState.Modified)
                    {
                        var orig = NormalizeAuditValue(prop.OriginalValue);
                        var curr = NormalizeAuditValue(prop.CurrentValue);
                        if (prop.IsModified && !Equals(orig, curr))
                        {
                            oldVals[propName] = orig;
                            newVals[propName] = curr;
                            changedVals[propName] = new { Old = orig?.ToString(), New = curr?.ToString() };
                        }
                    }
                }

                // Skip Modified entries where no non-sensitive scalar property actually changed
                if (entry.State == EntityState.Modified && changedVals.Count == 0)
                    continue;

                int? branchId = null;
                if (entry.Entity is IMustHaveBranch branchScoped && branchScoped.BranchId > 0)
                    branchId = branchScoped.BranchId;
                else if (_currentUserContext?.BranchId > 0)
                    branchId = _currentUserContext.BranchId;
                else if (_currentUserService?.BranchId > 0)
                    branchId = _currentUserService.BranchId;

                pending.Add(new PendingAutoAuditEntry
                {
                    Entry = entry,
                    EntityName = entry.Metadata.ClrType.Name,
                    Action = action,
                    BranchId = branchId,
                    OldValues = oldVals.Count > 0 ? oldVals : null,
                    NewValues = newVals.Count > 0 ? newVals : null,
                    ChangedValues = changedVals.Count > 0 ? changedVals : null
                });
            }

            return pending;
        }

        private List<AuditLog> BuildAutoAuditLogs(List<PendingAutoAuditEntry> pending)
        {
            var now = DateTime.UtcNow;
            var userId = _currentUserContext?.UserId ?? _currentUserService?.UserId;
            var userName = _currentUserContext?.Username ?? userId ?? "SYSTEM";
            var empCode = _currentUserContext?.EmployeeCode;
            int? companyId = _currentUserContext?.CompanyId > 0 ? _currentUserContext.CompanyId : null;
            int? fiscalYearId = _currentUserContext?.FiscalYearId > 0 ? _currentUserContext.FiscalYearId : null;

            var logs = new List<AuditLog>(pending.Count);
            foreach (var item in pending)
            {
                // Resolve final primary key values (now populated for Added entities after base.SaveChanges)
                var pkProps = item.Entry.Metadata.FindPrimaryKey()?.Properties;
                string? entityId = null;
                if (pkProps != null && pkProps.Count > 0)
                {
                    var keyValues = pkProps.Select(p => item.Entry.Property(p.Name).CurrentValue?.ToString() ?? string.Empty);
                    entityId = string.Join(",", keyValues);
                }

                logs.Add(new AuditLog
                {
                    TimestampUtc = now,
                    UserId = userId,
                    UserName = userName,
                    EmployeeCode = empCode,
                    CompanyId = companyId,
                    BranchId = item.BranchId,
                    FiscalYearId = fiscalYearId,
                    ScreenCode = "AUTO_DB",
                    ScreenName = item.EntityName,
                    ModuleName = "System",
                    EntityName = item.EntityName,
                    EntityId = entityId,
                    Action = item.Action,
                    Description = item.Description ?? $"Auto-audit {item.Action} on {item.EntityName} ({entityId})",
                    OldValues = item.OldValues != null ? JsonSerializer.Serialize(item.OldValues) : null,
                    NewValues = item.NewValues != null ? JsonSerializer.Serialize(item.NewValues) : null,
                    ChangedValues = item.ChangedValues != null ? JsonSerializer.Serialize(item.ChangedValues) : null,
                    Success = true
                });
            }

            return logs;
        }

        private void PersistAutoAuditLogs(List<PendingAutoAuditEntry> pending)
        {
            var prevSuppress = SuppressAutoAudit;
            SuppressAutoAudit = true;
            try
            {
                var logs = BuildAutoAuditLogs(pending);
                AuditLogs.AddRange(logs);
                base.SaveChanges();
            }
            catch
            {
                // Audit persistence must never break the primary business transaction
                foreach (var entry in ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
            finally
            {
                SuppressAutoAudit = prevSuppress;
            }
        }

        private async Task PersistAutoAuditLogsAsync(List<PendingAutoAuditEntry> pending, CancellationToken cancellationToken)
        {
            var prevSuppress = SuppressAutoAudit;
            SuppressAutoAudit = true;
            try
            {
                var logs = BuildAutoAuditLogs(pending);
                AuditLogs.AddRange(logs);
                await base.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                // Audit persistence must never break the primary business transaction
                foreach (var entry in ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
            finally
            {
                SuppressAutoAudit = prevSuppress;
            }
        }

        private static object? NormalizeAuditValue(object? val)
        {
            if (val == null) return null;
            if (val is Enum e) return e.ToString();
            if (val is DateTime dt) return dt.ToString("O");
            return val;
        }

        private void ApplyBranchSecurity()
        {
            var entries = ChangeTracker.Entries<IMustHaveBranch>().ToList();
            if (!entries.Any()) return;

            var isSuper = IsSuperAdmin;
            var currentBranch = CurrentBranchId;

            foreach (var entry in entries)
            {
                if (entry.State == EntityState.Added)
                {
                    // If user is not superadmin, or if BranchId was not explicitly set (> 0)
                    if (!isSuper || entry.Entity.BranchId <= 0)
                    {
                        if (currentBranch > 0)
                        {
                            entry.Entity.BranchId = currentBranch;
                        }
                    }
                }
                else if (entry.State == EntityState.Modified)
                {
                    var branchProp = entry.Property(e => e.BranchId);
                    if (branchProp.IsModified && !isSuper)
                    {
                        // Prevent non-superadmins from tampering with BranchId across requests
                        branchProp.CurrentValue = branchProp.OriginalValue;
                        branchProp.IsModified = false;
                    }
                }
            }
        }
    }
}
