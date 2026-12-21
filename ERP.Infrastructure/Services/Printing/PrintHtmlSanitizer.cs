using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace ERP.Infrastructure.Services.Printing
{
    /// <summary>
    /// Validates, sanitizes, and scopes user-authored HTML/Liquid templates and Custom CSS
    /// so custom print layouts cannot execute scripts, inject unsafe URLs, or leak CSS onto the host ERP page.
    /// </summary>
    public static class PrintHtmlSanitizer
    {
        public const int MaxCustomHtmlLength = 120_000;
        public const int MaxCustomCssLength = 32_000;

        private static readonly Regex ForbiddenRawHtmlTagRegex = new(
            @"<\s*/?\s*(script|iframe|object|embed|applet|svg|math|form|meta|base|link|frame|frameset|details|video|audio|source|template|marquee|animate|set|foreignobject)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex EventHandlerAttrRegex = new(
            @"(?:^|[\s""'/])on[a-z]{1,30}\s*=",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex UnsafeUrlSchemeRegex = new(
            @"(?:javascript|vbscript|data\s*:\s*text/html|data\s*:\s*image/svg)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex ControlCharsRegex = new(
            @"[\x00-\x20]+",
            RegexOptions.Compiled);

        private static readonly Regex ForbiddenCssRegex = new(
            @"(@import\b|expression\s*\(|javascript\s*:|vbscript\s*:|behavior\s*:|-moz-binding|</\s*style|<\s*script|url\s*\(\s*['""]?\s*(?:https?:|//|javascript:|vbscript:|data\s*:\s*(?:text/html|image/svg)))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex StyleTagBlockRegex = new(
            @"<\s*style\b[^>]*>[\s\S]*?<\s*/\s*style\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BlockedTagBlockRegex = new(
            @"<\s*(script|iframe|object|embed|applet|svg|math|form|details|video|audio|template|marquee|foreignobject)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BlockedVoidTagRegex = new(
            @"<\s*/?\s*(script|iframe|object|embed|applet|svg|math|form|meta|base|link|style|input|button|textarea|select|details|video|audio|source|template|marquee|animate|set|foreignobject)\b[^>]*>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SrcHrefAttrRegex = new(
            @"\b(src|href|action|poster|srcset)\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InlineEventAttrStripRegex = new(
            @"(?:\s+|(?<=[""'/]))\bon[a-z]{1,30}\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InlineSrcdocStripRegex = new(
            @"(?:\s+|(?<=[""'/]))\bsrcdoc\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex CssCommentRegex = new(@"/\*[\s\S]*?\*/", RegexOptions.Compiled);

        private static string NormalizeForSchemeCheck(string input)
        {
            // Decode HTML entities twice to catch nested encodings (e.g., &amp;#106;avascript:) and strip control/whitespace chars
            var decoded = System.Net.WebUtility.HtmlDecode(System.Net.WebUtility.HtmlDecode(input));
            return ControlCharsRegex.Replace(decoded, string.Empty);
        }

        public static (bool IsValid, string? Error) ValidateRawCustomHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return (true, null);

            if (html.Length > MaxCustomHtmlLength)
                return (false, $"كود HTML المخصص يتجاوز الحد المسموح ({MaxCustomHtmlLength:N0} حرف).");

            if (ForbiddenRawHtmlTagRegex.IsMatch(html))
                return (false, "يُمنع استخدام الوسوم الخطرة (مثل script أو iframe أو svg أو object أو form) داخل القالب الحر.");

            if (EventHandlerAttrRegex.IsMatch(html))
                return (false, "يُمنع استخدام أحداث JavaScript المباشرة (مثل onclick أو onerror أو onload) داخل القالب الحر.");

            if (UnsafeUrlSchemeRegex.IsMatch(html) || UnsafeUrlSchemeRegex.IsMatch(NormalizeForSchemeCheck(html)))
                return (false, "القالب الحر يحتوي على روابط أو بروتوكولات غير مسموحة (javascript: أو svg).");

            return (true, null);
        }

        public static (bool IsValid, string? Error) ValidateRawCustomCss(string? css)
        {
            if (string.IsNullOrWhiteSpace(css))
                return (true, null);

            if (css.Length > MaxCustomCssLength)
                return (false, $"كود CSS المخصص يتجاوز الحد المسموح ({MaxCustomCssLength:N0} حرف).");

            var noComments = CssCommentRegex.Replace(css, " ");
            if (ForbiddenCssRegex.IsMatch(noComments))
                return (false, "كود CSS يحتوي على تعليمات غير مسموحة (@import أو expression أو روابط خارجية/سكربت).");

            return (true, null);
        }

        /// <summary>
        /// Defense-in-depth sanitizer run on rendered HTML output (strips blocked tags, event attributes, and unsafe URLs
        /// while permitting server-generated PNG QR data URIs and safe local /uploads/print-logos/ and /images/ assets).
        /// </summary>
        public static string SanitizeRenderedHtml(string? html)
        {
            if (string.IsNullOrWhiteSpace(html))
                return string.Empty;

            var s = BlockedTagBlockRegex.Replace(html, string.Empty);
            s = StyleTagBlockRegex.Replace(s, string.Empty);
            s = BlockedVoidTagRegex.Replace(s, string.Empty);
            s = InlineEventAttrStripRegex.Replace(s, string.Empty);
            s = InlineSrcdocStripRegex.Replace(s, string.Empty);

            s = SrcHrefAttrRegex.Replace(s, m =>
            {
                string attr = m.Groups[1].Value;
                string val = (m.Groups[2].Success ? m.Groups[2].Value
                    : m.Groups[3].Success ? m.Groups[3].Value
                    : m.Groups[4].Value).Trim();

                if (attr.Equals("src", StringComparison.OrdinalIgnoreCase))
                {
                    if (IsAllowedImageSrc(val))
                        return $"src=\"{System.Net.WebUtility.HtmlEncode(val)}\"";
                    return string.Empty;
                }

                // href / other attributes: allow safe anchors or empty only
                if (val.StartsWith('#'))
                    return $"{attr}=\"{System.Net.WebUtility.HtmlEncode(val)}\"";

                return string.Empty;
            });

            return s;
        }

        public static bool IsAllowedImageSrc(string? src)
        {
            if (string.IsNullOrWhiteSpace(src)) return false;
            var s = System.Net.WebUtility.HtmlDecode(src).Trim();
            var compact = ControlCharsRegex.Replace(s, string.Empty);

            if (UnsafeUrlSchemeRegex.IsMatch(compact))
                return false;

            // Server-generated PNG QR code Data URI
            if (s.StartsWith("data:image/png;base64,", StringComparison.OrdinalIgnoreCase))
                return s.Length < 100_000 && !s.Contains('<') && !s.Contains('"');

            // Local safe raster logo/image paths
            if (s.Contains("..") || s.Contains('\\') || s.Contains(':') || s.Contains('?') || s.Contains('#'))
                return false;

            if (!s.StartsWith("/uploads/print-logos/", StringComparison.OrdinalIgnoreCase)
                && !s.StartsWith("/images/", StringComparison.OrdinalIgnoreCase))
                return false;

            return s.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                || s.EndsWith(".webp", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Scopes all CSS rules inside <paramref name="scopeClass"/> so preview & print styles never leak into the ERP shell.
        /// Preserves @media blocks recursively and drops dangerous @-rules.
        /// </summary>
        public static string ScopeCustomCss(string? css, string scopeClass = ".erp-custom-print-root")
        {
            if (string.IsNullOrWhiteSpace(css))
                return string.Empty;

            var (ok, _) = ValidateRawCustomCss(css);
            if (!ok) return string.Empty;

            var clean = CssCommentRegex.Replace(css, string.Empty).Trim();
            if (string.IsNullOrEmpty(clean)) return string.Empty;

            return ScopeCssBlock(clean, scopeClass);
        }

        private static string ScopeCssBlock(string css, string scopeClass)
        {
            var sb = new StringBuilder();
            int i = 0;
            int n = css.Length;

            while (i < n)
            {
                while (i < n && char.IsWhiteSpace(css[i])) i++;
                if (i >= n) break;

                int openBrace = FindUnquotedChar(css, i, '{');
                if (openBrace < 0) break;

                string header = css.Substring(i, openBrace - i).Trim();
                int depth = 1;
                int pos = openBrace + 1;
                char quote = '\0';
                while (pos < n && depth > 0)
                {
                    char c = css[pos];
                    if (quote != '\0')
                    {
                        if (c == '\\' && pos + 1 < n) { pos += 2; continue; }
                        if (c == quote) quote = '\0';
                    }
                    else
                    {
                        if (c == '"' || c == '\'') quote = c;
                        else if (c == '{') depth++;
                        else if (c == '}') depth--;
                    }
                    pos++;
                }

                if (depth != 0) break; // malformed unclosed block — drop it rather than leaking CSS

                string body = pos > openBrace + 1 ? css.Substring(openBrace + 1, pos - openBrace - 2).Trim() : string.Empty;
                i = pos;

                if (header.StartsWith("@media", StringComparison.OrdinalIgnoreCase)
                    || header.StartsWith("@supports", StringComparison.OrdinalIgnoreCase))
                {
                    sb.Append(header).Append(" { ").Append(ScopeCssBlock(body, scopeClass)).AppendLine(" }");
                }
                else if (header.StartsWith("@", StringComparison.Ordinal))
                {
                    // Skip arbitrary @-rules like @keyframes/@font-face/@import/@page inside custom CSS preview;
                    // page size & margins are controlled centrally by PaperSize + Margins.
                    continue;
                }
                else
                {
                    var selectors = header.Split(',', StringSplitOptions.RemoveEmptyEntries);
                    var scopedSelectors = new List<string>(selectors.Length);
                    foreach (var rawSel in selectors)
                    {
                        string sel = rawSel.Trim();
                        if (string.IsNullOrEmpty(sel)) continue;
                        if (sel.Equals("body", StringComparison.OrdinalIgnoreCase)
                            || sel.Equals("html", StringComparison.OrdinalIgnoreCase)
                            || sel.Equals(":root", StringComparison.OrdinalIgnoreCase))
                        {
                            scopedSelectors.Add(scopeClass);
                        }
                        else if (sel.StartsWith(scopeClass, StringComparison.Ordinal))
                        {
                            scopedSelectors.Add(sel);
                        }
                        else
                        {
                            scopedSelectors.Add($"{scopeClass} {sel}");
                        }
                    }

                    if (scopedSelectors.Count > 0)
                    {
                        sb.Append(string.Join(", ", scopedSelectors))
                          .Append(" { ")
                          .Append(body)
                          .AppendLine(" }");
                    }
                }
            }

            return sb.ToString();
        }

        private static int FindUnquotedChar(string s, int start, char target)
        {
            char quote = '\0';
            for (int i = start; i < s.Length; i++)
            {
                char c = s[i];
                if (quote != '\0')
                {
                    if (c == '\\' && i + 1 < s.Length) { i++; continue; }
                    if (c == quote) quote = '\0';
                }
                else
                {
                    if (c == '"' || c == '\'') quote = c;
                    else if (c == target) return i;
                }
            }
            return -1;
        }
    }
}
