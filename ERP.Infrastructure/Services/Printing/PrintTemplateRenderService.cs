using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;
using ERP.Application.Helpers;
using ERP.Application.Interfaces;

namespace ERP.Infrastructure.Services.Printing
{
    /// <summary>
    /// Orchestrates server-side evaluation of Calculated Columns, Aggregates, Tafqeet, QR Codes,
    /// and Custom HTML/Liquid templates while strictly enforcing ERP 2026 security boundaries.
    /// </summary>
    public class PrintTemplateRenderService : IPrintTemplateRenderService
    {
        private readonly IPrintTemplateService _printTemplateService;
        private readonly ICurrentUserContext _currentUser;

        private static readonly Regex HtmlTagRegex = new("<[^>]+>", RegexOptions.Compiled);

        public PrintTemplateRenderService(
            IPrintTemplateService printTemplateService,
            ICurrentUserContext currentUser)
        {
            _printTemplateService = printTemplateService;
            _currentUser = currentUser;
        }

        public async Task<RenderPrintResponseDto> RenderAsync(RenderPrintRequestDto request, CancellationToken ct = default)
        {
            // 1. Server-side authorization, scope isolation, and ViewPrice/ViewCost enforcement
            var resolved = await _printTemplateService.ResolveForReportAsync(
                request.ReportKey,
                request.TemplateId,
                request.DocumentId,
                request.TransactionTypeId,
                request.DocumentType,
                request.DocumentSubType,
                request.ReportType,
                request.PrintProfileId,
                ct);

            if (!resolved.IsAuthorized)
            {
                return new RenderPrintResponseDto
                {
                    Success = false,
                    HttpStatusCode = resolved.HttpStatusCode,
                    ErrorMessage = resolved.ErrorMessage ?? "غير مصرح بالوصول إلى هذا المستند."
                };
            }

            var warnings = new List<string>();

            // DraftConfig is strictly permitted only for users holding Design/Edit permission (live Designer preview)
            bool canDesign = _currentUser.HasPermission("SystemSettings.PrintTemplates.Edit");
            PrintTemplateConfigDto cfg;
            if (request.DraftConfig != null && canDesign)
            {
                var (draftOk, draftErr, sanitizedDraft) = PrintTemplateService.ValidateAndSanitizeConfig(request.DraftConfig);
                if (!draftOk && !string.IsNullOrWhiteSpace(draftErr))
                {
                    warnings.Add(draftErr);
                }
                cfg = sanitizedDraft;
            }
            else
            {
                cfg = resolved.EffectiveConfig;
            }

            var rawData = request.Data ?? new PrintRuntimeDataDto();

            // 2. Strip restricted financial columns BEFORE any formula evaluation or Liquid binding
            if (!resolved.CanViewPrice)
            {
                rawData.SummaryHtml = string.Empty;
                if (rawData.DocInfo != null)
                {
                    rawData.DocInfo.CommissionAccount = string.Empty;
                    rawData.DocInfo.CommissionAmount = string.Empty;
                }
            }
            var restrictedSet = new HashSet<string>(
                resolved.RestrictedColumnKeys ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            var cleanHeaders = new List<string>();
            var allowedSourceIndices = new List<int>();
            for (int i = 0; i < rawData.Headers.Count; i++)
            {
                string h = NormalizeHeader(rawData.Headers[i]);
                if (IsRestrictedHeader(h, restrictedSet, resolved.CanViewPrice, resolved.CanViewCost))
                    continue;
                cleanHeaders.Add(rawData.Headers[i]);
                allowedSourceIndices.Add(i);
            }

            var cleanRows = new List<List<string>>(rawData.Rows.Count);
            foreach (var row in rawData.Rows)
            {
                var r = new List<string>(allowedSourceIndices.Count);
                foreach (int idx in allowedSourceIndices)
                    r.Add(idx < row.Count ? row[idx] : string.Empty);
                cleanRows.Add(r);
            }

            string currency = string.IsNullOrWhiteSpace(rawData.DocInfo?.Currency) ? "EGP" : rawData.DocInfo!.Currency!.Trim();

            // Build column numeric lists for table aggregates in formulas (SUM([Col]), etc.)
            var tableColumnNumerics = new Dictionary<string, List<decimal>>(StringComparer.OrdinalIgnoreCase);
            for (int cIdx = 0; cIdx < cleanHeaders.Count; cIdx++)
            {
                string hKey = NormalizeHeader(cleanHeaders[cIdx]);
                var nums = new List<decimal>(cleanRows.Count);
                foreach (var row in cleanRows)
                    nums.Add(SafeFormulaEvaluator.ParseDecimal(cIdx < row.Count ? row[cIdx] : null));
                tableColumnNumerics[hKey] = nums;
            }

            // 3. Determine ordered active columns (existing + calculated), filtering out any restricted formula references
            var activeCols = BuildOrderedActiveColumns(cfg, cleanHeaders, restrictedSet, resolved.CanViewPrice, resolved.CanViewCost, warnings);

            var evaluatedHeaders = activeCols.Select(c => c.Label).ToList();
            var evaluatedRows = new List<List<string>>(cleanRows.Count);

            // Track numeric column values for aggregates + Tafqeet
            var evaluatedColumnNumerics = activeCols.Select(_ => new List<decimal>(cleanRows.Count)).ToList();

            // Map from clean header -> index
            var sourceHeaderIndexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cleanHeaders.Count; i++)
            {
                sourceHeaderIndexMap.TryAdd(NormalizeHeader(cleanHeaders[i]), i);
            }

            // Also track column definitions matched by label
            for (int rIdx = 0; rIdx < cleanRows.Count; rIdx++)
            {
                var srcRow = cleanRows[rIdx];
                var rowMap = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < cleanHeaders.Count; i++)
                {
                    rowMap[NormalizeHeader(cleanHeaders[i])] = i < srcRow.Count ? srcRow[i] : string.Empty;
                }

                // Inject helpful document fields into rowMap for formulas
                if (rawData.DocInfo != null)
                {
                    rowMap.TryAdd("رقم المستند", rawData.DocInfo.DocNumber);
                    rowMap.TryAdd("docNumber", rawData.DocInfo.DocNumber);
                    rowMap.TryAdd("العملة", rawData.DocInfo.Currency);
                    rowMap.TryAdd("currency", rawData.DocInfo.Currency);
                }

                var outRow = new List<string>(activeCols.Count);
                for (int cPos = 0; cPos < activeCols.Count; cPos++)
                {
                    var col = activeCols[cPos];
                    string cellText;
                    int colDecimals = col.DecimalPlaces ?? cfg.DecimalPlaces ?? 2;

                    if (col.IsCalculated && !string.IsNullOrWhiteSpace(col.Formula))
                    {
                        try
                        {
                            var fv = SafeFormulaEvaluator.Evaluate(col.Formula!, rowMap, tableColumnNumerics, currency);
                            cellText = SafeFormulaEvaluator.FormatValue(fv, col.Format, currency, colDecimals);
                            // Allow later calculated columns to reference earlier calculated columns!
                            rowMap[NormalizeHeader(col.Label)] = cellText;
                            rowMap[NormalizeHeader(col.Key)] = cellText;
                            evaluatedColumnNumerics[cPos].Add(fv.Kind == FormulaValueKind.Number
                                ? fv.Number
                                : SafeFormulaEvaluator.ParseDecimal(cellText));
                        }
                        catch (Exception ex)
                        {
                            warnings.Add($"خطأ في معادلة العمود '{col.Label}': {ex.Message}");
                            cellText = "—";
                            evaluatedColumnNumerics[cPos].Add(0m);
                        }
                    }
                    else
                    {
                        cellText = (col.SourceIndex >= 0 && col.SourceIndex < srcRow.Count)
                            ? srcRow[col.SourceIndex]
                            : string.Empty;

                        if (!string.IsNullOrWhiteSpace(col.Format) && !col.Format.Equals("text", StringComparison.OrdinalIgnoreCase)
                            && SafeFormulaEvaluator.TryParseDecimal(cellText, out var parsedNum))
                        {
                            cellText = SafeFormulaEvaluator.FormatValue(FormulaValue.FromNumber(parsedNum), col.Format, currency, colDecimals);
                            evaluatedColumnNumerics[cPos].Add(parsedNum);
                        }
                        else
                        {
                            evaluatedColumnNumerics[cPos].Add(SafeFormulaEvaluator.ParseDecimal(cellText));
                            if ((col.DecimalPlaces.HasValue || (cfg.DecimalPlaces.HasValue && !IsNonMonetaryIdentifierHeader(col.Label, col.Key)))
                                && SafeFormulaEvaluator.TryFormatPureNumericCell(cellText, colDecimals, out var formattedNum))
                            {
                                cellText = formattedNum;
                            }
                        }
                    }

                    outRow.Add(cellText);
                }

                evaluatedRows.Add(outRow);
            }

