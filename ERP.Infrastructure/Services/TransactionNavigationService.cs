using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs;
using ERP.Application.Interfaces;
using ERP.Domain.Enums;
using ERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace ERP.Infrastructure.Services
{
    public class TransactionNavigationService : ITransactionNavigationService
    {
        private readonly ErpDbContext _context;
        private readonly ICurrentUserContext _currentUser;
        private readonly ITransactionTypeService _ttService;

        public TransactionNavigationService(
            ErpDbContext context,
            ICurrentUserContext currentUser,
            ITransactionTypeService ttService)
        {
            _context = context;
            _currentUser = currentUser;
            _ttService = ttService;
        }

        private static bool IsArabic => CultureInfo.CurrentUICulture.Name.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

        public async Task<TransactionNavigationStateDto> GetNavigationStateAsync(
            TransactionNavigationRequestDto request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || !_currentUser.IsAuthenticated)
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            string normalizedMode = NormalizeMode(request.Mode);

            return request.EntityKind switch
            {
                TransactionEntityKind.UniversalDocument => await GetUniversalDocumentStateAsync(request, normalizedMode, cancellationToken),
                TransactionEntityKind.CashBankVoucher => await GetVoucherStateAsync(request, normalizedMode, cancellationToken),
                TransactionEntityKind.JournalEntry => await GetJournalEntryStateAsync(request, normalizedMode, cancellationToken),
                TransactionEntityKind.CurrencyRevaluation => await GetRevaluationStateAsync(request, normalizedMode, cancellationToken),
                _ => new TransactionNavigationStateDto { Authorized = false }
            };
        }

        public async Task<TransactionSearchResultDto> SearchByNumberAsync(
            TransactionEntityKind entityKind,
            string documentNumber,
            int? transactionTypeId = null,
            int? voucherType = null,
            int? fiscalYearId = null,
            string mode = "Details",
            CancellationToken cancellationToken = default)
        {
            if (!_currentUser.IsAuthenticated)
            {
                return new TransactionSearchResultDto
                {
                    Found = false,
                    ErrorMessage = IsArabic ? "يجب تسجيل الدخول أولاً." : "Authentication required."
                };
            }

            var term = documentNumber?.Trim();
            if (string.IsNullOrWhiteSpace(term))
            {
                return new TransactionSearchResultDto
                {
                    Found = false,
                    ErrorMessage = IsArabic ? "يرجى إدخال رقم المستند للبحث." : "Please enter a document number to search."
                };
            }

            string normalizedMode = NormalizeMode(mode);

            return entityKind switch
            {
                TransactionEntityKind.UniversalDocument => await SearchUniversalDocumentAsync(term, transactionTypeId, fiscalYearId, normalizedMode, cancellationToken),
                TransactionEntityKind.CashBankVoucher => await SearchVoucherAsync(term, voucherType, fiscalYearId, normalizedMode, cancellationToken),
                TransactionEntityKind.JournalEntry => await SearchJournalEntryAsync(term, fiscalYearId, normalizedMode, cancellationToken),
                TransactionEntityKind.CurrencyRevaluation => await SearchRevaluationAsync(term, fiscalYearId, cancellationToken),
                _ => new TransactionSearchResultDto
                {
                    Found = false,
                    ErrorMessage = IsArabic ? "نوع الحركة غير مدعوم." : "Unsupported transaction type."
                }
            };
        }

        // ═══════════════════════════════════════════════════════════════════════
        // 1. UNIVERSAL DOCUMENTS (Sales, Purchases, Returns, Orders, Inventory, Transfers)
        // ═══════════════════════════════════════════════════════════════════════
        private async Task<TransactionNavigationStateDto> GetUniversalDocumentStateAsync(
            TransactionNavigationRequestDto request,
            string mode,
            CancellationToken ct)
        {
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(request.FiscalYearId);
            string userId = _currentUser.UserId ?? string.Empty;

            int? targetTypeId = request.TransactionTypeId;
            DateTime? currentDate = null;
            int? currentId = request.CurrentId;
            string? currentNumber = null;
            string? typeName = null;
            string? branchName = _currentUser.BranchName;
            string? fyName = _currentUser.FiscalYearName;
            bool currentExists = false;

            if (currentId.HasValue && currentId.Value > 0)
            {
                var cur = await _context.DocumentHeaders
                    .AsNoTracking()
                    .Where(h => h.Id == currentId.Value)
                    .Select(h => new
                    {
                        h.Id,
                        h.BranchId,
                        h.FiscalYearId,
                        h.TransactionTypeId,
                        h.DocumentNumber,
                        h.DocumentDate,
                        TypeNameAr = h.TransactionType != null ? h.TransactionType.NameAr : null,
                        TypeNameEn = h.TransactionType != null ? h.TransactionType.NameEn : null,
                        BranchNameAr = h.Branch != null ? h.Branch.NameAr : null,
                        BranchNameEn = h.Branch != null ? h.Branch.NameEn : null,
                        BranchNameFallback = h.Branch != null ? h.Branch.Name : null,
                        FyName = h.FiscalYear != null ? h.FiscalYear.Year : null
                    })
                    .FirstOrDefaultAsync(ct);

                if (cur != null)
                {
                    if (!CanAccessRecordBranch(cur.BranchId))
                    {
                        return new TransactionNavigationStateDto { Authorized = false };
                    }

                    currentExists = true;
                    activeBranchId = cur.BranchId;
                    if (activeFyId <= 0) activeFyId = cur.FiscalYearId;
                    targetTypeId = cur.TransactionTypeId;
                    currentDate = cur.DocumentDate;
                    currentNumber = cur.DocumentNumber;
                    typeName = PickLocalized(cur.TypeNameAr, cur.TypeNameEn);
                    branchName = PickLocalized(cur.BranchNameAr, cur.BranchNameEn, cur.BranchNameFallback);
                    fyName = cur.FyName ?? fyName;
                }
            }

            if (!targetTypeId.HasValue || targetTypeId.Value <= 0)
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            bool canView = await _ttService.HasPermissionAsync(userId, targetTypeId.Value, "view");
            if (!canView)
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            bool canEdit = mode == "Edit" && await _ttService.HasPermissionAsync(userId, targetTypeId.Value, "edit");
            string action = canEdit ? "Edit" : "Details";

            if (string.IsNullOrWhiteSpace(typeName))
            {
                var tt = await _context.TransactionTypes
                    .AsNoTracking()
                    .Where(t => t.Id == targetTypeId.Value)
                    .Select(t => new { t.NameAr, t.NameEn })
                    .FirstOrDefaultAsync(ct);
                typeName = PickLocalized(tt?.NameAr, tt?.NameEn);
            }

            var scope = _context.DocumentHeaders
                .AsNoTracking()
                .Where(h => h.TransactionTypeId == targetTypeId.Value);

            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);

            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            int? firstId = await scope
                .OrderBy(h => h.DocumentDate).ThenBy(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            if (!firstId.HasValue)
            {
                return new TransactionNavigationStateDto
                {
                    Authorized = true,
                    CurrentDocumentExists = currentExists,
                    HasAnyDocuments = false,
                    CurrentId = currentExists ? currentId : null,
                    CurrentNumber = currentNumber,
                    CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                    TransactionTypeName = typeName,
                    BranchName = branchName,
                    FiscalYearName = fyName
                };
            }

            int? lastId = await scope
                .OrderByDescending(h => h.DocumentDate).ThenByDescending(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            int? prevId = null;
            int? nextId = null;

            if (currentExists && currentDate.HasValue && currentId.HasValue)
            {
                var curDateVal = currentDate.Value;
                var curIdVal = currentId.Value;

                if (curIdVal != firstId.Value)
                {
                    prevId = await scope
                        .Where(h => h.DocumentDate < curDateVal || (h.DocumentDate == curDateVal && h.Id < curIdVal))
                        .OrderByDescending(h => h.DocumentDate).ThenByDescending(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }

                if (lastId.HasValue && curIdVal != lastId.Value)
                {
                    nextId = await scope
                        .Where(h => h.DocumentDate > curDateVal || (h.DocumentDate == curDateVal && h.Id > curIdVal))
                        .OrderBy(h => h.DocumentDate).ThenBy(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }
            }
            else
            {
                // On Create screen (no current document), Previous jumps to Last saved document
                prevId = lastId;
            }

            return new TransactionNavigationStateDto
            {
                Authorized = true,
                CurrentDocumentExists = currentExists,
                HasAnyDocuments = true,
                CurrentId = currentExists ? currentId : null,
                CurrentNumber = currentNumber,
                CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                TransactionTypeName = typeName,
                BranchName = branchName,
                FiscalYearName = fyName,
                FirstId = firstId,
                PreviousId = prevId,
                NextId = nextId,
                LastId = lastId,
                FirstUrl = BuildUrl("Documents", action, firstId),
                PreviousUrl = BuildUrl("Documents", action, prevId),
                NextUrl = BuildUrl("Documents", action, nextId),
                LastUrl = BuildUrl("Documents", action, lastId)
            };
        }

        private async Task<TransactionSearchResultDto> SearchUniversalDocumentAsync(
            string term,
            int? transactionTypeId,
            int? fiscalYearId,
            string mode,
            CancellationToken ct)
        {
            if (!transactionTypeId.HasValue || transactionTypeId.Value <= 0)
            {
                return NotFoundResult();
            }

            string userId = _currentUser.UserId ?? string.Empty;
            if (!await _ttService.HasPermissionAsync(userId, transactionTypeId.Value, "view"))
            {
                return UnauthorizedSearchResult();
            }

            bool canEdit = mode == "Edit" && await _ttService.HasPermissionAsync(userId, transactionTypeId.Value, "edit");
            string action = canEdit ? "Edit" : "Details";

            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(fiscalYearId);

            var scope = _context.DocumentHeaders
                .AsNoTracking()
                .Where(h => h.TransactionTypeId == transactionTypeId.Value);

            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);

            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            // 1. Exact match using IX_DocumentHeaders_Branch_FY_Type_Number
            var match = await scope
                .Where(h => h.DocumentNumber == term)
                .Select(h => new { h.Id, h.DocumentNumber })
                .FirstOrDefaultAsync(ct);

            // 2. Numeric suffix fallback (e.g., user types "28" -> matches "...-00028")
            if (match == null && long.TryParse(term, out long seqNum))
            {
                string padded5 = "-" + seqNum.ToString("D5");
                string plainDash = "-" + seqNum.ToString();
                match = await scope
                    .Where(h => h.DocumentNumber.EndsWith(padded5) || h.DocumentNumber.EndsWith(plainDash))
                    .OrderByDescending(h => h.DocumentDate).ThenByDescending(h => h.Id)
                    .Select(h => new { h.Id, h.DocumentNumber })
                    .FirstOrDefaultAsync(ct);
            }

            if (match == null)
                return NotFoundResult(term);

            return new TransactionSearchResultDto
            {
                Found = true,
                DocumentId = match.Id,
                DocumentNumber = match.DocumentNumber,
                TargetUrl = BuildUrl("Documents", action, match.Id)
            };
        }

        // ═══════════════════════════════════════════════════════════════════════
        // 2. CASH & BANK VOUCHERS (Receipt & Payment Vouchers)
        // ═══════════════════════════════════════════════════════════════════════
        private async Task<TransactionNavigationStateDto> GetVoucherStateAsync(
            TransactionNavigationRequestDto request,
            string mode,
            CancellationToken ct)
        {
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(request.FiscalYearId);

            VoucherType? voucherType = request.VoucherType.HasValue && request.VoucherType.Value >= 0 && request.VoucherType.Value <= byte.MaxValue && Enum.IsDefined(typeof(VoucherType), (byte)request.VoucherType.Value)
                ? (VoucherType)(byte)request.VoucherType.Value
                : null;

            DateTime? currentDate = null;
            int? currentId = request.CurrentId;
            string? currentNumber = null;
            string? branchName = _currentUser.BranchName;
            string? fyName = _currentUser.FiscalYearName;
            bool currentExists = false;

            if (currentId.HasValue && currentId.Value > 0)
            {
                var cur = await _context.VoucherHeaders
                    .AsNoTracking()
                    .Where(h => h.Id == currentId.Value)
                    .Select(h => new
                    {
                        h.Id,
                        h.BranchId,
                        h.FiscalYearId,
                        h.VoucherType,
                        h.VoucherNumber,
                        h.VoucherDate,
                        BranchNameAr = h.Branch != null ? h.Branch.NameAr : null,
                        BranchNameEn = h.Branch != null ? h.Branch.NameEn : null,
                        BranchNameFallback = h.Branch != null ? h.Branch.Name : null,
                        FyName = h.FiscalYear != null ? h.FiscalYear.Year : null
                    })
                    .FirstOrDefaultAsync(ct);

                if (cur != null)
                {
                    if (!CanAccessRecordBranch(cur.BranchId))
                    {
                        return new TransactionNavigationStateDto { Authorized = false };
                    }

                    currentExists = true;
                    activeBranchId = cur.BranchId;
                    if (activeFyId <= 0) activeFyId = cur.FiscalYearId;
                    voucherType = cur.VoucherType;
                    currentDate = cur.VoucherDate;
                    currentNumber = cur.VoucherNumber;
                    branchName = PickLocalized(cur.BranchNameAr, cur.BranchNameEn, cur.BranchNameFallback);
                    fyName = cur.FyName ?? fyName;
                }
            }

            if (!voucherType.HasValue)
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            string viewPerm = voucherType.Value == VoucherType.Receipt ? "Cash.ReceiptVoucher.View" : "Cash.PaymentVoucher.View";
            string editPerm = voucherType.Value == VoucherType.Receipt ? "Cash.ReceiptVoucher.Edit" : "Cash.PaymentVoucher.Edit";

            if (!_currentUser.HasPermission(viewPerm))
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            string action = (mode == "Edit" && _currentUser.HasPermission(editPerm)) ? "Edit" : "Details";
            string typeName = voucherType.Value == VoucherType.Receipt
                ? (IsArabic ? "سند قبض" : "Receipt Voucher")
                : (IsArabic ? "سند صرف" : "Payment Voucher");

            var scope = _context.VoucherHeaders
                .AsNoTracking()
                .Where(h => h.VoucherType == voucherType.Value);

            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);

            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            int? firstId = await scope
                .OrderBy(h => h.VoucherDate).ThenBy(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            if (!firstId.HasValue)
            {
                return new TransactionNavigationStateDto
                {
                    Authorized = true,
                    CurrentDocumentExists = currentExists,
                    HasAnyDocuments = false,
                    CurrentId = currentExists ? currentId : null,
                    CurrentNumber = currentNumber,
                    CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                    TransactionTypeName = typeName,
                    BranchName = branchName,
                    FiscalYearName = fyName
                };
            }

            int? lastId = await scope
                .OrderByDescending(h => h.VoucherDate).ThenByDescending(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            int? prevId = null;
            int? nextId = null;

            if (currentExists && currentDate.HasValue && currentId.HasValue)
            {
                var curDateVal = currentDate.Value;
                var curIdVal = currentId.Value;

                if (curIdVal != firstId.Value)
                {
                    prevId = await scope
                        .Where(h => h.VoucherDate < curDateVal || (h.VoucherDate == curDateVal && h.Id < curIdVal))
                        .OrderByDescending(h => h.VoucherDate).ThenByDescending(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }

                if (lastId.HasValue && curIdVal != lastId.Value)
                {
                    nextId = await scope
                        .Where(h => h.VoucherDate > curDateVal || (h.VoucherDate == curDateVal && h.Id > curIdVal))
                        .OrderBy(h => h.VoucherDate).ThenBy(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }
            }
            else
            {
                prevId = lastId;
            }

            return new TransactionNavigationStateDto
            {
                Authorized = true,
                CurrentDocumentExists = currentExists,
                HasAnyDocuments = true,
                CurrentId = currentExists ? currentId : null,
                CurrentNumber = currentNumber,
                CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                TransactionTypeName = typeName,
                BranchName = branchName,
                FiscalYearName = fyName,
                FirstId = firstId,
                PreviousId = prevId,
                NextId = nextId,
                LastId = lastId,
                FirstUrl = BuildUrl("CashBankVouchers", action, firstId),
                PreviousUrl = BuildUrl("CashBankVouchers", action, prevId),
                NextUrl = BuildUrl("CashBankVouchers", action, nextId),
                LastUrl = BuildUrl("CashBankVouchers", action, lastId)
            };
        }

        private async Task<TransactionSearchResultDto> SearchVoucherAsync(
            string term,
            int? voucherTypeInt,
            int? fiscalYearId,
            string mode,
            CancellationToken ct)
        {
            if (!voucherTypeInt.HasValue || voucherTypeInt.Value < 0 || voucherTypeInt.Value > byte.MaxValue || !Enum.IsDefined(typeof(VoucherType), (byte)voucherTypeInt.Value))
            {
                return NotFoundResult();
            }

            var vt = (VoucherType)(byte)voucherTypeInt.Value;
            string viewPerm = vt == VoucherType.Receipt ? "Cash.ReceiptVoucher.View" : "Cash.PaymentVoucher.View";
            string editPerm = vt == VoucherType.Receipt ? "Cash.ReceiptVoucher.Edit" : "Cash.PaymentVoucher.Edit";

            if (!_currentUser.HasPermission(viewPerm))
            {
                return UnauthorizedSearchResult();
            }

            string action = (mode == "Edit" && _currentUser.HasPermission(editPerm)) ? "Edit" : "Details";
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(fiscalYearId);

            var scope = _context.VoucherHeaders
                .AsNoTracking()
                .Where(h => h.VoucherType == vt);

            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);

            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            var match = await scope
                .Where(h => h.VoucherNumber == term)
                .Select(h => new { h.Id, h.VoucherNumber })
                .FirstOrDefaultAsync(ct);

            if (match == null && long.TryParse(term, out long seqNum))
            {
                string padded5 = "-" + seqNum.ToString("D5");
                string plainDash = "-" + seqNum.ToString();
                match = await scope
                    .Where(h => h.VoucherNumber.EndsWith(padded5) || h.VoucherNumber.EndsWith(plainDash))
                    .OrderByDescending(h => h.VoucherDate).ThenByDescending(h => h.Id)
                    .Select(h => new { h.Id, h.VoucherNumber })
                    .FirstOrDefaultAsync(ct);
            }

            if (match == null)
                return NotFoundResult(term);

            return new TransactionSearchResultDto
            {
                Found = true,
                DocumentId = match.Id,
                DocumentNumber = match.VoucherNumber,
                TargetUrl = BuildUrl("CashBankVouchers", action, match.Id)
            };
        }

        // ═══════════════════════════════════════════════════════════════════════
        // 3. JOURNAL ENTRIES
        // ═══════════════════════════════════════════════════════════════════════
        private async Task<TransactionNavigationStateDto> GetJournalEntryStateAsync(
            TransactionNavigationRequestDto request,
            string mode,
            CancellationToken ct)
        {
            if (!_currentUser.HasPermission("Accounting.JournalVoucher.View"))
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            bool preferEdit = mode == "Edit" && _currentUser.HasPermission("Accounting.JournalVoucher.Edit");
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(request.FiscalYearId);

            DateTime? currentDate = null;
            int? currentId = request.CurrentId;
            string? currentNumber = null;
            string? branchName = _currentUser.BranchName;
            string? fyName = _currentUser.FiscalYearName;
            bool currentExists = false;

            if (currentId.HasValue && currentId.Value > 0)
            {
                var cur = await _context.JournalEntryHeaders
                    .AsNoTracking()
                    .Where(h => h.Id == currentId.Value)
                    .Select(h => new
                    {
                        h.Id,
                        h.BranchId,
                        h.FiscalYearId,
                        h.EntryNumber,
                        h.EntryDate,
                        BranchNameAr = h.Branch != null ? h.Branch.NameAr : null,
                        BranchNameEn = h.Branch != null ? h.Branch.NameEn : null,
                        BranchNameFallback = h.Branch != null ? h.Branch.Name : null,
                        FyName = h.FiscalYear != null ? h.FiscalYear.Year : null
                    })
                    .FirstOrDefaultAsync(ct);

                if (cur != null)
                {
                    if (!CanAccessRecordBranch(cur.BranchId))
                    {
                        return new TransactionNavigationStateDto { Authorized = false };
                    }

                    currentExists = true;
                    activeBranchId = cur.BranchId;
                    if (activeFyId <= 0) activeFyId = cur.FiscalYearId;
                    currentDate = cur.EntryDate;
                    currentNumber = cur.EntryNumber;
                    branchName = PickLocalized(cur.BranchNameAr, cur.BranchNameEn, cur.BranchNameFallback);
                    fyName = cur.FyName ?? fyName;
                }
            }

            string typeName = IsArabic ? "قيد يومية" : "Journal Entry";

            var scope = _context.JournalEntryHeaders.AsNoTracking();
            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);
            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            var first = await scope
                .OrderBy(h => h.EntryDate).ThenBy(h => h.Id)
                .Select(h => new { h.Id, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                .FirstOrDefaultAsync(ct);

            if (first == null)
            {
                return new TransactionNavigationStateDto
                {
                    Authorized = true,
                    CurrentDocumentExists = currentExists,
                    HasAnyDocuments = false,
                    CurrentId = currentExists ? currentId : null,
                    CurrentNumber = currentNumber,
                    CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                    TransactionTypeName = typeName,
                    BranchName = branchName,
                    FiscalYearName = fyName
                };
            }

            var last = await scope
                .OrderByDescending(h => h.EntryDate).ThenByDescending(h => h.Id)
                .Select(h => new { h.Id, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                .FirstOrDefaultAsync(ct);

            (int Id, bool IsManual)? prev = null;
            (int Id, bool IsManual)? next = null;

            if (currentExists && currentDate.HasValue && currentId.HasValue)
            {
                var curDateVal = currentDate.Value;
                var curIdVal = currentId.Value;

                if (curIdVal != first.Id)
                {
                    var p = await scope
                        .Where(h => h.EntryDate < curDateVal || (h.EntryDate == curDateVal && h.Id < curIdVal))
                        .OrderByDescending(h => h.EntryDate).ThenByDescending(h => h.Id)
                        .Select(h => new { h.Id, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                        .FirstOrDefaultAsync(ct);
                    if (p != null) prev = (p.Id, p.IsManual);
                }

                if (last != null && curIdVal != last.Id)
                {
                    var n = await scope
                        .Where(h => h.EntryDate > curDateVal || (h.EntryDate == curDateVal && h.Id > curIdVal))
                        .OrderBy(h => h.EntryDate).ThenBy(h => h.Id)
                        .Select(h => new { h.Id, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                        .FirstOrDefaultAsync(ct);
                    if (n != null) next = (n.Id, n.IsManual);
                }
            }
            else if (last != null)
            {
                prev = (last.Id, last.IsManual);
            }

            string ResolveJvAction(bool isManual) => (preferEdit && isManual) ? "Edit" : "Details";

            return new TransactionNavigationStateDto
            {
                Authorized = true,
                CurrentDocumentExists = currentExists,
                HasAnyDocuments = true,
                CurrentId = currentExists ? currentId : null,
                CurrentNumber = currentNumber,
                CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                TransactionTypeName = typeName,
                BranchName = branchName,
                FiscalYearName = fyName,
                FirstId = first.Id,
                PreviousId = prev?.Id,
                NextId = next?.Id,
                LastId = last?.Id,
                FirstUrl = BuildUrl("JournalEntries", ResolveJvAction(first.IsManual), first.Id),
                PreviousUrl = prev.HasValue ? BuildUrl("JournalEntries", ResolveJvAction(prev.Value.IsManual), prev.Value.Id) : null,
                NextUrl = next.HasValue ? BuildUrl("JournalEntries", ResolveJvAction(next.Value.IsManual), next.Value.Id) : null,
                LastUrl = last != null ? BuildUrl("JournalEntries", ResolveJvAction(last.IsManual), last.Id) : null
            };
        }

        private async Task<TransactionSearchResultDto> SearchJournalEntryAsync(
            string term,
            int? fiscalYearId,
            string mode,
            CancellationToken ct)
        {
            if (!_currentUser.HasPermission("Accounting.JournalVoucher.View"))
            {
                return UnauthorizedSearchResult();
            }

            bool preferEdit = mode == "Edit" && _currentUser.HasPermission("Accounting.JournalVoucher.Edit");
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(fiscalYearId);

            var scope = _context.JournalEntryHeaders.AsNoTracking();
            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == activeBranchId);
            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            var match = await scope
                .Where(h => h.EntryNumber == term)
                .Select(h => new { h.Id, h.EntryNumber, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                .FirstOrDefaultAsync(ct);

            if (match == null && long.TryParse(term, out long seqNum))
            {
                string padded5 = "-" + seqNum.ToString("D5");
                string plainDash = "-" + seqNum.ToString();
                match = await scope
                    .Where(h => h.EntryNumber.EndsWith(padded5) || h.EntryNumber.EndsWith(plainDash))
                    .OrderByDescending(h => h.EntryDate).ThenByDescending(h => h.Id)
                    .Select(h => new { h.Id, h.EntryNumber, IsManual = h.SourceDocumentType == SourceDocumentType.ManualJV })
                    .FirstOrDefaultAsync(ct);
            }

            if (match == null)
                return NotFoundResult(term);

            string action = (preferEdit && match.IsManual) ? "Edit" : "Details";
            return new TransactionSearchResultDto
            {
                Found = true,
                DocumentId = match.Id,
                DocumentNumber = match.EntryNumber,
                TargetUrl = BuildUrl("JournalEntries", action, match.Id)
            };
        }

        // ═══════════════════════════════════════════════════════════════════════
        // 4. CURRENCY REVALUATIONS
        // ═══════════════════════════════════════════════════════════════════════
        private async Task<TransactionNavigationStateDto> GetRevaluationStateAsync(
            TransactionNavigationRequestDto request,
            string mode,
            CancellationToken ct)
        {
            if (!_currentUser.HasPermission("Accounting.CurrencyRevaluation.View"))
            {
                return new TransactionNavigationStateDto { Authorized = false };
            }

            int activeCompanyId = _currentUser.CompanyId;
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(request.FiscalYearId);

            DateTime? currentDate = null;
            int? currentId = request.CurrentId;
            string? currentNumber = null;
            string? branchName = _currentUser.BranchName;
            string? fyName = _currentUser.FiscalYearName;
            bool currentExists = false;

            if (currentId.HasValue && currentId.Value > 0)
            {
                var cur = await _context.RevaluationHeaders
                    .AsNoTracking()
                    .Where(h => h.Id == currentId.Value)
                    .Select(h => new
                    {
                        h.Id,
                        h.CompanyId,
                        h.BranchId,
                        h.FiscalYearId,
                        h.RevaluationNumber,
                        h.RevaluationDate,
                        BranchNameAr = h.Branch != null ? h.Branch.NameAr : null,
                        BranchNameEn = h.Branch != null ? h.Branch.NameEn : null,
                        BranchNameFallback = h.Branch != null ? h.Branch.Name : null,
                        FyName = h.FiscalYear != null ? h.FiscalYear.Year : null
                    })
                    .FirstOrDefaultAsync(ct);

                if (cur != null)
                {
                    if (activeCompanyId > 0 && cur.CompanyId != activeCompanyId)
                        return new TransactionNavigationStateDto { Authorized = false };
                    if (cur.BranchId.HasValue && !CanAccessRecordBranch(cur.BranchId.Value))
                        return new TransactionNavigationStateDto { Authorized = false };

                    currentExists = true;
                    if (activeFyId <= 0) activeFyId = cur.FiscalYearId;
                    currentDate = cur.RevaluationDate;
                    currentNumber = cur.RevaluationNumber;
                    branchName = cur.BranchId.HasValue
                        ? PickLocalized(cur.BranchNameAr, cur.BranchNameEn, cur.BranchNameFallback)
                        : (IsArabic ? "جميع الفروع" : "All Branches");
                    fyName = cur.FyName ?? fyName;
                }
            }

            string typeName = IsArabic ? "إعادة تقييم عملة" : "Currency Revaluation";

            var scope = _context.RevaluationHeaders.AsNoTracking();
            if (activeCompanyId > 0)
                scope = scope.Where(h => h.CompanyId == activeCompanyId);
            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == null || h.BranchId == activeBranchId);
            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            int? firstId = await scope
                .OrderBy(h => h.RevaluationDate).ThenBy(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            if (!firstId.HasValue)
            {
                return new TransactionNavigationStateDto
                {
                    Authorized = true,
                    CurrentDocumentExists = currentExists,
                    HasAnyDocuments = false,
                    CurrentId = currentExists ? currentId : null,
                    CurrentNumber = currentNumber,
                    CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                    TransactionTypeName = typeName,
                    BranchName = branchName,
                    FiscalYearName = fyName
                };
            }

            int? lastId = await scope
                .OrderByDescending(h => h.RevaluationDate).ThenByDescending(h => h.Id)
                .Select(h => (int?)h.Id)
                .FirstOrDefaultAsync(ct);

            int? prevId = null;
            int? nextId = null;

            if (currentExists && currentDate.HasValue && currentId.HasValue)
            {
                var curDateVal = currentDate.Value;
                var curIdVal = currentId.Value;

                if (curIdVal != firstId.Value)
                {
                    prevId = await scope
                        .Where(h => h.RevaluationDate < curDateVal || (h.RevaluationDate == curDateVal && h.Id < curIdVal))
                        .OrderByDescending(h => h.RevaluationDate).ThenByDescending(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }

                if (lastId.HasValue && curIdVal != lastId.Value)
                {
                    nextId = await scope
                        .Where(h => h.RevaluationDate > curDateVal || (h.RevaluationDate == curDateVal && h.Id > curIdVal))
                        .OrderBy(h => h.RevaluationDate).ThenBy(h => h.Id)
                        .Select(h => (int?)h.Id)
                        .FirstOrDefaultAsync(ct);
                }
            }
            else
            {
                prevId = lastId;
            }

            return new TransactionNavigationStateDto
            {
                Authorized = true,
                CurrentDocumentExists = currentExists,
                HasAnyDocuments = true,
                CurrentId = currentExists ? currentId : null,
                CurrentNumber = currentNumber,
                CurrentDate = currentDate?.ToString("yyyy-MM-dd"),
                TransactionTypeName = typeName,
                BranchName = branchName,
                FiscalYearName = fyName,
                FirstId = firstId,
                PreviousId = prevId,
                NextId = nextId,
                LastId = lastId,
                FirstUrl = BuildUrl("CurrencyRevaluations", "Details", firstId),
                PreviousUrl = BuildUrl("CurrencyRevaluations", "Details", prevId),
                NextUrl = BuildUrl("CurrencyRevaluations", "Details", nextId),
                LastUrl = BuildUrl("CurrencyRevaluations", "Details", lastId)
            };
        }

        private async Task<TransactionSearchResultDto> SearchRevaluationAsync(
            string term,
            int? fiscalYearId,
            CancellationToken ct)
        {
            if (!_currentUser.HasPermission("Accounting.CurrencyRevaluation.View"))
            {
                return UnauthorizedSearchResult();
            }

            int activeCompanyId = _currentUser.CompanyId;
            int activeBranchId = _currentUser.BranchId;
            int activeFyId = ResolveFiscalYearId(fiscalYearId);

            var scope = _context.RevaluationHeaders.AsNoTracking();
            if (activeCompanyId > 0)
                scope = scope.Where(h => h.CompanyId == activeCompanyId);
            if (activeBranchId > 0)
                scope = scope.Where(h => h.BranchId == null || h.BranchId == activeBranchId);
            if (activeFyId > 0)
                scope = scope.Where(h => h.FiscalYearId == activeFyId);

            var match = await scope
                .Where(h => h.RevaluationNumber == term)
                .Select(h => new { h.Id, h.RevaluationNumber })
                .FirstOrDefaultAsync(ct);

            if (match == null && long.TryParse(term, out long seqNum))
            {
                string padded5 = "-" + seqNum.ToString("D5");
                string plainDash = "-" + seqNum.ToString();
                match = await scope
                    .Where(h => h.RevaluationNumber.EndsWith(padded5) || h.RevaluationNumber.EndsWith(plainDash))
                    .OrderByDescending(h => h.RevaluationDate).ThenByDescending(h => h.Id)
                    .Select(h => new { h.Id, h.RevaluationNumber })
                    .FirstOrDefaultAsync(ct);
            }

            if (match == null)
                return NotFoundResult(term);

            return new TransactionSearchResultDto
            {
                Found = true,
                DocumentId = match.Id,
                DocumentNumber = match.RevaluationNumber,
                TargetUrl = BuildUrl("CurrencyRevaluations", "Details", match.Id)
            };
        }

        // ─── Helpers ───────────────────────────────────────────────────────────
        private int ResolveFiscalYearId(int? requestedFyId)
        {
            if (requestedFyId.HasValue && requestedFyId.Value > 0)
                return requestedFyId.Value;
            return _currentUser.FiscalYearId > 0 ? _currentUser.FiscalYearId : 0;
        }

        private bool CanAccessRecordBranch(int recordBranchId)
        {
            if (_currentUser.BranchId > 0 && recordBranchId != _currentUser.BranchId)
                return false;
            return _currentUser.CanAccessBranch(recordBranchId);
        }

        private static string NormalizeMode(string? mode) =>
            string.Equals(mode, "Edit", StringComparison.OrdinalIgnoreCase) ? "Edit" : "Details";

        private static string? BuildUrl(string controller, string action, int? id) =>
            id.HasValue && id.Value > 0 ? $"/{controller}/{action}/{id.Value}" : null;

        private static string? PickLocalized(string? ar, string? en, string? fallback = null)
        {
            if (IsArabic)
                return !string.IsNullOrWhiteSpace(ar) ? ar : (!string.IsNullOrWhiteSpace(en) ? en : fallback);
            return !string.IsNullOrWhiteSpace(en) ? en : (!string.IsNullOrWhiteSpace(ar) ? ar : fallback);
        }

        private static TransactionSearchResultDto NotFoundResult(string? term = null) => new()
        {
            Found = false,
            ErrorMessage = IsArabic
                ? (string.IsNullOrWhiteSpace(term) ? "المستند غير موجود ضمن النطاق المصرح به." : $"لم يتم العثور على مستند بالرقم ({term}) ضمن الفرع والسنة المالية ونوع الحركة الحالية.")
                : (string.IsNullOrWhiteSpace(term) ? "Document not found within your authorized scope." : $"No document found with number ({term}) in the current branch, fiscal year, and transaction type.")
        };

        private static TransactionSearchResultDto UnauthorizedSearchResult() => new()
        {
            Found = false,
            ErrorMessage = IsArabic ? "ليس لديك صلاحية عرض هذا النوع من الحركات." : "You do not have permission to view this transaction type."
        };
    }
}
