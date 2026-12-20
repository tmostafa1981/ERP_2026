using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;
using ERP.Application.Interfaces;
using ERP.Web.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace ERP.Web.Controllers
{
    [Authorize]
    public class PrintTemplatesController : Controller
    {
        private readonly IPrintTemplateService _service;
        private readonly IPrintTemplateRenderService? _renderService;
        private readonly IWebHostEnvironment _env;

        // Strictly raster formats only — SVG is explicitly rejected to prevent Stored XSS
        private static readonly HashSet<string> AllowedLogoExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".webp"
        };

        private static readonly HashSet<string> AllowedLogoMimeTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "image/png", "image/jpeg", "image/webp"
        };

        private const long MaxLogoBytes = 2 * 1024 * 1024; // 2 MB
        private const int MinLogoDimensionPx = 16;
        private const int MaxLogoDimensionPx = 2048;

        public PrintTemplatesController(IPrintTemplateService service, IWebHostEnvironment env)
            : this(service, null, env)
        {
        }

        [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
        public PrintTemplatesController(
            IPrintTemplateService service,
            IPrintTemplateRenderService? renderService,
            IWebHostEnvironment env)
        {
            _service = service;
            _renderService = renderService;
            _env = env;
        }

        [HttpGet]
        [HasPermission("SystemSettings.PrintTemplates.View")]
        public async Task<IActionResult> Index(
            string? reportKey = null,
            int? transactionTypeId = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var items = await _service.GetAllAsync(reportKey, transactionTypeId, printProfileId, ct);
            ViewBag.Catalog = _service.GetReportCatalog();
            ViewBag.TransactionTypes = await _service.GetTransactionTypesAsync(ct);
            ViewBag.PrintProfiles = await _service.GetAuthorizedProfilesAsync(ct);
            ViewBag.SelectedReportKey = reportKey;
            ViewBag.SelectedTransactionTypeId = transactionTypeId;
            ViewBag.SelectedPrintProfileId = printProfileId;
            return View(items);
        }

        [HttpGet]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> Designer(
            int? id = null,
            string? reportKey = null,
            int? transactionTypeId = null,
            string? documentSubType = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var catalog = _service.GetReportCatalog(transactionTypeId);
            var txTypes = await _service.GetTransactionTypesAsync(ct);
            var profiles = await _service.GetAuthorizedProfilesAsync(ct);

            PrintTemplateDetailDto model;
            if (id.HasValue && id.Value > 0)
            {
                model = await _service.GetByIdAsync(id.Value, ct) ?? new PrintTemplateDetailDto
                {
                    ReportKey = string.IsNullOrWhiteSpace(reportKey) ? "GLOBAL_DEFAULT" : reportKey.Trim(),
                    TransactionTypeId = transactionTypeId,
                    DocumentSubType = documentSubType,
                    PrintProfileId = printProfileId,
                    NameAr = "قالب طباعة جديد"
                };
            }
            else
            {
                var targetKey = string.IsNullOrWhiteSpace(reportKey) ? "GLOBAL_DEFAULT" : reportKey.Trim();
                var resolved = await _service.ResolveForReportAsync(targetKey, null, null, transactionTypeId, null, documentSubType, null, printProfileId, ct);
                var def = catalog.FirstOrDefault(r => r.ReportKey.Equals(targetKey, StringComparison.OrdinalIgnoreCase));
                var txDef = transactionTypeId.HasValue ? txTypes.FirstOrDefault(t => t.Id == transactionTypeId.Value) : null;
                model = new PrintTemplateDetailDto
                {
                    ReportKey = targetKey,
                    DocumentType = txDef?.DocumentType ?? def?.DocumentType,
                    TransactionTypeId = transactionTypeId,
                    DocumentSubType = documentSubType,
                    ReportType = def?.ReportType,
                    PrintProfileId = printProfileId,
                    NameAr = txDef != null ? $"قالب {txDef.NameAr}" : (def != null ? $"قالب {def.NameAr}" : "قالب طباعة جديد"),
                    IsDefault = resolved.AvailableTemplates.Count == 0,
                    IsActive = true,
                    Config = resolved.EffectiveConfig
                };
                if (model.Config.Columns == null || model.Config.Columns.Count == 0)
                {
                    var scopeCols = await _service.GetColumnsForScopeAsync(
                        targetKey, model.DocumentType, transactionTypeId, documentSubType, model.ReportType, printProfileId, ct);
                    if (scopeCols.Count > 0) model.Config.Columns = scopeCols;
                }
            }

            var previewContext = await _service.ResolveForReportAsync(
                model.ReportKey, null, null, model.TransactionTypeId, model.DocumentType, model.DocumentSubType, model.ReportType, model.PrintProfileId, ct);
            ViewBag.Catalog = catalog;
            ViewBag.TransactionTypes = txTypes;
            ViewBag.PrintProfiles = profiles;
            ViewBag.PreviewContext = previewContext;
            return View(model);
        }

        [HttpGet]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> ColumnsForScope(
            string reportKey,
            string? documentType = null,
            int? transactionTypeId = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var cols = await _service.GetColumnsForScopeAsync(
                reportKey, documentType, transactionTypeId, documentSubType, reportType, printProfileId, ct);
            return Json(new { success = true, columns = cols });
        }

        /// <summary>
        /// Called by the unified client Print Engine on ANY report/document page to load
        /// the active template and list of available templates for that report/transaction/profile.
        /// Validates document/branch authorization and filters restricted financial fields server-side.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Resolve(
            string reportKey,
            int? templateId = null,
            int? documentId = null,
            int? transactionTypeId = null,
            string? documentType = null,
            string? documentSubType = null,
            string? reportType = null,
            int? printProfileId = null,
            CancellationToken ct = default)
        {
            var data = await _service.ResolveForReportAsync(
                reportKey, templateId, documentId, transactionTypeId, documentType, documentSubType, reportType, printProfileId, ct);
            if (!data.IsAuthorized)
            {
                return StatusCode(data.HttpStatusCode, new
                {
                    success = false,
                    message = data.ErrorMessage ?? "غير مصرح بالوصول إلى هذا المستند."
                });
            }
            return Json(new { success = true, data });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LogPrint(
            string reportKey,
            int? templateId = null,
            int? documentId = null,
            bool isReprint = false,
            CancellationToken ct = default)
        {
            if (documentId.HasValue && documentId.Value > 0)
            {
                var authCheck = await _service.ResolveForReportAsync(reportKey, templateId, documentId, ct: ct);
                if (!authCheck.IsAuthorized)
                {
                    return StatusCode(authCheck.HttpStatusCode, new
                    {
                        success = false,
                        message = authCheck.ErrorMessage ?? "غير مصرح."
                    });
                }
            }

            await _service.LogPrintAsync(reportKey, templateId, documentId, isReprint, ct);
            return Json(new { success = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenderCustom([FromBody] RenderPrintRequestDto request, CancellationToken ct = default)
        {
            if (_renderService == null || request == null)
                return BadRequest(new { success = false, message = "بيانات الطباعة غير مكتملة." });

            var result = await _renderService.RenderAsync(request, ct);
            if (!result.Success)
            {
                return StatusCode(result.HttpStatusCode, new
                {
                    success = false,
                    message = result.ErrorMessage ?? "غير مصرح بالوصول إلى هذا المستند."
                });
            }

            return Json(new { success = true, data = result });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public IActionResult ConvertToCustomHtml([FromBody] ConvertVisualToHtmlRequestDto request)
        {
            if (_renderService == null || request?.Config == null)
                return BadRequest(new { success = false, message = "بيانات القالب غير مكتملة." });

            var (html, css) = _renderService.ConvertVisualToCustomHtml(request.Config, request.ReportKey ?? "GLOBAL_DEFAULT");
            return Json(new { success = true, html, css });
        }

        [HttpGet]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> FieldDictionary(
            string reportKey,
            int? transactionTypeId = null,
            CancellationToken ct = default)
        {
            if (_renderService == null)
                return Json(new { success = true, groups = Array.Empty<PrintFieldDictionaryGroupDto>() });

            var groups = await _renderService.GetFieldDictionaryAsync(reportKey, transactionTypeId, ct);
            return Json(new { success = true, groups });
        }

        [HttpGet]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public IActionResult StarterTemplates()
        {
            var starters = _renderService?.GetStarterTemplates() ?? Array.Empty<CustomTemplateStarterDto>();
            return Json(new { success = true, starters });
        }

        [HttpGet]
        public IActionResult WorkstationPrinters()
        {
            return View();
        }

        [HttpGet]
        public IActionResult DownloadPrintAgent()
        {
            var zipPath = Path.Combine(_env.WebRootPath, "downloads", "ERP.PrintAgent.zip");
            if (!System.IO.File.Exists(zipPath))
            {
                return NotFound("ملف وكيل الطباعة المباشرة غير متاح حالياً على الخادم.");
            }

            var origins = BuildCurrentRequestOrigins();
            if (origins.Count == 0)
            {
                return PhysicalFile(zipPath, "application/zip", "ERP.PrintAgent.zip");
            }

            var zipBytes = System.IO.File.ReadAllBytes(zipPath);
            using var ms = new MemoryStream();
            ms.Write(zipBytes, 0, zipBytes.Length);
            ms.Position = 0;

            using (var archive = new ZipArchive(ms, ZipArchiveMode.Update, leaveOpen: true))
            {
                var existing = archive.GetEntry("default-origins.json");
                existing?.Delete();

                var entry = archive.CreateEntry("default-origins.json", CompressionLevel.Optimal);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(JsonSerializer.Serialize(origins));
            }

            return File(ms.ToArray(), "application/zip", "ERP.PrintAgent.zip");
        }

        private List<string> BuildCurrentRequestOrigins()
        {
            var origins = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void TryAddOrigin(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw)) return;
                if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)) return;
                if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return;
                var authority = uri.GetLeftPart(UriPartial.Authority);
                if (seen.Add(authority))
                    origins.Add(authority);
            }

            if (Request?.Host.HasValue == true)
            {
                TryAddOrigin($"{Request.Scheme}://{Request.Host}");
                if (string.Equals(Request.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(Request.Host.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(Request.Host.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase))
                {
                    TryAddOrigin($"{Uri.UriSchemeHttps}://{Request.Host}");
                }
            }

            return origins;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> Save([FromBody] SavePrintTemplateRequestDto request, CancellationToken ct = default)
        {
            var res = await _service.SaveAsync(request, ct);
            return Json(new
            {
                success = res.Success,
                message = res.Message,
                id = res.Id,
                rowVersionBase64 = res.RowVersionBase64
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> SetDefault(int id, CancellationToken ct = default)
        {
            var res = await _service.SetDefaultAsync(id, ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Approve")]
        public async Task<IActionResult> Approve(int id, string? rowVersionBase64 = null, CancellationToken ct = default)
        {
            var res = await _service.ApproveAsync(id, rowVersionBase64, ct);
            return Json(new { success = res.Success, message = res.Message, rowVersionBase64 = res.RowVersionBase64 });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> Clone(int id, string? newNameAr = null, CancellationToken ct = default)
        {
            var res = await _service.CloneAsync(id, newNameAr, ct);
            return Json(new { success = res.Success, message = res.Message, newId = res.NewId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Delete")]
        public async Task<IActionResult> Delete(int id, CancellationToken ct = default)
        {
            var res = await _service.DeleteAsync(id, ct);
            return Json(new { success = res.Success, message = res.Message });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [HasPermission("SystemSettings.PrintTemplates.Edit")]
        public async Task<IActionResult> UploadLogo(IFormFile file, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
                return Json(new { success = false, message = "يرجى اختيار ملف صورة صالح." });

            if (file.Length > MaxLogoBytes)
                return Json(new { success = false, message = "حجم الصورة يتجاوز الحد المسموح (2 ميجابايت)." });

            // 1. Validate extension (SVG explicitly rejected)
            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            if (string.IsNullOrEmpty(ext) || !AllowedLogoExtensions.Contains(ext))
                return Json(new { success = false, message = "صيغة الملف غير مدعومة. الصيغ المسموحة فقط: PNG, JPG, JPEG, WEBP (يُمنع رفع SVG)." });

            // 2. Validate client MIME type (secondary check; never trusted alone)
            if (!string.IsNullOrWhiteSpace(file.ContentType) && !AllowedLogoMimeTypes.Contains(file.ContentType.Trim()))
                return Json(new { success = false, message = "نوع ملف الصورة (MIME) غير مدعوم." });

            // 3. Read file into memory to inspect Magic Bytes & actual image dimensions
            byte[] bytes;
            using (var ms = new MemoryStream((int)file.Length))
            {
                await file.CopyToAsync(ms, ct);
                bytes = ms.ToArray();
            }

            if (!TryValidateRasterImage(bytes, out var verifiedExt, out int width, out int height, out var validationError))
            {
                return Json(new { success = false, message = validationError ?? "توقيع ملف الصورة غير صالح أو الملف تالف." });
            }

            if (width < MinLogoDimensionPx || height < MinLogoDimensionPx || width > MaxLogoDimensionPx || height > MaxLogoDimensionPx)
            {
                return Json(new
                {
                    success = false,
                    message = $"أبعاد الصورة ({width}×{height}) خارج النطاق المسموح ({MinLogoDimensionPx} إلى {MaxLogoDimensionPx} بكسل)."
                });
            }

            // 4. Generate server-side random filename using verified extension only & guard against path traversal
            var uploadsDir = Path.GetFullPath(Path.Combine(_env.WebRootPath, "uploads", "print-logos"));
            Directory.CreateDirectory(uploadsDir);

            var fileName = $"logo_{Guid.NewGuid():N}{verifiedExt}";
            var fullPath = Path.GetFullPath(Path.Combine(uploadsDir, fileName));
            if (!fullPath.StartsWith(uploadsDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return Json(new { success = false, message = "مسار الحفظ غير صالح." });
            }

            await System.IO.File.WriteAllBytesAsync(fullPath, bytes, ct);

            return Json(new
            {
                success = true,
                message = "تم رفع الشعار بنجاح.",
                url = $"/uploads/print-logos/{fileName}"
            });
        }

        /// <summary>
        /// Validates actual image Magic Bytes and extracts image dimensions for PNG, JPEG, and WebP.
        /// Rejects SVG, HTML, scripts, and disguised non-image payloads.
        /// </summary>
        public static bool TryValidateRasterImage(
            byte[] data,
            out string canonicalExtension,
            out int width,
            out int height,
            out string? error)
        {
            canonicalExtension = string.Empty;
            width = 0;
            height = 0;
            error = null;

            if (data == null || data.Length < 12)
            {
                error = "ملف الصورة غير مكتمل أو تالف.";
                return false;
            }

            // PNG: 89 50 4E 47 0D 0A 1A 0A + IHDR chunk at bytes 12..24
            if (data.Length >= 24
                && data[0] == 0x89 && data[1] == 0x50 && data[2] == 0x4E && data[3] == 0x47
                && data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A
                && data[12] == (byte)'I' && data[13] == (byte)'H' && data[14] == (byte)'D' && data[15] == (byte)'R')
            {
                width = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16, 4));
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(20, 4));
                canonicalExtension = ".png";
                return width > 0 && height > 0;
            }

            // JPEG: FF D8 FF ... scan for SOF0..SOF3 markers (C0..C3)
            if (data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            {
                int pos = 2;
                while (pos + 9 < data.Length)
                {
                    if (data[pos] != 0xFF) break;
                    while (pos < data.Length && data[pos] == 0xFF) pos++;
                    if (pos >= data.Length) break;

                    byte marker = data[pos++];
                    if (marker == 0xD9 || marker == 0xDA) break; // EOI or SOS

                    if (pos + 2 > data.Length) break;
                    int segLen = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos, 2));
                    if (segLen < 2 || pos + segLen > data.Length) break;

                    if (marker == 0xC0 || marker == 0xC1 || marker == 0xC2 || marker == 0xC3)
                    {
                        if (pos + 7 <= data.Length)
                        {
                            height = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 3, 2));
                            width = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 5, 2));
                            canonicalExtension = ".jpg";
                            return width > 0 && height > 0;
                        }
                        break;
                    }
                    pos += segLen;
                }
                error = "ملف JPEG غير صالح أو تعذر قراءة أبعاده.";
                return false;
            }

            // WebP: "RIFF" [4-byte size] "WEBP" + VP8 / VP8L / VP8X
            if (data.Length >= 30
                && data[0] == (byte)'R' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'F'
                && data[8] == (byte)'W' && data[9] == (byte)'E' && data[10] == (byte)'B' && data[11] == (byte)'P')
            {
                // VP8X (extended)
                if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'X')
                {
                    width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
                    height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
                    canonicalExtension = ".webp";
                    return width > 0 && height > 0;
                }
                // VP8L (lossless)
                if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)'L' && data[20] == 0x2F)
                {
                    uint bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(21, 4));
                    width = (int)(bits & 0x3FFF) + 1;
                    height = (int)((bits >> 14) & 0x3FFF) + 1;
                    canonicalExtension = ".webp";
                    return width > 0 && height > 0;
                }
                // VP8 (lossy)
                if (data[12] == (byte)'V' && data[13] == (byte)'P' && data[14] == (byte)'8' && data[15] == (byte)' '
                    && data[23] == 0x9D && data[24] == 0x01 && data[25] == 0x2A)
                {
                    width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(26, 2)) & 0x3FFF;
                    height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28, 2)) & 0x3FFF;
                    canonicalExtension = ".webp";
                    return width > 0 && height > 0;
                }
                error = "ملف WebP غير صالح أو تعذر قراءة أبعاده.";
                return false;
            }

            error = "توقيع الملف لا يطابق صورة PNG أو JPG أو WebP صالحة.";
            return false;
        }
    }
}
