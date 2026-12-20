using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using QRCoder;

namespace ERP.Infrastructure.Services.Printing
{
    /// <summary>
    /// Managed zero-native-dependency QR Code (PNG Data URI via QRCoder) and Code128B Barcode (HTML bars) generator
    /// for ERP 2026 invoices, vouchers, and custom print templates.
    /// </summary>
    public static class PrintBarcodeQrHelper
    {
        public const int MaxPayloadLength = 1000;

        /// <summary>
        /// Generates a crisp PNG QR Code Data URI (data:image/png;base64,...) without System.Drawing dependencies.
        /// </summary>
        public static string GenerateQrCodeDataUri(string? payload, int pixelsPerModule = 4)
        {
            var text = (payload ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            if (text.Length > MaxPayloadLength)
                text = text[..MaxPayloadLength];

            int ppm = Math.Clamp(pixelsPerModule, 2, 12);

            using var qrGenerator = new QRCodeGenerator();
            using var qrData = qrGenerator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
            var pngQr = new PngByteQRCode(qrData);
            byte[] bytes = pngQr.GetGraphic(ppm);
            return $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
        }

        /// <summary>
        /// Generates a razor-sharp Code128B barcode using pure HTML/CSS bars (no SVG, no script, print-safe).
        /// </summary>
        public static string GenerateCode128Html(string? text, int heightPx = 40)
        {
            var raw = (text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(raw))
                return string.Empty;

            if (raw.Length > 80)
                raw = raw[..80];

            int height = Math.Clamp(heightPx, 20, 120);

            var patterns = new List<string>(raw.Length + 3);
            int checksum = 104; // Start Code B
            patterns.Add(Code128Patterns[104]);

            int pos = 1;
            var printable = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch < 32 || ch > 126) continue;
                int codeValue = ch - 32;
                checksum += codeValue * pos;
                patterns.Add(Code128Patterns[codeValue]);
                printable.Append(ch);
                pos++;
            }

            if (printable.Length == 0)
                return string.Empty;

            int checkSymbol = checksum % 103;
            patterns.Add(Code128Patterns[checkSymbol]);
            patterns.Add(Code128StopPattern);

            var sb = new StringBuilder();
            sb.Append("<div class=\"erp-barcode\" dir=\"ltr\">");
            sb.Append("<div class=\"erp-barcode-bars\" style=\"display:inline-flex;align-items:stretch;height:")
              .Append(height)
              .Append("px;background:#ffffff;padding:2px 4px;\">");

            foreach (var pat in patterns)
            {
                for (int i = 0; i < pat.Length; i++)
                {
                    bool isBar = (i % 2) == 0;
                    int widthUnits = pat[i] - '0';
                    sb.Append("<span style=\"display:inline-block;width:")
                      .Append(widthUnits * 1.5)
                      .Append("px;height:100%;background:")
                      .Append(isBar ? "#000000" : "#ffffff")
                      .Append(";\"></span>");
                }
            }

            sb.Append("</div>");
            sb.Append("<div class=\"erp-barcode-label\">")
              .Append(WebUtility.HtmlEncode(printable.ToString()))
              .Append("</div></div>");
            return sb.ToString();
        }

        private const string Code128StopPattern = "2331112";

        private static readonly string[] Code128Patterns =
        {
            "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312",
            "132212", "221213", "221312", "231212", "112232", "122132", "122231", "113222",
            "123122", "123221", "223211", "221132", "221231", "213212", "223112", "312131",
            "311222", "321122", "321221", "312212", "322112", "322211", "212123", "212321",
            "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
            "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121",
            "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321",
            "331121", "312113", "312311", "332111", "314111", "221411", "431111", "111224",
            "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114",
            "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
            "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112",
            "421211", "212141", "214121", "412121", "111143", "111341", "131141", "114113",
            "114311", "411113", "411311", "113141", "114131", "311141", "411131", "211412",
            "211214", "211232"
        };
    }
}
