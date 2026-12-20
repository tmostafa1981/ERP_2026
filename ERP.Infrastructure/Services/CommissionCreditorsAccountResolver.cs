using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    /// <summary>
    /// Resolves the active leaf GLAccount IDs belonging strictly to the "دائنون عمولات / Commission Creditors"
    /// subtree in the existing Chart of Accounts without assuming hardcoded IDs.
    /// </summary>
    public static class CommissionCreditorsAccountResolver
    {
        public const string RootAccountSettingKey = "CommissionCreditorsRootAccountId";

        public static async Task<HashSet<int>> GetAllowedAccountIdsAsync(
            ErpDbContext context,
            int? branchId = null,
            CancellationToken cancellationToken = default)
        {
            var allAccounts = await context.GLAccounts
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Select(a => new
                {
                    a.Id,
                    a.ParentId,
                    a.Code,
                    a.NameAr,
                    a.NameEn,
                    a.IsGroup,
                    a.IsActive,
                    a.BranchId
                })
                .ToListAsync(cancellationToken);

            var rootIds = new HashSet<int>();

            // 1. Optional explicit SystemSetting override if configured
            var configuredRootSetting = await context.SystemSettings
                .AsNoTracking()
                .Where(s => s.SettingKey == RootAccountSettingKey)
                .Select(s => s.SettingValue)
                .FirstOrDefaultAsync(cancellationToken);

            if (!string.IsNullOrWhiteSpace(configuredRootSetting) && int.TryParse(configuredRootSetting.Trim(), out var configuredRootId))
            {
                if (allAccounts.Any(a => a.Id == configuredRootId && a.IsActive))
                {
                    rootIds.Add(configuredRootId);
                }
            }

            // 2. Dynamic resolution from the Chart of Accounts hierarchy by Arabic/English group name
            if (rootIds.Count == 0)
            {
                foreach (var acc in allAccounts)
                {
                    if (!acc.IsGroup || !acc.IsActive)
                        continue;

                    string ar = acc.NameAr ?? string.Empty;
                    string en = acc.NameEn ?? string.Empty;

                    bool matchesName =
                        ar.Contains("دائنون عمولات", StringComparison.OrdinalIgnoreCase) ||
                        ar.Contains("دائنون العمولات", StringComparison.OrdinalIgnoreCase) ||
                        ar.Contains("دائني العمولات", StringComparison.OrdinalIgnoreCase) ||
                        en.Contains("Commission Creditors", StringComparison.OrdinalIgnoreCase) ||
                        en.Contains("Creditors commissions", StringComparison.OrdinalIgnoreCase) ||
                        en.Contains("Creditors Commissions", StringComparison.OrdinalIgnoreCase);

                    if (matchesName)
                    {
                        rootIds.Add(acc.Id);
                    }
                }
            }

            if (rootIds.Count == 0)
                return new HashSet<int>();

            // Build parent -> children adjacency list
            var childrenByParent = new Dictionary<int, List<int>>();
            foreach (var acc in allAccounts)
            {
                if (acc.ParentId.HasValue)
                {
                    if (!childrenByParent.TryGetValue(acc.ParentId.Value, out var list))
                    {
                        list = new List<int>();
                        childrenByParent[acc.ParentId.Value] = list;
                    }
                    list.Add(acc.Id);
                }
            }

            // BFS traversal to collect every descendant node under the Commission Creditors group(s)
            var visited = new HashSet<int>(rootIds);
            var queue = new Queue<int>(rootIds);
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                if (childrenByParent.TryGetValue(current, out var children))
                {
                    foreach (var childId in children)
                    {
                        if (visited.Add(childId))
                        {
                            queue.Enqueue(childId);
                        }
                    }
                }
            }

            // Return only active transactional (non-group) leaf accounts accessible to the branch
            var allowedLeafIds = new HashSet<int>();
            foreach (var acc in allAccounts)
            {
                if (!visited.Contains(acc.Id))
                    continue;
                if (acc.IsGroup || !acc.IsActive)
                    continue;
                if (branchId.HasValue && branchId.Value > 0 && acc.BranchId.HasValue && acc.BranchId.Value != branchId.Value)
                    continue;

                allowedLeafIds.Add(acc.Id);
            }

            return allowedLeafIds;
        }

        public static async Task<bool> IsValidCommissionCreditorAccountAsync(
            ErpDbContext context,
            int accountId,
            int? branchId = null,
            CancellationToken cancellationToken = default)
        {
            if (accountId <= 0)
                return false;

            var allowedIds = await GetAllowedAccountIdsAsync(context, branchId, cancellationToken);
            return allowedIds.Contains(accountId);
        }
    }
}
