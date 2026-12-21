using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ERP.Domain.Entities;

namespace ERP.Application.Interfaces
{
    public class LayoutContextDto
    {
        public List<FiscalYear> ActiveFiscalYears { get; set; } = new();
        public List<Company> AllowedCompanies { get; set; } = new();
        public List<Branch> AllowedBranches { get; set; } = new();
    }

    public interface ILayoutContextService
    {
        Task<LayoutContextDto> GetLayoutContextAsync(CancellationToken cancellationToken = default);
    }
}
