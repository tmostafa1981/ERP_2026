using System.Globalization;
using Microsoft.AspNetCore.Localization;
using ERP.Infrastructure.Data;
using ERP.Infrastructure.Identity;
using ERP.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add Localization services to the container.
builder.Services.AddLocalization();

// Support Arabic and Unicode characters natively in Razor output
builder.Services.AddSingleton<System.Text.Encodings.Web.HtmlEncoder>(
    System.Text.Encodings.Web.HtmlEncoder.Create(
        System.Text.Unicode.UnicodeRanges.BasicLatin,
        System.Text.Unicode.UnicodeRanges.Arabic,
        System.Text.Unicode.UnicodeRanges.All));

builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    })
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(options =>
    {
        options.DataAnnotationLocalizerProvider = (type, factory) =>
            factory.Create(typeof(ERP.Web.Resources.SharedResource));
    });

// Support AntiForgery Token in AJAX requests via RequestVerificationToken header
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
});

// Configure Request Localization Options (Arabic default, English supported)
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var supportedCultures = new[]
    {
        new CultureInfo("ar-EG"),
        new CultureInfo("ar"),
        new CultureInfo("en-US"),
        new CultureInfo("en")
    };
    options.DefaultRequestCulture = new RequestCulture("ar-EG", "ar-EG");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.FallBackToParentCultures = true;
    options.FallBackToParentUICultures = true;
    options.RequestCultureProviders = new List<Microsoft.AspNetCore.Localization.IRequestCultureProvider>
    {
        new Microsoft.AspNetCore.Localization.QueryStringRequestCultureProvider(),
        new Microsoft.AspNetCore.Localization.CookieRequestCultureProvider()
    };
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") 
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
    
builder.Services.AddDbContext<ErpDbContext>(options =>
    options.UseSqlServer(connectionString, sqlOptions =>
    {
        sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromSeconds(3),
            errorNumbersToAdd: new[] { -1, 19, 64, 233, 10053, 10054, 10060 });
        sqlOptions.CommandTimeout(30);
    }));

builder.Services.AddIdentity<ApplicationUser, ApplicationRole>(options => {
    options.SignIn.RequireConfirmedAccount = false;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Password.RequireUppercase = true;
    options.Password.RequiredLength = 8;
})
.AddEntityFrameworkStores<ErpDbContext>()
.AddDefaultTokenProviders();

builder.Services.AddSingleton<Microsoft.AspNetCore.Authentication.Cookies.ITicketStore, ERP.Web.Services.MemoryCacheTicketStore>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".ERP2026.Auth";
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.IsEssential = true;
});

builder.Services.AddOptions<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(Microsoft.AspNetCore.Identity.IdentityConstants.ApplicationScheme)
    .Configure<Microsoft.AspNetCore.Authentication.Cookies.ITicketStore>((options, ticketStore) =>
    {
        options.SessionStore = ticketStore;
    });

builder.Services.AddOptions<SecurityStampValidatorOptions>()
    .Configure<IHttpContextAccessor>((options, httpContextAccessor) =>
    {
        options.ValidationInterval = TimeSpan.FromMinutes(5);
        options.OnRefreshingPrincipal = async context =>
        {
            var currentIdentity = context.CurrentPrincipal?.Identities.FirstOrDefault();
            var newIdentity = context.NewPrincipal?.Identities.FirstOrDefault();
            var httpContext = httpContextAccessor.HttpContext;
            if (currentIdentity == null || newIdentity == null || httpContext == null)
                return;

            var services = httpContext.RequestServices;
            var userManager = services.GetService<UserManager<ApplicationUser>>();
            var db = services.GetService<ErpDbContext>();
            if (userManager == null || db == null)
                return;

            var userId = newIdentity.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                         ?? currentIdentity.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
            var user = string.IsNullOrEmpty(userId) ? null : await userManager.FindByIdAsync(userId);
            if (user == null || !user.IsActive)
            {
                context.NewPrincipal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
                await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(
                    httpContext, IdentityConstants.ApplicationScheme);
                return;
            }

            // Preserve only active session selection claims from the current cookie
            var sessionClaimTypes = new HashSet<string>(StringComparer.Ordinal)
            {
                "EmployeeCode", "CompanyId", "CompanyName",
                "BranchId", "BranchName",
                "FiscalYearId", "FiscalYearName"
            };
            foreach (var claim in currentIdentity.Claims)
            {
                if (sessionClaimTypes.Contains(claim.Type) && !newIdentity.HasClaim(claim.Type, claim.Value))
                {
                    newIdentity.AddClaim(claim);
                }
            }

            var userRoleNames = await userManager.GetRolesAsync(user);
            bool isAdmin = userRoleNames.Contains("Admin") || userRoleNames.Contains("System Administrator");
            bool hasAllBranches = isAdmin || user.HasAllBranches;

            // Replace branch & admin flags from DB
            foreach (var old in newIdentity.FindAll("HasAllBranches").Concat(newIdentity.FindAll("IsSuperAdmin")).ToList())
                newIdentity.RemoveClaim(old);
            newIdentity.AddClaim(new System.Security.Claims.Claim("HasAllBranches", hasAllBranches.ToString()));
            newIdentity.AddClaim(new System.Security.Claims.Claim("IsSuperAdmin", isAdmin.ToString()));

            int.TryParse(currentIdentity.FindFirst("BranchId")?.Value, out int activeBranchId);
            int.TryParse(currentIdentity.FindFirst("CompanyId")?.Value, out int activeCompanyId);

            if (!hasAllBranches)
            {
                var allowedBranches = await db.UserBranches.AsNoTracking()
                    .Where(ub => ub.UserId == user.Id && ub.Branch!.IsActive)
                    .Select(ub => new { ub.BranchId, ub.Branch!.CompanyId })
                    .ToListAsync();

                if (activeBranchId > 0 && !allowedBranches.Any(b => b.BranchId == activeBranchId))
                {
                    // Active branch was revoked — force sign-out
                    context.NewPrincipal = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity());
                    await Microsoft.AspNetCore.Authentication.AuthenticationHttpContextExtensions.SignOutAsync(
                        httpContext, IdentityConstants.ApplicationScheme);
                    return;
                }

                foreach (var cid in allowedBranches.Select(b => b.CompanyId).Distinct())
                    newIdentity.AddClaim(new System.Security.Claims.Claim("AllowedCompanyId", cid.ToString()));

                var branchIdsForCompany = activeCompanyId > 0
                    ? allowedBranches.Where(b => b.CompanyId == activeCompanyId).Select(b => b.BranchId)
                    : allowedBranches.Select(b => b.BranchId);
                foreach (var bid in branchIdsForCompany.Distinct())
                    newIdentity.AddClaim(new System.Security.Claims.Claim("AllowedBranchId", bid.ToString()));
            }

            // Refresh Permission claims from RolePermissions for non-admin roles
            if (!isAdmin && userRoleNames.Count > 0)
            {
                var activeRoleIds = await db.Roles.AsNoTracking()
                    .Where(r => r.IsActive && userRoleNames.Contains(r.Name!))
                    .Select(r => r.Id)
                    .ToListAsync();

                if (activeRoleIds.Count > 0)
                {
                    var permCodes = await db.RolePermissions.AsNoTracking()
                        .Where(rp => activeRoleIds.Contains(rp.RoleId) && rp.IsGranted && rp.Permission != null)
                        .Select(rp => rp.Permission!.Code)
                        .Distinct()
                        .ToListAsync();

                    foreach (var code in permCodes)
                    {
                        newIdentity.AddClaim(new System.Security.Claims.Claim("Permission", code));
                    }
                }
            }
        };
    });

builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = false; // BREACH mitigation
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
});

builder.Services.AddMemoryCache();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ERP.Application.Interfaces.ICurrentUserContext, ERP.Infrastructure.Services.CurrentUserContext>();
builder.Services.AddScoped<ERP.Application.Interfaces.ICurrentUserService, ERP.Infrastructure.Services.CurrentUserService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IAuditService, ERP.Infrastructure.Services.AuditService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ICodeSequenceService, ERP.Infrastructure.Services.CodeSequenceService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IJournalEntryValidationService, ERP.Infrastructure.Services.JournalEntryValidationService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IJournalPostingService, ERP.Infrastructure.Services.JournalPostingService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ILayoutContextService, ERP.Infrastructure.Services.LayoutContextService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ILookupService, ERP.Infrastructure.Services.LookupService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IAccountImportService, ERP.Infrastructure.Services.AccountImportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IAccountingReportService, ERP.Infrastructure.Services.AccountingReportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IPaymentMethodPermissionService, ERP.Infrastructure.Services.PaymentMethodPermissionService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ITransactionTypeService, ERP.Infrastructure.Services.TransactionTypeService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ISerialNumberService, ERP.Infrastructure.Services.SerialNumberService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IUniversalDocumentService, ERP.Infrastructure.Services.UniversalDocumentService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ITransactionNavigationService, ERP.Infrastructure.Services.TransactionNavigationService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IDocumentConversionService, ERP.Infrastructure.Services.DocumentConversionService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IDocumentAdjustmentService, ERP.Infrastructure.Services.DocumentAdjustmentService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IFiscalPeriodService, ERP.Infrastructure.Services.FiscalPeriodService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IInventoryAvailabilityService, ERP.Infrastructure.Services.InventoryAvailabilityService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IInventoryCostingService, ERP.Infrastructure.Services.InventoryCostingService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ILandedCostService, ERP.Infrastructure.Services.LandedCostService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ISalesReportService, ERP.Infrastructure.Services.SalesReportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IPurchaseReportService, ERP.Infrastructure.Services.PurchaseReportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IInventoryReportService, ERP.Infrastructure.Services.InventoryReportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IPartyGroupService, ERP.Infrastructure.Services.PartyGroupService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ICurrencyRateService, ERP.Infrastructure.Services.CurrencyRateService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IForeignCurrencyRevaluationService, ERP.Infrastructure.Services.ForeignCurrencyRevaluationService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IFixedAssetCategoryService, ERP.Infrastructure.Services.FixedAssetCategoryService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IFixedAssetService, ERP.Infrastructure.Services.FixedAssetService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IAssetDepreciationService, ERP.Infrastructure.Services.AssetDepreciationService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IFixedAssetReportService, ERP.Infrastructure.Services.FixedAssetReportService>();
builder.Services.AddScoped<ERP.Application.Interfaces.ISystemFormatService, ERP.Infrastructure.Services.SystemFormatService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IChequeService, ERP.Infrastructure.Services.ChequeService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IOutgoingChequeService, ERP.Infrastructure.Services.OutgoingChequeService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IPrintTemplateService, ERP.Infrastructure.Services.PrintTemplateService>();
builder.Services.AddScoped<ERP.Application.Interfaces.IPrintTemplateRenderService, ERP.Infrastructure.Services.Printing.PrintTemplateRenderService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        await ERP.Infrastructure.Data.SeedData.InitializeAsync(services);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    await next();
});
app.UseResponseCompression();
app.UseStaticFiles();

// Request Localization Middleware
var localizationOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RequestLocalizationOptions>>().Value;
app.UseRequestLocalization(localizationOptions);

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<ERP.Web.Middleware.ErpSessionValidationMiddleware>();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
