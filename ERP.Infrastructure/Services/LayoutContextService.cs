using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.Interfaces;
using ERP.Domain.Entities;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ERP.Infrastructure.Services
{
    /// <summary>
    /// Supplies cached organizational context (active fiscal years, allowed companies, allowed branches)
    /// for the global MVC layout without issuing direct DbContext queries inside Razor views.
    /// Uses the exact same cache keys as UserBranchController eviction.
    /// </summary>
    public class LayoutContextService : ILayoutContextService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly IMemoryCache _cache;

        public LayoutContextService(ErpDbContext context, ICurrentUserContext currentUser, IMemoryCache cache)
        {
            _context = context;
            _currentUser = currentUser;
            _cache = cache;
        }

        public async Task<LayoutContextDto> GetLayoutContextAsync(CancellationToken cancellationToken = default)
        {
            var dto = new LayoutContextDto();
            if (!_currentUser.IsAuthenticated)
                return dto;

            dto.ActiveFiscalYears = (await _cache.GetOrCreateAsync("layout_active_fiscal_years", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                return await _context.FiscalYears.AsNoTracking()
                    .Where(f => f.IsActive)
                    .OrderByDescending(f => f.Year)
                    .ToListAsync(cancellationToken);
            })) ?? new List<FiscalYear>();

            string userScopeKey = _currentUser.HasAllBranches ? "all" : (_currentUser.UserId ?? "anon");

            dto.AllowedCompanies = (await _cache.GetOrCreateAsync($"layout_companies_{userScopeKey}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2);
                if (_currentUser.HasAllBranches)
                {
                    return await _context.Companies.AsNoTracking()
                        .Where(c => c.IsActive)
                        .OrderBy(c => c.Code)
                        .ToListAsync(cancellationToken);
                }

                if (!string.IsNullOrEmpty(_currentUser.UserId))
                {
                    return await _context.UserBranches.AsNoTracking()
                        .Where(ub => ub.UserId == _currentUser.UserId &&
                                     ub.Branch != null && ub.Branch.IsActive &&
                                     ub.Branch.Company != null && ub.Branch.Company.IsActive)
                        .Select(ub => ub.Branch!.Company!)
                        .Distinct()
                        .OrderBy(c => c.Code)
                        .ToListAsync(cancellationToken);
                }

                return new List<Company>();
            })) ?? new List<Company>();

            dto.AllowedBranches = (await _cache.GetOrCreateAsync($"layout_branches_{userScopeKey}_{_currentUser.CompanyId}", async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2);
                if (_currentUser.HasAllBranches)
                {
                    return await _context.Branches.AsNoTracking()
                        .Where(b => b.IsActive && b.CompanyId == _currentUser.CompanyId)
                        .OrderBy(b => b.Code)
                        .ToListAsync(cancellationToken);
                }

                if (!string.IsNullOrEmpty(_currentUser.UserId))
                {
                    return await _context.UserBranches.AsNoTracking()
                        .Where(ub => ub.UserId == _currentUser.UserId &&
                                     ub.Branch.IsActive &&
                                     ub.Branch.CompanyId == _currentUser.CompanyId)
                        .Select(ub => ub.Branch)
                        .OrderBy(b => b.Code)
                        .ToListAsync(cancellationToken);
                }

                return new List<Branch>();
            })) ?? new List<Branch>();

            return dto;
        }
    }
}
