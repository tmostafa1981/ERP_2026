using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ERP.Web.Controllers
{
    [Authorize]
    [Route("api/transaction-navigation")]
    [ApiController]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class TransactionNavigationController : ControllerBase
    {
        private readonly ITransactionNavigationService _navService;

        public TransactionNavigationController(ITransactionNavigationService navService)
        {
            _navService = navService;
        }

        [HttpGet("state")]
        [HasPermission("Accounting.JournalVoucher.View,Cash.ReceiptVoucher.View,Cash.PaymentVoucher.View,Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View")]
        public async Task<IActionResult> GetState(
            [FromQuery] TransactionEntityKind entityKind,
            [FromQuery] int? currentId = null,
            [FromQuery] int? transactionTypeId = null,
            [FromQuery] int? voucherType = null,
            [FromQuery] int? fiscalYearId = null,
            [FromQuery] string mode = "Details",
            CancellationToken cancellationToken = default)
        {
            var state = await _navService.GetNavigationStateAsync(new TransactionNavigationRequestDto
            {
                EntityKind = entityKind,
                CurrentId = currentId,
                TransactionTypeId = transactionTypeId,
                VoucherType = voucherType,
                FiscalYearId = fiscalYearId,
                Mode = mode
            }, cancellationToken);

            if (!state.Authorized)
            {
                return Forbid();
            }

            return Ok(state);
        }

        [HttpGet("search")]
        [HasPermission("Accounting.JournalVoucher.View,Cash.ReceiptVoucher.View,Cash.PaymentVoucher.View,Sales.SalesInvoice.View,Purchases.PurchaseInvoice.View,Inventory.Items.View")]
        public async Task<IActionResult> Search(
            [FromQuery] TransactionEntityKind entityKind,
            [FromQuery] string documentNumber,
            [FromQuery] int? transactionTypeId = null,
            [FromQuery] int? voucherType = null,
            [FromQuery] int? fiscalYearId = null,
            [FromQuery] string mode = "Details",
            CancellationToken cancellationToken = default)
        {
            var result = await _navService.SearchByNumberAsync(
                entityKind,
                documentNumber,
                transactionTypeId,
                voucherType,
                fiscalYearId,
                mode,
                cancellationToken);

            return Ok(result);
        }
    }
}