            // 4. Footer Aggregate Row
            var evaluatedFooterCells = new List<string>();
            bool hasAnyAggregate = cfg.ShowTableFooterTotals
                && activeCols.Any(c => !string.IsNullOrWhiteSpace(c.Aggregate) && !c.Aggregate.Equals("none", StringComparison.OrdinalIgnoreCase));
            if (hasAnyAggregate)
            {
                for (int cPos = 0; cPos < activeCols.Count; cPos++)
                {
                    var agg = (activeCols[cPos].Aggregate ?? "none").Trim().ToLowerInvariant();
                    var nums = evaluatedColumnNumerics[cPos];
                    string aggFmt = $"N{activeCols[cPos].DecimalPlaces ?? cfg.DecimalPlaces ?? 2}";
                    string cell = agg switch
                    {
                        "sum" => nums.Sum().ToString(aggFmt, CultureInfo.InvariantCulture),
                        "avg" => (nums.Count > 0 ? nums.Average() : 0m).ToString(aggFmt, CultureInfo.InvariantCulture),
                        "min" => (nums.Count > 0 ? nums.Min() : 0m).ToString(aggFmt, CultureInfo.InvariantCulture),
                        "max" => (nums.Count > 0 ? nums.Max() : 0m).ToString(aggFmt, CultureInfo.InvariantCulture),
                        "count" => nums.Count.ToString(CultureInfo.InvariantCulture),
                        _ => cPos == 0 ? "الإجمالي:" : string.Empty
                    };
                    evaluatedFooterCells.Add(cell);
                }
            }

            // 5. Automatic Tafqeet calculation
            string? tafqeetText = null;
            if (cfg.ShowTafqeet && evaluatedHeaders.Count > 0 && evaluatedRows.Count > 0)
            {
                int targetColIdx = ResolveTafqeetColumnIndex(cfg.TafqeetColumnKey, activeCols);
                if (targetColIdx >= 0 && targetColIdx < evaluatedColumnNumerics.Count)
                {
                    decimal totalAmount = evaluatedColumnNumerics[targetColIdx].Sum();
                    bool isAr = !string.Equals(cfg.TafqeetLanguage, "en", StringComparison.OrdinalIgnoreCase);
                    tafqeetText = CurrencyTafqeetHelper.ConvertToWords(totalAmount, currency, isAr);
                }
            }

            // 6. Build Safe Liquid Model Dictionary (shared by QR expression + Custom HTML mode)
            var liquidModel = BuildSafeLiquidModel(
                cfg, resolved, rawData, evaluatedHeaders, evaluatedRows, evaluatedColumnNumerics,
                evaluatedFooterCells, tafqeetText, currency);

            // 7. QR Code PNG Data URI
            string? qrDataUri = null;
            if (cfg.ShowQrCode)
            {
                string expr = string.IsNullOrWhiteSpace(cfg.QrCodeExpression)
                    ? "{{doc.docNumber}} | {{doc.docDate}} | {{company.name}}"
                    : cfg.QrCodeExpression!;
                var (qrPayload, _) = SafeLiquidTemplateEngine.Render(expr, liquidModel, currency);
                qrPayload = HtmlTagRegex.Replace(qrPayload, " ").Trim();
                if (!string.IsNullOrWhiteSpace(qrPayload))
                {
                    qrDataUri = PrintBarcodeQrHelper.GenerateQrCodeDataUri(qrPayload, 4);
                }
            }

            // 8. Custom HTML / Liquid mode rendering
            string templateMode = string.Equals(cfg.TemplateMode, "custom_html", StringComparison.OrdinalIgnoreCase)
                ? "custom_html"
                : "visual";

            string? renderedHtml = null;
            string? scopedCss = null;
            if (templateMode == "custom_html")
            {
                liquidModel["qrDataUri"] = qrDataUri ?? string.Empty;
                var (rawCheckOk, rawErr) = PrintHtmlSanitizer.ValidateRawCustomHtml(cfg.CustomHtml);
                if (!rawCheckOk)
                {
                    warnings.Add(rawErr ?? "كود HTML غير مسموح به.");
                    renderedHtml = string.Empty;
                }
                else
                {
                    var (liquidOut, renderWarnings) = SafeLiquidTemplateEngine.Render(
                        cfg.CustomHtml, liquidModel, currency, cfg.DecimalPlaces ?? 2);
                    warnings.AddRange(renderWarnings);
                    renderedHtml = PrintHtmlSanitizer.SanitizeRenderedHtml(liquidOut);
                }

                scopedCss = PrintHtmlSanitizer.ScopeCustomCss(cfg.CustomCss, ".erp-custom-print-root");
            }

            return new RenderPrintResponseDto
            {
                Success = true,
                HttpStatusCode = 200,
                TemplateMode = templateMode,
                RenderedHtml = renderedHtml,
                ScopedCss = scopedCss,
                EvaluatedHeaders = evaluatedHeaders,
                EvaluatedRows = evaluatedRows,
                EvaluatedFooterCells = evaluatedFooterCells,
                TafqeetText = tafqeetText,
                QrCodeDataUri = qrDataUri,
                Warnings = warnings.Distinct().ToList()
            };
        }

