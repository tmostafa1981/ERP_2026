using System;
using System.Linq;
using System.Threading.Tasks;
using ERP.Domain.Entities;
using ERP.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Data
{
    public static partial class SeedData
    {
        /// <summary>
        /// Ensures the 4 employee testing accounts (Purchasing, Sales, Treasury, Notes Receivable)
        /// exist with their assigned roles and default branch access.
        /// </summary>
        public static async Task EnsureTestUsersAsync(
            ErpDbContext context,
            UserManager<ApplicationUser> userManager)
        {
            var testAccounts = new (string UserName, string Email, string FullNameAr, string FullNameEn, string EmployeeCode, string RoleName, string Password)[]
            {
                ("purchase_test", "purchase_test@erp.com", "موظف اختبار المشتريات", "Purchasing Test User", "TEST-PUR", "Purchase User", "Test@2026"),
                ("sales_test", "sales_test@erp.com", "موظف اختبار المبيعات", "Sales Test User", "TEST-SLS", "Sales User", "Test@2026"),
                ("treasury_test", "treasury_test@erp.com", "موظف اختبار الخزينة", "Treasury Test User", "TEST-CSH", "Cashier", "Test@2026"),
                ("cheque_test", "cheque_test@erp.com", "موظف اختبار أوراق القبض", "Notes Receivable Test User", "TEST-CHQ", "Cheque Officer", "Test@2026"),
                ("inventory_test", "inventory_test@erp.com", "موظف اختبار المخازن", "Inventory Test User", "TEST-INV", "Inventory User", "Test@2026")
            };

            var activeBranchIds = await context.Branches
                .Where(b => b.IsActive)
                .Select(b => b.Id)
                .ToListAsync();

            foreach (var acc in testAccounts)
            {
                var user = await userManager.FindByNameAsync(acc.UserName);
                if (user == null)
                {
                    user = new ApplicationUser
                    {
                        UserName = acc.UserName,
                        Email = acc.Email,
                        FullName = acc.FullNameEn,
                        FullNameAr = acc.FullNameAr,
                        FullNameEn = acc.FullNameEn,
                        EmployeeCode = acc.EmployeeCode,
                        HasAllBranches = false,
                        PasswordResetRequired = false,
                        IsActive = true,
                        EmailConfirmed = true,
                        CreatedAt = DateTime.UtcNow
                    };

                    var createResult = await userManager.CreateAsync(user, acc.Password);
                    if (!createResult.Succeeded)
                    {
                        continue;
                    }
                }

                if (!await userManager.IsInRoleAsync(user, acc.RoleName))
                {
                    await userManager.AddToRoleAsync(user, acc.RoleName);
                }

                if (activeBranchIds.Any())
                {
                    var existingBranchIds = (await context.UserBranches
                        .Where(ub => ub.UserId == user.Id)
                        .Select(ub => ub.BranchId)
                        .ToListAsync()).ToHashSet();

                    var missingBranches = activeBranchIds
                        .Where(bid => !existingBranchIds.Contains(bid))
                        .Select(bid => new UserBranch
                        {
                            UserId = user.Id,
                            BranchId = bid
                        })
                        .ToList();

                    if (missingBranches.Any())
                    {
                        context.UserBranches.AddRange(missingBranches);
                        await context.SaveChangesAsync();
                    }
                }
            }
        }
    }
}
