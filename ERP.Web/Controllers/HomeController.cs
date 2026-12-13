using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using ERP.Application.Interfaces;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using ERP.Web.Models;

namespace ERP.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly IHostEnvironment _env;
    private readonly ErpDbContext? _dbContext;
    private readonly ICurrentUserContext? _currentUser;
    private readonly IMemoryCache? _cache;

    public HomeController(
        ILogger<HomeController> logger,
        IHostEnvironment env,
        ErpDbContext? dbContext = null,
        ICurrentUserContext? currentUser = null,
        IMemoryCache? cache = null)
    {
        _logger = logger;
        _env = env;
        _dbContext = dbContext;
        _currentUser = currentUser;
        _cache = cache;
    }

    public async Task<IActionResult> Index()
    {
        if (_currentUser?.IsAuthenticated != true || _dbContext == null)
        {
            return View(new DashboardViewModel());
        }

        int branchId = _currentUser.BranchId;
        int fyId = _currentUser.FiscalYearId;
        bool isRtl = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
        string cacheKey = $"dashboard_summary_{branchId}_{fyId}_{(isRtl ? "ar" : "en")}";

        if (_cache != null && _cache.TryGetValue(cacheKey, out DashboardViewModel? cachedVm) && cachedVm != null)
        {
            return View(cachedVm);
        }

        var vm = await BuildDashboardViewModelAsync(branchId, fyId, isRtl);

        if (_cache != null)
        {
            _cache.Set(cacheKey, vm, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
            });
        }

        return View(vm);
    }

    private async Task<DashboardViewModel> BuildDashboardViewModelAsync(int branchId, int fyId, bool isRtl)
    {
        var vm = new DashboardViewModel();

        // 1. Single grouped query for Sales & Purchase Posted Invoices
        var docStats = await _dbContext!.DocumentHeaders.AsNoTracking()
            .Where(d => d.BranchId == branchId && d.FiscalYearId == fyId &&
                        d.Status == DocumentStatus.Posted &&
                        d.TransactionType != null &&
                        d.TransactionType.BaseNature == DocumentBaseNature.Invoice &&
                        (d.TransactionType.Module == TransactionModule.Sales ||
                         d.TransactionType.Module == TransactionModule.Purchase))
            .GroupBy(d => d.TransactionType!.Module)
            .Select(g => new
            {
                Module = g.Key,
                Count = g.Count(),
                Total = g.Sum(x => (decimal?)x.TotalAmountNet) ?? 0m
            })
            .ToListAsync();

        var salesStat = docStats.FirstOrDefault(x => x.Module == TransactionModule.Sales);
        if (salesStat != null)
        {
            vm.SalesCount = salesStat.Count;
            vm.SalesTotal = salesStat.Total;
        }

        var purchaseStat = docStats.FirstOrDefault(x => x.Module == TransactionModule.Purchase);
        if (purchaseStat != null)
        {
            vm.PurchaseCount = purchaseStat.Count;
            vm.PurchaseTotal = purchaseStat.Total;
        }

        // 2. Single grouped query for Posted Cash/Bank Vouchers
        var voucherStat = await _dbContext.VoucherHeaders.AsNoTracking()
            .Where(v => v.BranchId == branchId && v.FiscalYearId == fyId && v.Status == VoucherStatus.Posted)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Total = g.Sum(v => (decimal?)v.TotalAmountLocal) ?? 0m
            })
            .FirstOrDefaultAsync();

        if (voucherStat != null)
        {
            vm.VouchersCount = voucherStat.Count;
            vm.VouchersTotal = voucherStat.Total;
        }

        // 3. Active Items (cached globally for 2 min) & Branch Shipments
        if (_cache != null)
        {
            vm.ActiveItemsCount = await _cache.GetOrCreateAsync("dashboard_active_items_count", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2);
                return await _dbContext.Items.AsNoTracking().CountAsync(i => i.IsActive);
            });
        }
        else
        {
            vm.ActiveItemsCount = await _dbContext.Items.AsNoTracking().CountAsync(i => i.IsActive);
        }

        vm.ShipmentsCount = await _dbContext.ImportShipments.AsNoTracking().CountAsync(s => s.BranchId == branchId);

        // 4. Recent 6 Documents (no redundant .Include)
        vm.RecentDocs = await _dbContext.DocumentHeaders.AsNoTracking()
            .Where(d => d.BranchId == branchId && d.FiscalYearId == fyId)
            .OrderByDescending(d => d.DocumentDate)
            .ThenByDescending(d => d.Id)
            .Take(6)
            .Select(d => new DashboardRecentDocItem
            {
                Id = d.Id,
                DocumentNumber = d.DocumentNumber,
                DocumentDate = d.DocumentDate,
                TotalAmountNet = d.TotalAmountNet,
                Status = d.Status,
                Module = d.TransactionType != null ? (int)d.TransactionType.Module : 1,
                TypeName = d.TransactionType != null
                    ? (isRtl ? d.TransactionType.NameAr : (d.TransactionType.NameEn ?? d.TransactionType.NameAr))
                    : "-"
            })
            .ToListAsync();

        // 5. Recent 6 Vouchers
        vm.RecentVouchers = await _dbContext.VoucherHeaders.AsNoTracking()
            .Where(v => v.BranchId == branchId && v.FiscalYearId == fyId)
            .OrderByDescending(v => v.VoucherDate)
            .ThenByDescending(v => v.Id)
            .Take(6)
            .Select(v => new DashboardRecentVoucherItem
            {
                Id = v.Id,
                VoucherNumber = v.VoucherNumber,
                VoucherDate = v.VoucherDate,
                VoucherType = v.VoucherType,
                TotalAmountLocal = v.TotalAmountLocal,
                Status = v.Status
            })
            .ToListAsync();

        return vm;
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var exceptionFeature = HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>();
        var ex = exceptionFeature?.Error;
        var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        if (ex != null)
        {
            _logger.LogError(ex, "Unhandled exception at {Path} (RequestId: {RequestId})", exceptionFeature?.Path, requestId);
        }

        if (_env.IsDevelopment())
        {
            ViewBag.ErrorMessage = ex?.Message;
            ViewBag.ErrorDetails = ex?.ToString();
            ViewBag.FailedPath = exceptionFeature?.Path;
        }
        else
        {
            ViewBag.ErrorMessage = "حدث خطأ غير متوقع في النظام. يرجى المحاولة لاحقاً أو التواصل مع الدعم الفني برقم الطلب.";
            ViewBag.ErrorDetails = null;
            ViewBag.FailedPath = null;
        }

        return View(new ErrorViewModel { RequestId = requestId });
    }
}