        public (string Html, string Css) ConvertVisualToCustomHtml(PrintTemplateConfigDto config, string reportKey)
        {
            var cfg = config ?? PrintTemplateConfigDto.CreateDefault();
            string primary = string.IsNullOrWhiteSpace(cfg.PrimaryColor) ? "#0d6efd" : cfg.PrimaryColor;
            string accent = string.IsNullOrWhiteSpace(cfg.AccentColor) ? "#1e293b" : cfg.AccentColor;
            string headerBg = string.IsNullOrWhiteSpace(cfg.HeaderBgColor) ? "#f1f5f9" : cfg.HeaderBgColor;

            var sbHtml = new StringBuilder();
            sbHtml.AppendLine("<!-- قالب حر تم توليده من المصمم المرئي — يمكنك تعديله بحرية تامة -->");
            sbHtml.AppendLine("<div class=\"tpl-sheet\" dir=\"rtl\">");

            // Header
            if (cfg.ShowHeader && !cfg.LetterheadMode)
            {
                sbHtml.AppendLine("  <header class=\"tpl-header\">");
                sbHtml.AppendLine("    <div class=\"tpl-brand\">");
                sbHtml.AppendLine("      {% if config.showLogo and company.logoUrl != '' %}");
                sbHtml.AppendLine($"        <img src=\"{{{{company.logoUrl}}}}\" alt=\"Logo\" style=\"height:{Math.Clamp(cfg.LogoHeightPx, 28, 120)}px;max-width:170px;object-fit:contain;\" />");
                sbHtml.AppendLine("      {% endif %}");
                sbHtml.AppendLine("      <div>");
                if (cfg.ShowCompanyName)
                    sbHtml.AppendLine("        <div class=\"tpl-company-name\">{{company.name}}</div>");
                if (!string.IsNullOrWhiteSpace(cfg.CustomHeaderSubtitle))
                    sbHtml.AppendLine($"        <div class=\"tpl-subtitle\">{System.Net.WebUtility.HtmlEncode(cfg.CustomHeaderSubtitle)}</div>");
                sbHtml.AppendLine("        <div class=\"tpl-company-meta\">");
                if (cfg.ShowBranchName) sbHtml.Append("{{branch.name}} ");
                if (cfg.ShowCompanyAddress) sbHtml.Append("{% if company.address != '' %} | {{company.address}}{% endif %} ");
                if (cfg.ShowPhone) sbHtml.Append("{% if company.phone != '' %} | هاتف: {{company.phone}}{% endif %} ");
                if (cfg.ShowTaxNumber) sbHtml.Append("{% if company.taxNumber != '' %} | ر.ض: {{company.taxNumber}}{% endif %}");
                sbHtml.AppendLine("        </div>");
                sbHtml.AppendLine("      </div>");
                sbHtml.AppendLine("    </div>");
                sbHtml.AppendLine("    <div class=\"tpl-doc-badge\">");
                sbHtml.AppendLine("      <div class=\"tpl-title\">{{doc.title}}</div>");
                if (cfg.ShowHeaderDocumentNumber) sbHtml.AppendLine("      {% if doc.docNumber != '' %}<div><strong>رقم المستند:</strong> {{doc.docNumber}}</div>{% endif %}");
                if (cfg.ShowHeaderDocumentDate) sbHtml.AppendLine("      {% if doc.docDate != '' %}<div><strong>التاريخ:</strong> {{doc.docDate}}</div>{% endif %}");
                if (cfg.ShowHeaderTransactionType) sbHtml.AppendLine("      {% if doc.transactionType != '' %}<div><strong>نوع الحركة:</strong> {{doc.transactionType}}</div>{% endif %}");
                if (cfg.ShowHeaderPaymentType) sbHtml.AppendLine("      {% if doc.paymentType != '' %}<div><strong>الدفع:</strong> {{doc.paymentType}}</div>{% endif %}");
                if (cfg.ShowHeaderCurrency) sbHtml.AppendLine("      {% if doc.currency != '' %}<div><strong>العملة:</strong> {{doc.currency}}</div>{% endif %}");
                if (cfg.ShowHeaderReferenceNumber) sbHtml.AppendLine("      {% if doc.referenceNumber != '' %}<div><strong>المرجع:</strong> {{doc.referenceNumber}}</div>{% endif %}");
                if (cfg.ShowHeaderSalesman) sbHtml.AppendLine("      {% if doc.salesman != '' %}<div><strong>المندوب:</strong> {{doc.salesman}}</div>{% endif %}");
                if (cfg.ShowHeaderDriverName) sbHtml.AppendLine("      {% if doc.driverName != '' %}<div><strong>السائق:</strong> {{doc.driverName}}</div>{% endif %}");
                if (cfg.ShowHeaderDriverPhone) sbHtml.AppendLine("      {% if doc.driverPhone != '' %}<div><strong>هاتف السائق:</strong> {{doc.driverPhone}}</div>{% endif %}");
                if (cfg.ShowHeaderVehicleName) sbHtml.AppendLine("      {% if doc.vehicleName != '' %}<div><strong>السيارة:</strong> {{doc.vehicleName}}</div>{% endif %}");
                if (cfg.ShowHeaderVehiclePlate) sbHtml.AppendLine("      {% if doc.vehiclePlateNumber != '' %}<div><strong>رقم اللوحة:</strong> {{doc.vehiclePlateNumber}}</div>{% endif %}");
                if (cfg.ShowHeaderAccountantNotes) sbHtml.AppendLine("      {% if doc.accountantNotes != '' %}<div><strong>ملاحظات المحاسب:</strong> {{doc.accountantNotes}}</div>{% endif %}");
                if (cfg.ShowHeaderCommissionAccount) sbHtml.AppendLine("      {% if doc.commissionAccount != '' %}<div><strong>حساب العمولة:</strong> {{doc.commissionAccount}}</div>{% endif %}");
                if (cfg.ShowHeaderCommissionAmount) sbHtml.AppendLine("      {% if doc.commissionAmount != '' %}<div><strong>قيمة العمولة:</strong> {{doc.commissionAmount}}</div>{% endif %}");
                if (cfg.ShowQrCode)
                {
                    sbHtml.AppendLine("      <div style=\"margin-top:6px;\">{{qrPayload | qrcode: 78}}</div>");
                }
                sbHtml.AppendLine("    </div>");
                sbHtml.AppendLine("  </header>");
            }

            // Party box
            if (cfg.ShowPartySection)
            {
                sbHtml.AppendLine("  {% if party.name != '' or party.code != '' %}");
                sbHtml.AppendLine("  <section class=\"tpl-party-box\">");
                sbHtml.AppendLine("    <div class=\"tpl-box-title\">{{party.sectionTitle | default: 'بيانات الطرف التجاري'}}</div>");
                sbHtml.AppendLine("    <div class=\"tpl-party-grid\">");
                sbHtml.AppendLine("      {% if party.name != '' %}<div><span>الاسم:</span> <strong>{{party.name}}</strong></div>{% endif %}");
                sbHtml.AppendLine("      {% if party.code != '' %}<div><span>الكود:</span> <strong>{{party.code}}</strong></div>{% endif %}");
                sbHtml.AppendLine("      {% if party.phone != '' %}<div><span>الهاتف:</span> <strong>{{party.phone}}</strong></div>{% endif %}");
                sbHtml.AppendLine("      {% if party.taxNumber != '' %}<div><span>الرقم الضريبي:</span> <strong>{{party.taxNumber}}</strong></div>{% endif %}");
                sbHtml.AppendLine("      {% if party.address != '' %}<div class=\"full\"><span>العنوان:</span> <strong>{{party.address}}</strong></div>{% endif %}");
                sbHtml.AppendLine("    </div>");
                sbHtml.AppendLine("  </section>");
                sbHtml.AppendLine("  {% endif %}");
            }

            // Meta filters
            if (cfg.ShowFiltersSummary)
            {
                sbHtml.AppendLine("  {% if meta.size > 0 %}");
                sbHtml.AppendLine("  <section class=\"tpl-meta-bar\">");
                sbHtml.AppendLine("    {% for m in meta %}<div><strong>{{m.label}}:</strong> {{m.value}}</div>{% endfor %}");
                sbHtml.AppendLine("  </section>");
                sbHtml.AppendLine("  {% endif %}");
            }

            // Main table
            sbHtml.AppendLine("  <table class=\"tpl-table\">");
            sbHtml.AppendLine("    <thead>");
            sbHtml.AppendLine("      <tr>");
            sbHtml.AppendLine("        {% for h in headers %}<th>{{h}}</th>{% endfor %}");
            sbHtml.AppendLine("      </tr>");
            sbHtml.AppendLine("    </thead>");
            sbHtml.AppendLine("    <tbody>");
            sbHtml.AppendLine("      {% for line in lines %}");
            sbHtml.AppendLine("      <tr>");
            sbHtml.AppendLine("        {% for cell in line.cells %}<td>{{cell}}</td>{% endfor %}");
            sbHtml.AppendLine("      </tr>");
            sbHtml.AppendLine("      {% endfor %}");
            sbHtml.AppendLine("    </tbody>");
            sbHtml.AppendLine("    {% if footerCells.size > 0 %}");
            sbHtml.AppendLine("    <tfoot>");
            sbHtml.AppendLine("      <tr>{% for fc in footerCells %}<th>{{fc}}</th>{% endfor %}</tr>");
            sbHtml.AppendLine("    </tfoot>");
            sbHtml.AppendLine("    {% endif %}");
            sbHtml.AppendLine("  </table>");

            // Summary & Tafqeet
            if (cfg.ShowSummary)
            {
                sbHtml.AppendLine("  {% if doc.summaryHtml != '' or totals.tafqeet != '' %}");
                sbHtml.AppendLine("  <section class=\"tpl-summary-wrap\">");
                sbHtml.AppendLine("    <div class=\"tpl-summary\">{{doc.summaryHtml | raw_summary}}</div>");
                sbHtml.AppendLine("    {% if totals.tafqeet != '' %}<div class=\"tpl-tafqeet\"><strong>التفقيط:</strong> {{totals.tafqeet}}</div>{% endif %}");
                sbHtml.AppendLine("  </section>");
                sbHtml.AppendLine("  {% endif %}");
            }

            // Notes
            if (cfg.ShowNotes)
            {
                sbHtml.AppendLine("  {% if doc.notes != '' or config.notesText != '' %}");
                sbHtml.AppendLine("  <section class=\"tpl-notes\">");
                sbHtml.AppendLine("    <strong>ملاحظات:</strong> {{doc.notes}} {{config.notesText}}");
                sbHtml.AppendLine("  </section>");
                sbHtml.AppendLine("  {% endif %}");
            }

            // Signatures
            if (cfg.ShowSignatures)
            {
                sbHtml.AppendLine("  {% if signatures.size > 0 %}");
                sbHtml.AppendLine("  <section class=\"tpl-signatures\">");
                sbHtml.AppendLine("    {% for s in signatures %}");
                sbHtml.AppendLine("    <div class=\"tpl-sig-box\"><div class=\"sig-t\">{{s.title}}</div><div class=\"sig-s\">{{s.subtitle}}</div></div>");
                sbHtml.AppendLine("    {% endfor %}");
                sbHtml.AppendLine("  </section>");
                sbHtml.AppendLine("  {% endif %}");
            }

            // Footer
            if (cfg.ShowFooter)
            {
                sbHtml.AppendLine("  <footer class=\"tpl-footer\">");
                sbHtml.AppendLine("    <div>{{config.footerText}}</div>");
                sbHtml.AppendLine("    <div>{% if doc.createdBy != '' %}سجّله: {{doc.createdBy}} | {% endif %}طُبع بواسطة: {{printedBy}} | {{printDate}}</div>");
                sbHtml.AppendLine("  </footer>");
            }

            sbHtml.AppendLine("</div>");

            int summaryW = Math.Clamp(cfg.SummaryWidthPercent <= 0 ? 45 : cfg.SummaryWidthPercent, 25, 100);
            string summaryAlignCss = (cfg.SummaryPlacement ?? "left").ToLowerInvariant() switch
            {
                "right" => $"width: {summaryW}%; max-width: 100%; margin-left: auto; margin-right: 0;",
                "center" => $"width: {summaryW}%; max-width: 100%; margin-left: auto; margin-right: auto;",
                "full" => "width: 100%; max-width: 100%; margin-left: 0; margin-right: 0;",
                _ => $"width: {summaryW}%; max-width: 100%; margin-right: auto; margin-left: 0;"
            };
            string css = $@".tpl-sheet {{ color: {accent}; line-height: 1.5; }}
.tpl-header {{ display: flex; justify-content: space-between; align-items: flex-start; gap: 14px; border-bottom: 2px solid {primary}; padding-bottom: 10px; margin-bottom: 12px; }}
.tpl-brand {{ display: flex; align-items: center; gap: 12px; }}
.tpl-company-name {{ font-size: 1.35em; font-weight: 800; color: {primary}; }}
.tpl-subtitle {{ font-size: 0.95em; font-weight: 600; }}
.tpl-company-meta {{ font-size: 0.82em; color: #64748b; }}
.tpl-doc-badge {{ text-align: left; font-size: 0.85em; }}
.tpl-title {{ font-size: 1.25em; font-weight: 800; color: {primary}; margin-bottom: 4px; }}
.tpl-party-box {{ border: 1px solid #cbd5e1; border-right: 3px solid {primary}; border-radius: 6px; padding: 8px 12px; margin-bottom: 10px; font-size: 0.9em; }}
.tpl-box-title {{ font-weight: 800; color: {primary}; margin-bottom: 5px; border-bottom: 1px dashed #cbd5e1; padding-bottom: 3px; }}
.tpl-party-grid {{ display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 4px 14px; }}
.tpl-party-grid .full {{ grid-column: 1 / -1; }}
.tpl-meta-bar {{ display: flex; flex-wrap: wrap; gap: 8px 16px; background: {headerBg}; border-right: 3px solid {primary}; padding: 6px 10px; border-radius: 6px; margin-bottom: 10px; font-size: 0.88em; }}
.tpl-table {{ width: 100%; border-collapse: collapse; margin-bottom: 12px; }}
.tpl-table th, .tpl-table td {{ border: 1px solid #cbd5e1; padding: 5px 7px; text-align: right; }}
.tpl-table thead th {{ background: {headerBg}; color: {accent}; font-weight: 700; }}
.tpl-table tbody tr:nth-child(even) {{ background: #f8fafc; }}
.tpl-table tfoot th {{ background: #e2e8f0; font-weight: 800; }}
.tpl-summary-wrap {{ margin-bottom: 10px; }}
.tpl-summary {{ background: {headerBg}; border: 1px solid #cbd5e1; border-radius: 6px; padding: 8px 12px; {summaryAlignCss} }}
.tpl-tafqeet {{ background: #f8fafc; border: 1px dashed {primary}; border-radius: 6px; padding: 6px 10px; margin-top: 6px; font-size: 0.92em; }}
.tpl-notes {{ border: 1px dashed #94a3b8; border-radius: 6px; padding: 8px 10px; margin-bottom: 10px; background: #f8fafc; }}
.tpl-signatures {{ display: grid; grid-template-columns: repeat(auto-fit, minmax(120px, 1fr)); gap: 10px; margin-top: 14px; }}
.tpl-sig-box {{ border: 1px dashed #94a3b8; border-radius: 6px; padding: 8px; min-height: 64px; display: flex; flex-direction: column; justify-content: space-between; text-align: center; }}
.sig-t {{ font-weight: 700; }}
.sig-s {{ font-size: 0.8em; color: #64748b; border-top: 1px dotted #94a3b8; padding-top: 3px; }}
.tpl-footer {{ border-top: 1px solid #cbd5e1; padding-top: 6px; margin-top: 12px; font-size: 0.82em; color: #475569; display: flex; justify-content: space-between; flex-wrap: wrap; gap: 8px; }}";

            return (sbHtml.ToString(), css);
        }

        public async Task<List<PrintFieldDictionaryGroupDto>> GetFieldDictionaryAsync(
            string reportKey,
            int? transactionTypeId = null,
            CancellationToken ct = default)
        {
            var cols = await _printTemplateService.GetColumnsForScopeAsync(
                reportKey, null, transactionTypeId, null, null, null, ct);

            var groups = new List<PrintFieldDictionaryGroupDto>
            {
                new()
                {
                    GroupTitle = "بيانات الشركة والفرع",
                    Items = new()
                    {
                        new() { Label = "اسم الشركة", Snippet = "{{company.name}}", Description = "اسم الشركة المخصص أو المسجل" },
                        new() { Label = "اسم الفرع", Snippet = "{{branch.name}}", Description = "اسم الفرع الحالي" },
                        new() { Label = "العنوان", Snippet = "{{company.address}}" },
                        new() { Label = "الهاتف", Snippet = "{{company.phone}}" },
                        new() { Label = "الرقم الضريبي", Snippet = "{{company.taxNumber}}" },
                        new() { Label = "الشعار (Logo)", Snippet = "<img src=\"{{company.logoUrl}}\" style=\"height:56px;\" />" }
                    }
                },
                new()
                {
                    GroupTitle = "بيانات المستند والتذييل",
                    Items = new()
                    {
                        new() { Label = "عنوان التقرير", Snippet = "{{doc.title}}" },
                        new() { Label = "رقم المستند", Snippet = "{{doc.docNumber}}" },
                        new() { Label = "تاريخ المستند", Snippet = "{{doc.docDate}}" },
                        new() { Label = "نوع الحركة", Snippet = "{{doc.transactionType}}" },
                        new() { Label = "كاش / آجل", Snippet = "{{doc.paymentType}}" },
                        new() { Label = "العملة", Snippet = "{{doc.currency}}" },
                        new() { Label = "الرقم المرجعي", Snippet = "{{doc.referenceNumber}}" },
                        new() { Label = "ملاحظات المستند", Snippet = "{{doc.notes}}" },
                        new() { Label = "سجّله", Snippet = "{{doc.createdBy}}" },
                        new() { Label = "طُبع بواسطة", Snippet = "{{printedBy}}" },
                        new() { Label = "تاريخ الطباعة", Snippet = "{{printDate}}" },
                        new() { Label = "ملخص الإجماليات", Snippet = "{{doc.summaryHtml | raw_summary}}" }
                    }
                },
                new()
                {
                    GroupTitle = "بيانات المندوب والسائق والملاحظات والعمولة",
                    Items = new()
                    {
                        new() { Label = "المندوب", Snippet = "{{doc.salesman}}" },
                        new() { Label = "السائق", Snippet = "{{doc.driverName}}" },
                        new() { Label = "هاتف السائق", Snippet = "{{doc.driverPhone}}" },
                        new() { Label = "السيارة", Snippet = "{{doc.vehicleName}}" },
                        new() { Label = "رقم اللوحة", Snippet = "{{doc.vehiclePlateNumber}}" },
                        new() { Label = "ملاحظات المحاسب", Snippet = "{{doc.accountantNotes}}" },
                        new() { Label = "حساب العمولة", Snippet = "{{doc.commissionAccount}}" },
                        new() { Label = "قيمة العمولة", Snippet = "{{doc.commissionAmount}}" }
                    }
                },
                new()
                {
                    GroupTitle = "بيانات العميل / المورد",
                    Items = new()
                    {
                        new() { Label = "اسم العميل/المورد", Snippet = "{{party.name}}" },
                        new() { Label = "الكود", Snippet = "{{party.code}}" },
                        new() { Label = "الهاتف", Snippet = "{{party.phone}}" },
                        new() { Label = "العنوان", Snippet = "{{party.address}}" },
                        new() { Label = "الرقم الضريبي", Snippet = "{{party.taxNumber}}" },
                        new() { Label = "السجل التجاري", Snippet = "{{party.commercialRegister}}" },
                        new() { Label = "المندوب", Snippet = "{{party.salesmanName}}" }
                    }
                },
                new()
                {
                    GroupTitle = "دوال متقدمة (تفقيط / QR / باركود / معادلات)",
                    Items = new()
                    {
                        new() { Label = "تفقيط عربي", Snippet = "{{totals.tafqeet}}", Description = "تحويل المبلغ لكلمات عربية" },
                        new() { Label = "تفقيط لأي مبلغ", Snippet = "{{totals.grandTotal | tafqeet: doc.currency}}" },
                        new() { Label = "تفقيط إنجليزي", Snippet = "{{totals.grandTotal | tafqeet_en: doc.currency}}" },
                        new() { Label = "رمز QR تلقائي", Snippet = "{{qrPayload | qrcode: 88}}" },
                        new() { Label = "باركود Code128", Snippet = "{{doc.docNumber | barcode: 40}}" },
                        new() { Label = "تنسيق عملة", Snippet = "{{totals.grandTotal | money: doc.currency}}" },
                        new() { Label = "شرط (If/Else)", Snippet = "{% if doc.paymentType contains 'كاش' %}نقدي{% else %}آجل{% endif %}" },
                        new() { Label = "جدول السطور (Loop)", Snippet = "{% for line in lines %}\n  <tr>{% for cell in line.cells %}<td>{{cell}}</td>{% endfor %}</tr>\n{% endfor %}" }
                    }
                }
            };

            if (cols.Count > 0)
            {
                groups.Add(new PrintFieldDictionaryGroupDto
                {
                    GroupTitle = "أعمدة المستند/التقرير المصرح بها",
                    Items = cols.Select(c => new PrintFieldSnippetDto
                    {
                        Label = c.Label,
                        Snippet = $"{{{{line[\"{c.Label}\"]}}}}",
                        Description = $"للمعادلات استخدم: [{c.Label}]"
                    }).ToList()
                });
            }

            return groups;
        }

        public IReadOnlyList<CustomTemplateStarterDto> GetStarterTemplates() => new List<CustomTemplateStarterDto>
        {
            new()
            {
                Key = "tax_invoice_qr",
                NameAr = "فاتورة ضريبية احترافية + QR + تفقيط",
                DescriptionAr = "تصميم حديث متكامل بفاتورة ضريبية مع رمز QR في الأعلى وتفقيط عربي وباركود.",
                PaperSize = "A4",
                Orientation = "portrait",
                Html = @"<div class=""inv-wrap"" dir=""rtl"">
  <div class=""inv-top"">
    <div>
      <div class=""inv-co"">{{company.name}}</div>
      <div class=""inv-sub"">{{branch.name}}{% if company.address != '' %} — {{company.address}}{% endif %}</div>
      <div class=""inv-sub"">{% if company.taxNumber != '' %}الرقم الضريبي: {{company.taxNumber}}{% endif %}{% if company.phone != '' %} | هاتف: {{company.phone}}{% endif %}</div>
    </div>
    <div class=""inv-qr"">
      {{qrPayload | qrcode: 88}}
    </div>
  </div>

  <div class=""inv-title-bar"">
    <span class=""inv-title"">{{doc.title}}</span>
    <span>رقم: <strong>{{doc.docNumber}}</strong> | التاريخ: <strong>{{doc.docDate}}</strong> | {{doc.paymentType}}</span>
  </div>

  {% if party.name != '' %}
  <div class=""inv-party"">
    <div><strong>العميل / المورد:</strong> {{party.name}} ({{party.code}})</div>
    <div><strong>الهاتف:</strong> {{party.phone}} | <strong>الرقم الضريبي:</strong> {{party.taxNumber}}</div>
    {% if party.address != '' %}<div><strong>العنوان:</strong> {{party.address}}</div>{% endif %}
  </div>
  {% endif %}

  <table class=""inv-table"">
    <thead>
      <tr>
        <th style=""width:34px;"">#</th>
        {% for h in headers %}<th>{{h}}</th>{% endfor %}
      </tr>
    </thead>
    <tbody>
      {% for line in lines %}
      <tr>
        <td>{{forloop.index}}</td>
        {% for cell in line.cells %}<td>{{cell}}</td>{% endfor %}
      </tr>
      {% endfor %}
    </tbody>
  </table>

  <div class=""inv-bottom"">
    <div class=""inv-tafqeet"">
      <div><strong>إجمالي بالحروف:</strong> {{totals.grandTotal | tafqeet: doc.currency}}</div>
      <div style=""margin-top:6px;"">{{doc.docNumber | barcode: 32}}</div>
    </div>
    <div class=""inv-summary"">{{doc.summaryHtml | raw_summary}}</div>
  </div>

  <div class=""inv-foot"">
    <span>سجّله: {{doc.createdBy}}</span>
    <span>طُبع بواسطة: {{printedBy}} — {{printDate}}</span>
  </div>
</div>",
                Css = @".inv-wrap { font-size: 12px; color: #0f172a; }
.inv-top { display: flex; justify-content: space-between; align-items: center; border-bottom: 3px solid #0f766e; padding-bottom: 10px; margin-bottom: 10px; }
.inv-co { font-size: 19px; font-weight: 800; color: #0f766e; }
.inv-sub { font-size: 11px; color: #475569; }
.inv-title-bar { background: #0f766e; color: #ffffff; padding: 7px 12px; border-radius: 6px; display: flex; justify-content: space-between; align-items: center; margin-bottom: 10px; }
.inv-title { font-size: 15px; font-weight: 800; }
.inv-party { background: #f8fafc; border: 1px solid #cbd5e1; border-right: 4px solid #0f766e; border-radius: 6px; padding: 8px 12px; margin-bottom: 10px; }
.inv-table { width: 100%; border-collapse: collapse; margin-bottom: 12px; }
.inv-table th, .inv-table td { border: 1px solid #cbd5e1; padding: 5px 7px; text-align: right; }
.inv-table thead th { background: #f0fdfa; color: #134e4a; font-weight: 800; }
.inv-table tbody tr:nth-child(even) { background: #f8fafc; }
.inv-bottom { display: flex; justify-content: space-between; align-items: flex-start; gap: 14px; margin-bottom: 14px; }
.inv-tafqeet { flex: 1; border: 1px dashed #0f766e; border-radius: 6px; padding: 8px 10px; background: #f0fdfa; }
.inv-summary { width: 290px; border: 1px solid #cbd5e1; border-radius: 6px; padding: 8px 12px; background: #ffffff; }
.inv-foot { border-top: 1px solid #cbd5e1; padding-top: 6px; display: flex; justify-content: space-between; font-size: 10px; color: #64748b; }"
            },
            new()
            {
                Key = "official_voucher",
                NameAr = "سند قبض / صرف رسمي بإطار كلاسيكي",
                DescriptionAr = "نموذج سند مالي منسق بإطار مزدوج وتفقيط تلقائي وخانات توقيع.",
                PaperSize = "A4",
                Orientation = "portrait",
                Html = @"<div class=""vch-frame"" dir=""rtl"">
  <div class=""vch-head"">
    <div>
      <div class=""vch-co"">{{company.name}}</div>
      <div>{{branch.name}} — {{company.phone}}</div>
    </div>
    <div class=""vch-badge"">{{doc.title}}</div>
    <div style=""text-align:left;"">
      <div><strong>رقم السند:</strong> {{doc.docNumber}}</div>
      <div><strong>التاريخ:</strong> {{doc.docDate}}</div>
    </div>
  </div>

  <div class=""vch-meta"">
    {% for m in meta %}<span><strong>{{m.label}}:</strong> {{m.value}}</span>{% endfor %}
  </div>

  <table class=""vch-table"">
    <thead><tr>{% for h in headers %}<th>{{h}}</th>{% endfor %}</tr></thead>
    <tbody>
      {% for line in lines %}
      <tr>{% for cell in line.cells %}<td>{{cell}}</td>{% endfor %}</tr>
      {% endfor %}
    </tbody>
  </table>

  <div class=""vch-words"">
    <strong>مبلغ وقدره:</strong> {{totals.grandTotal | tafqeet: doc.currency}}
  </div>

  {% if doc.notes != '' %}
  <div class=""vch-notes""><strong>البيان / الملاحظات:</strong> {{doc.notes}}</div>
  {% endif %}

  <div class=""vch-sigs"">
    <div>أمين الخزينة</div><div>المحاسب</div><div>المدير المالي</div><div>المستلم</div>
  </div>
</div>",
                Css = @".vch-frame { border: 3px double #1e3a8a; padding: 14px; border-radius: 6px; }
.vch-head { display: flex; justify-content: space-between; align-items: center; border-bottom: 2px solid #1e3a8a; padding-bottom: 10px; margin-bottom: 10px; }
.vch-co { font-size: 17px; font-weight: 800; color: #1e3a8a; }
.vch-badge { background: #1e3a8a; color: #fff; padding: 5px 18px; border-radius: 20px; font-weight: 800; font-size: 15px; }
.vch-meta { display: flex; flex-wrap: wrap; gap: 12px; background: #eff6ff; padding: 7px 10px; border-radius: 5px; margin-bottom: 10px; font-size: 11px; }
.vch-table { width: 100%; border-collapse: collapse; margin-bottom: 10px; }
.vch-table th, .vch-table td { border: 1px solid #93c5fd; padding: 6px; text-align: right; }
.vch-table thead th { background: #dbeafe; color: #1e3a8a; }
.vch-words { background: #f8fafc; border: 1px solid #1e3a8a; padding: 8px 12px; border-radius: 5px; margin-bottom: 10px; font-weight: 700; }
.vch-notes { border: 1px dashed #64748b; padding: 7px 10px; border-radius: 5px; margin-bottom: 12px; }
.vch-sigs { display: grid; grid-template-columns: repeat(4, 1fr); gap: 10px; text-align: center; margin-top: 22px; }
.vch-sigs > div { border-top: 1px solid #475569; padding-top: 6px; font-weight: 700; }"
            },
            new()
            {
                Key = "thermal_80mm",
                NameAr = "إيصال كاشير حراري 80mm + باركود",
                DescriptionAr = "تصميم مضغوط لطابعات الكاشير 80mm مع باركود و QR.",
                PaperSize = "Thermal80",
                Orientation = "portrait",
                Html = @"<div class=""pos-receipt"" dir=""rtl"">
  <div class=""pos-center"">
    <div class=""pos-co"">{{company.name}}</div>
    <div>{{branch.name}}</div>
    <div>{{company.phone}}</div>
    <hr />
    <div class=""pos-title"">{{doc.title}}</div>
    <div>رقم: {{doc.docNumber}} | {{doc.docDate}}</div>
    {% if party.name != '' %}<div>العميل: {{party.name}}</div>{% endif %}
  </div>
  <hr />
  <table class=""pos-table"">
    <thead><tr>{% for h in headers %}<th>{{h}}</th>{% endfor %}</tr></thead>
    <tbody>
      {% for line in lines %}
      <tr>{% for cell in line.cells %}<td>{{cell}}</td>{% endfor %}</tr>
      {% endfor %}
    </tbody>
  </table>
  <hr />
  <div class=""pos-center"">
    <div>{{doc.summaryHtml | raw_summary}}</div>
    <div style=""margin:6px 0;"">{{doc.docNumber | barcode: 28}}</div>
    <div>شكراً لتعاملكم معنا</div>
  </div>
</div>",
                Css = @".pos-receipt { font-size: 10.5px; line-height: 1.35; }
.pos-center { text-align: center; }
.pos-co { font-size: 14px; font-weight: 800; }
.pos-title { font-size: 12px; font-weight: 700; margin: 2px 0; }
.pos-receipt hr { border: 0; border-top: 1px dashed #334155; margin: 5px 0; }
.pos-table { width: 100%; border-collapse: collapse; font-size: 10px; }
.pos-table th, .pos-table td { padding: 2px 3px; border-bottom: 1px dotted #cbd5e1; text-align: right; }"
            }
        };

        // ═══════════ PRIVATE HELPERS ═══════════

        private sealed class ActiveColumnSpec
        {
            public string Key { get; set; } = string.Empty;
            public string Label { get; set; } = string.Empty;
            public int SourceIndex { get; set; } = -1;
            public bool IsCalculated { get; set; }
            public string? Formula { get; set; }
            public string Format { get; set; } = "text";
            public string Aggregate { get; set; } = "none";
            public int? DecimalPlaces { get; set; }
        }

        private static bool IsNonMonetaryIdentifierHeader(string? label, string? key)
        {
            string l = (label ?? string.Empty).Trim();
            string k = (key ?? string.Empty).Trim();
            if (l == "#" || k == "#" || l == "م" || k == "م") return true;
            string combined = $"{l} {k}".Trim();
            if (string.IsNullOrEmpty(combined)) return false;
            string[] tokens = { "كود", "رقم", "هاتف", "ضريبي", "سجل", "تاريخ", "تتبع", "code", "date", "phone", "serial", "id" };
            return tokens.Any(t => combined.Contains(t, StringComparison.OrdinalIgnoreCase));
        }

        private static readonly string[][] ColumnAliasGroups =
        {
            new[] { "سعر الوحدة", "تكلفة الوحدة", "السعر", "سعر البيع", "سعر الشراء", "متوسط التكلفة", "unitPrice", "unitCost", "price", "cost" },
            new[] { "الإجمالي الصافي", "إجمالي القيمة", "الإجمالي", "الصافي", "صافي الإجمالي", "القيمة", "netTotal", "totalValue", "total" },
            new[] { "قيمة الضريبة", "الضريبة", "ضريبة القيمة المضافة", "vatAmount", "taxAmount", "tax" },
            new[] { "ض.ق.م (%)", "نسبة الضريبة", "ض.ق.م", "vatRate", "taxRate" },
            new[] { "الخصم", "قيمة الخصم", "إجمالي الخصم", "discount", "discountAmount" },
            new[] { "المستودع", "المخزن", "warehouse" },
            new[] { "التتبع", "التتبع / السيريال", "السيريال", "tracking" }
        };

        private static string[]? FindAliasGroup(string normalizedKey, string normalizedLabel)
        {
            foreach (var grp in ColumnAliasGroups)
            {
                if (grp.Any(a => a.Equals(normalizedKey, StringComparison.OrdinalIgnoreCase)
                              || a.Equals(normalizedLabel, StringComparison.OrdinalIgnoreCase)))
                {
                    return grp;
                }
            }
            return null;
        }

        private static List<ActiveColumnSpec> BuildOrderedActiveColumns(
            PrintTemplateConfigDto cfg,
            List<string> cleanHeaders,
            HashSet<string> restrictedSet,
            bool canViewPrice,
            bool canViewCost,
            List<string> warnings)
        {
            var savedCols = cfg.Columns ?? new List<PrintColumnConfigDto>();
            var normHeaders = cleanHeaders.Select(NormalizeHeader).ToList();
            var result = new List<ActiveColumnSpec>();
            var usedIndices = new HashSet<int>();

            if (savedCols.Count == 0)
            {
                for (int i = 0; i < cleanHeaders.Count; i++)
                {
                    result.Add(new ActiveColumnSpec
                    {
                        Key = cleanHeaders[i],
                        Label = cleanHeaders[i],
                        SourceIndex = i
                    });
                }
                return result;
            }

            // Pass 1: exact matches claim indices first
            var matchedIndexBySavedPos = new int[savedCols.Count];
            Array.Fill(matchedIndexBySavedPos, -1);

            for (int pos = 0; pos < savedCols.Count; pos++)
            {
                var sc = savedCols[pos];
                if (sc.IsCalculated) continue;

                string sk = NormalizeHeader(sc.Key);
                string sl = NormalizeHeader(sc.Label);
                int idx = normHeaders.FindIndex(h => h.Equals(sk, StringComparison.OrdinalIgnoreCase)
                    || h.Equals(sl, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0 && usedIndices.Add(idx))
                {
                    matchedIndexBySavedPos[pos] = idx;
                }
            }

            // Pass 2: semantic alias fallback for unclaimed headers (e.g., unitCost <-> unitPrice, totalValue <-> netTotal)
            for (int pos = 0; pos < savedCols.Count; pos++)
            {
                var sc = savedCols[pos];
                if (sc.IsCalculated || matchedIndexBySavedPos[pos] >= 0) continue;

                var grp = FindAliasGroup(NormalizeHeader(sc.Key), NormalizeHeader(sc.Label));
                if (grp == null) continue;

                int idx = -1;
                for (int hi = 0; hi < normHeaders.Count; hi++)
                {
                    if (usedIndices.Contains(hi)) continue;
                    if (grp.Any(a => a.Equals(normHeaders[hi], StringComparison.OrdinalIgnoreCase)))
                    {
                        idx = hi;
                        break;
                    }
                }

                if (idx >= 0 && usedIndices.Add(idx))
                {
                    matchedIndexBySavedPos[pos] = idx;
                }
            }

            // Emit columns in saved order (calculated + visible matched columns)
            for (int pos = 0; pos < savedCols.Count; pos++)
            {
                var sc = savedCols[pos];
                if (sc.IsCalculated)
                {
                    var refs = SafeFormulaEvaluator.ExtractReferencedFields(sc.Formula);
                    bool blocked = refs.Any(r => IsRestrictedHeader(r, restrictedSet, canViewPrice, canViewCost));
                    if (blocked)
                    {
                        warnings.Add($"تم إخفاء العمود المحسوب '{sc.Label}' لعدم وجود صلاحية للاطلاع على الأسعار أو التكلفة.");
                        continue;
                    }

                    var (syntaxOk, syntaxErr) = SafeFormulaEvaluator.ValidateSyntax(sc.Formula);
                    if (!syntaxOk)
                    {
                        warnings.Add($"معادلة العمود '{sc.Label}' غير صالحة: {syntaxErr}");
                        continue;
                    }

                    if (sc.Visible)
                    {
                        result.Add(new ActiveColumnSpec
                        {
                            Key = string.IsNullOrWhiteSpace(sc.Key) ? sc.Label : sc.Key,
                            Label = string.IsNullOrWhiteSpace(sc.Label) ? "عمود محسوب" : sc.Label,
                            IsCalculated = true,
                            Formula = sc.Formula,
                            Format = sc.Format ?? "number",
                            Aggregate = sc.Aggregate ?? "none",
                            DecimalPlaces = sc.DecimalPlaces
                        });
                    }
                    continue;
                }

                int matchedIdx = matchedIndexBySavedPos[pos];
                if (matchedIdx >= 0 && sc.Visible)
                {
                    result.Add(new ActiveColumnSpec
                    {
                        Key = sc.Key,
                        Label = string.IsNullOrWhiteSpace(sc.Label) ? cleanHeaders[matchedIdx] : sc.Label,
                        SourceIndex = matchedIdx,
                        Format = sc.Format ?? "text",
                        Aggregate = sc.Aggregate ?? "none",
                        DecimalPlaces = sc.DecimalPlaces
                    });
                }
            }

            // Only fall back to all cleanHeaders when savedCols matched NONE of the table's headers (and no calculated columns),
            // or if hiding would produce a 0-column table. Unlisted columns stay hidden when schema matched.
            if (result.Count == 0 && (usedIndices.Count == 0 || !savedCols.Any(c => c.Visible)))
            {
                for (int i = 0; i < cleanHeaders.Count; i++)
                {
                    result.Add(new ActiveColumnSpec
                    {
                        Key = cleanHeaders[i],
                        Label = cleanHeaders[i],
                        SourceIndex = i
                    });
                }
            }

            return result;
        }

        private static int ResolveTafqeetColumnIndex(string? columnKey, List<ActiveColumnSpec> activeCols)
        {
            if (activeCols.Count == 0) return -1;

            if (!string.IsNullOrWhiteSpace(columnKey) && !columnKey.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                string target = NormalizeHeader(columnKey);
                int idx = activeCols.FindIndex(c =>
                    NormalizeHeader(c.Key).Equals(target, StringComparison.OrdinalIgnoreCase)
                    || NormalizeHeader(c.Label).Equals(target, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) return idx;
            }

            // Auto-detect common monetary total column names
            string[] candidates =
            {
                "الإجمالي الصافي", "netTotal", "المبلغ بالعملة", "المبلغ بالمحلي", "الإجمالي",
                "total", "مدين", "debit", "قيمة", "المبلغ"
            };
            foreach (var cand in candidates)
            {
                int idx = activeCols.FindIndex(c =>
                    NormalizeHeader(c.Key).Contains(cand, StringComparison.OrdinalIgnoreCase)
                    || NormalizeHeader(c.Label).Contains(cand, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) return idx;
            }

            return activeCols.Count - 1;
        }

        private static Dictionary<string, object?> BuildSafeLiquidModel(
            PrintTemplateConfigDto cfg,
            ResolvePrintTemplatesResponseDto resolved,
            PrintRuntimeDataDto rawData,
            List<string> headers,
            List<List<string>> rows,
            List<List<decimal>> colNumerics,
            List<string> footerCells,
            string? tafqeetText,
            string currency)
        {
            var docInfo = rawData.DocInfo ?? new PrintDocInfoDto();
            var party = rawData.Party;

            string safeLogoUrl = PrintTemplateService.IsSafeLogoUrl(cfg.LogoUrl) ? (cfg.LogoUrl ?? string.Empty) : string.Empty;
            string companyName = !string.IsNullOrWhiteSpace(cfg.CustomCompanyName)
                ? cfg.CustomCompanyName!
                : resolved.CompanyName;

            var lineDicts = new List<object?>(rows.Count);
            for (int rIdx = 0; rIdx < rows.Count; rIdx++)
            {
                var row = rows[rIdx];
                var cellsByName = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                var lineObj = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["rowNumber"] = rIdx + 1,
                    ["cells"] = row.Cast<object?>().ToList()
                };

                for (int cIdx = 0; cIdx < headers.Count; cIdx++)
                {
                    string h = NormalizeHeader(headers[cIdx]);
                    string cellVal = cIdx < row.Count ? StripHtml(row[cIdx]) : string.Empty;
                    cellsByName[h] = cellVal;
                    lineObj.TryAdd(h, cellVal);
                }

                lineObj["cellsByName"] = cellsByName;
                lineDicts.Add(lineObj);
            }

            decimal grandTotal = 0m;
            if (colNumerics.Count > 0 && rows.Count > 0)
            {
                // Use Tafqeet candidate or last numeric column sum
                int lastIdx = colNumerics.Count - 1;
                grandTotal = colNumerics[lastIdx].Sum();
            }

            string effectiveTafqeet = tafqeetText ?? CurrencyTafqeetHelper.ConvertToWords(grandTotal, currency, isArabic: true);

            string qrPayloadExpr = string.IsNullOrWhiteSpace(cfg.QrCodeExpression)
                ? "{{doc.docNumber}} | {{doc.docDate}} | {{company.name}}"
                : cfg.QrCodeExpression!;

            var docDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["title"] = string.IsNullOrWhiteSpace(cfg.CustomReportTitle) ? rawData.Title : cfg.CustomReportTitle,
                ["docNumber"] = docInfo.DocNumber ?? string.Empty,
                ["docDate"] = docInfo.DocDate ?? string.Empty,
                ["transactionType"] = docInfo.TransactionType ?? string.Empty,
                ["paymentType"] = docInfo.PaymentType ?? string.Empty,
                ["currency"] = currency,
                ["referenceNumber"] = docInfo.ReferenceNumber ?? string.Empty,
                ["createdBy"] = docInfo.CreatedBy ?? string.Empty,
                ["createdAt"] = docInfo.CreatedAt ?? string.Empty,
                ["notes"] = docInfo.DocNotes ?? string.Empty,
                ["salesman"] = docInfo.Salesman ?? string.Empty,
                ["driverName"] = docInfo.DriverName ?? string.Empty,
                ["driverPhone"] = docInfo.DriverPhone ?? string.Empty,
                ["vehicleName"] = docInfo.VehicleName ?? string.Empty,
                ["vehiclePlateNumber"] = docInfo.VehiclePlateNumber ?? string.Empty,
                ["accountantNotes"] = docInfo.AccountantNotes ?? string.Empty,
                ["commissionAccount"] = docInfo.CommissionAccount ?? string.Empty,
                ["commissionAmount"] = docInfo.CommissionAmount ?? string.Empty,
                ["summaryHtml"] = rawData.SummaryHtml ?? string.Empty
            };

            var companyDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = companyName,
                ["address"] = resolved.CompanyAddress ?? string.Empty,
                ["phone"] = resolved.CompanyPhone ?? string.Empty,
                ["taxNumber"] = resolved.CompanyTaxNumber ?? string.Empty,
                ["logoUrl"] = safeLogoUrl
            };

            var branchDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = resolved.BranchName ?? string.Empty
            };

            var partyDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["partyType"] = party?.PartyType ?? string.Empty,
                ["sectionTitle"] = !string.IsNullOrWhiteSpace(cfg.PartySectionTitle) ? cfg.PartySectionTitle : (party?.SectionTitle ?? "بيانات الطرف التجاري"),
                ["code"] = party?.Code ?? string.Empty,
                ["name"] = party?.Name ?? string.Empty,
                ["phone"] = party?.Phone ?? string.Empty,
                ["address"] = party?.Address ?? string.Empty,
                ["taxNumber"] = party?.TaxNumber ?? string.Empty,
                ["commercialRegister"] = party?.CommercialRegister ?? string.Empty,
                ["email"] = party?.Email ?? string.Empty,
                ["salesmanName"] = party?.SalesmanName ?? string.Empty,
                ["categoryName"] = party?.CategoryName ?? string.Empty,
                ["notes"] = party?.Notes ?? string.Empty
            };

            var metaList = (rawData.MetaItems ?? new List<PrintMetaItemDto>())
                .Select(m => (object?)new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["label"] = m.Label,
                    ["value"] = m.Value
                }).ToList();

            var sigList = (cfg.Signatures ?? new List<PrintSignatureBoxDto>())
                .Select(s => (object?)new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["title"] = s.Title,
                    ["subtitle"] = s.Subtitle ?? string.Empty
                }).ToList();

            var totalsDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["grandTotal"] = grandTotal,
                ["tafqeet"] = effectiveTafqeet,
                ["tafqeetEn"] = CurrencyTafqeetHelper.ConvertToEnglishWords(grandTotal, currency),
                ["rowCount"] = rows.Count
            };

            var cfgDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["showLogo"] = cfg.ShowLogo,
                ["notesText"] = cfg.NotesText ?? string.Empty,
                ["footerText"] = cfg.FooterText ?? string.Empty
            };

            var model = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["company"] = companyDict,
                ["branch"] = branchDict,
                ["doc"] = docDict,
                ["party"] = partyDict,
                ["meta"] = metaList,
                ["headers"] = headers.Cast<object?>().ToList(),
                ["lines"] = lineDicts,
                ["footerCells"] = footerCells.Cast<object?>().ToList(),
                ["signatures"] = sigList,
                ["totals"] = totalsDict,
                ["config"] = cfgDict,
                ["printedBy"] = resolved.PrintedBy ?? string.Empty,
                ["printDate"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            };

            // Pre-compute qrPayload safely so {{qrPayload | qrcode}} always works without nested mustache
            var (resolvedQrText, _) = SafeLiquidTemplateEngine.Render(qrPayloadExpr, model, currency);
            model["qrPayload"] = HtmlTagRegex.Replace(resolvedQrText, " ").Trim();

            return model;
        }

        private static bool IsRestrictedHeader(
            string normalizedHeader,
            HashSet<string> restrictedSet,
            bool canViewPrice,
            bool canViewCost)
        {
            if (restrictedSet.Contains(normalizedHeader))
                return true;
            return PrintTemplateService.IsRestrictedFinancialKey(normalizedHeader, canViewPrice, canViewCost);
        }

        private static string NormalizeHeader(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            return Regex.Replace(s.Trim(), @"\s+", " ");
        }

        private static string StripHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html)) return string.Empty;
            return System.Net.WebUtility.HtmlDecode(HtmlTagRegex.Replace(html, " ")).Trim();
        }
    }
}
