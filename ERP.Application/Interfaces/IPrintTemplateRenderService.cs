using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ERP.Application.DTOs.Printing;

namespace ERP.Application.Interfaces
{
    public interface IPrintTemplateRenderService
    {
        /// <summary>
        /// Renders calculated columns, footer aggregates, Tafqeet, QR code, and/or Custom HTML/Liquid templates
        /// server-side while strictly enforcing branch isolation, document authorization, and ViewPrice/ViewCost field security.
        /// </summary>
        Task<RenderPrintResponseDto> RenderAsync(RenderPrintRequestDto request, CancellationToken ct = default);

        /// <summary>
        /// Converts a visual PrintTemplateConfigDto into a ready-to-edit Arabic RTL HTML/Liquid + CSS starter template.
        /// </summary>
        (string Html, string Css) ConvertVisualToCustomHtml(PrintTemplateConfigDto config, string reportKey);

        /// <summary>
        /// Returns categorized Liquid & formula field snippets filtered by the user's financial field permissions.
        /// </summary>
        Task<List<PrintFieldDictionaryGroupDto>> GetFieldDictionaryAsync(
            string reportKey,
            int? transactionTypeId = null,
            CancellationToken ct = default);

        /// <summary>
        /// Returns built-in free starter Custom HTML/Liquid templates.
        /// </summary>
        IReadOnlyList<CustomTemplateStarterDto> GetStarterTemplates();
    }
}
