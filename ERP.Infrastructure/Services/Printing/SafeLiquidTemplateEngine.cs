using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ERP.Application.Helpers;

namespace ERP.Infrastructure.Services.Printing
{
    /// <summary>
    /// Marks server-trusted HTML snippets (e.g., QR PNG &lt;img&gt;, Code128 bars, sanitized summary)
    /// so Liquid variable output skips HTML encoding only for trusted internal helper outputs.
    /// </summary>
    public sealed class SafeRawHtml
    {
        public string Html { get; }
        public SafeRawHtml(string html) => Html = html ?? string.Empty;
        public override string ToString() => Html;
    }

    /// <summary>
    /// Sandboxed, zero-reflection Liquid template engine for ERP 2026 Custom Print Templates.
    /// Operates strictly on Dictionary/List/primitive contexts, enforces loop &amp; depth limits,
    /// and HTML-encodes all interpolated model values by default.
    /// </summary>
    public static class SafeLiquidTemplateEngine
    {
        public const int MaxTemplateLength = 120_000;
        public const int MaxDepth = 16;
        public const int MaxLoopIterations = 5_000;
        public const int MaxOutputLength = 1_000_000;

        private static readonly Regex TagSplitRegex = new(@"(\{\{[\s\S]*?\}\}|\{%[\s\S]*?%\})", RegexOptions.Compiled);
        private static readonly Regex BracketIndexRegex = new(@"^([^\[\]]+)\[(.*)\]$", RegexOptions.Compiled);

        private abstract record Node;
        private sealed record TextNode(string Text) : Node;
        private sealed record OutputNode(string Expression) : Node;
        private sealed record AssignNode(string VarName, string Expression) : Node;
        private sealed record IfBranch(string? Condition, List<Node> Body);
        private sealed record IfNode(List<IfBranch> Branches) : Node;
        private sealed record ForNode(string ItemName, string CollectionExpr, List<Node> Body, List<Node> ElseBody) : Node;

        public static (string Output, List<string> Warnings) Render(
            string? template,
            IDictionary<string, object?> model,
            string defaultCurrency = "EGP",
            int defaultDecimalPlaces = 2)
        {
            var warnings = new List<string>();
            if (string.IsNullOrEmpty(template))
                return (string.Empty, warnings);

            if (template.Length > MaxTemplateLength)
            {
                warnings.Add($"حجم القالب يتجاوز الحد المسموح ({MaxTemplateLength:N0} حرف).");
                return (string.Empty, warnings);
            }

            var tokens = TokenizeTemplate(template);
            int idx = 0;
            var ast = ParseBlock(tokens, ref idx, stopTags: Array.Empty<string>(), out _, warnings, depth: 0);

            var rootScope = new Dictionary<string, object?>(model, StringComparer.OrdinalIgnoreCase);
            var ctx = new RenderContext(rootScope, defaultCurrency, defaultDecimalPlaces, warnings);
            var sb = new StringBuilder();
            RenderNodes(ast, ctx, sb, depth: 0);
            return (sb.ToString(), warnings);
        }

        private sealed class RenderContext
        {
            public Stack<Dictionary<string, object?>> Scopes { get; } = new();
            public string DefaultCurrency { get; }
            public int DefaultDecimalPlaces { get; }
            public List<string> Warnings { get; }
            public int TotalIterations { get; set; }

            public RenderContext(
                Dictionary<string, object?> root,
                string defaultCurrency,
                int defaultDecimalPlaces,
                List<string> warnings)
            {
                Scopes.Push(root);
                DefaultCurrency = string.IsNullOrWhiteSpace(defaultCurrency) ? "EGP" : defaultCurrency;
                DefaultDecimalPlaces = Math.Clamp(defaultDecimalPlaces, 0, 6);
                Warnings = warnings;
            }

            public void SetVar(string name, object? value)
            {
                Scopes.Peek()[name] = value;
            }

            public object? ResolveRoot(string name)
            {
                foreach (var scope in Scopes)
                {
                    if (scope.TryGetValue(name, out var val))
                        return val;
                }
                return null;
            }
        }

        private readonly record struct TemplateToken(bool IsTag, bool IsOutput, string Content);

        private static List<TemplateToken> TokenizeTemplate(string template)
        {
            var list = new List<TemplateToken>();
            int lastPos = 0;
            foreach (Match m in TagSplitRegex.Matches(template))
            {
                if (m.Index > lastPos)
                {
                    list.Add(new TemplateToken(false, false, template.Substring(lastPos, m.Index - lastPos)));
                }
                string raw = m.Value;
                if (raw.StartsWith("{{", StringComparison.Ordinal))
                {
                    list.Add(new TemplateToken(true, true, raw[2..^2].Trim()));
                }
                else
                {
                    string inner = raw[2..^2].Trim();
                    // Support Liquid whitespace-trim markers {%- ... -%}
                    if (inner.StartsWith("-", StringComparison.Ordinal)) inner = inner[1..].TrimStart();
                    if (inner.EndsWith("-", StringComparison.Ordinal)) inner = inner[..^1].TrimEnd();
                    list.Add(new TemplateToken(true, false, inner));
                }
                lastPos = m.Index + m.Length;
            }
            if (lastPos < template.Length)
            {
                list.Add(new TemplateToken(false, false, template[lastPos..]));
            }
            return list;
        }

        private static List<Node> ParseBlock(
            List<TemplateToken> tokens,
            ref int idx,
            string[] stopTags,
            out string? matchedStopTag,
            List<string> warnings,
            int depth)
        {
            matchedStopTag = null;
            var nodes = new List<Node>();
            if (depth > MaxDepth)
            {
                warnings.Add($"عمق التداخل في القالب يتجاوز الحد المسموح ({MaxDepth}).");
                return nodes;
            }

            bool inComment = false;

            while (idx < tokens.Count)
            {
                var tok = tokens[idx];
                if (!tok.IsTag)
                {
                    idx++;
                    if (!inComment) nodes.Add(new TextNode(tok.Content));
                    continue;
                }

                if (tok.IsOutput)
                {
                    idx++;
                    if (!inComment)
                    {
                        string expr = tok.Content;
                        if (expr.StartsWith("-", StringComparison.Ordinal)) expr = expr[1..].TrimStart();
                        if (expr.EndsWith("-", StringComparison.Ordinal)) expr = expr[..^1].TrimEnd();
                        nodes.Add(new OutputNode(expr));
                    }
                    continue;
                }

                string content = tok.Content;
                string keyword = ExtractFirstWord(content);

                if (keyword.Equals("comment", StringComparison.OrdinalIgnoreCase))
                {
                    inComment = true;
                    idx++;
                    continue;
                }
                if (keyword.Equals("endcomment", StringComparison.OrdinalIgnoreCase))
                {
                    inComment = false;
                    idx++;
                    continue;
                }
                if (inComment)
                {
                    idx++;
                    continue;
                }

                if (stopTags.Any(s => s.Equals(keyword, StringComparison.OrdinalIgnoreCase)))
                {
                    matchedStopTag = keyword.ToLowerInvariant();
                    return nodes;
                }

                idx++;

                if (keyword.Equals("assign", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = content[keyword.Length..].Trim();
                    int eq = rest.IndexOf('=');
                    if (eq > 0)
                    {
                        string varName = rest[..eq].Trim();
                        string expr = rest[(eq + 1)..].Trim();
                        nodes.Add(new AssignNode(varName, expr));
                    }
                    else
                    {
                        warnings.Add($"صيغة assign غير صالحة: {content}");
                    }
                }
                else if (keyword.Equals("if", StringComparison.OrdinalIgnoreCase)
                    || keyword.Equals("unless", StringComparison.OrdinalIgnoreCase))
                {
                    bool isUnless = keyword.Equals("unless", StringComparison.OrdinalIgnoreCase);
                    string cond = content[keyword.Length..].Trim();
                    if (isUnless) cond = $"not ({cond})";

                    var branches = new List<IfBranch>();
                    var body = ParseBlock(tokens, ref idx, new[] { "elsif", "else", isUnless ? "endunless" : "endif" }, out var stop, warnings, depth + 1);
                    branches.Add(new IfBranch(cond, body));

                    while (stop == "elsif")
                    {
                        string elsifContent = tokens[idx].Content;
                        idx++;
                        string elsifCond = elsifContent["elsif".Length..].Trim();
                        var elsifBody = ParseBlock(tokens, ref idx, new[] { "elsif", "else", "endif" }, out stop, warnings, depth + 1);
                        branches.Add(new IfBranch(elsifCond, elsifBody));
                    }

                    if (stop == "else")
                    {
                        idx++;
                        var elseBody = ParseBlock(tokens, ref idx, new[] { isUnless ? "endunless" : "endif" }, out stop, warnings, depth + 1);
                        branches.Add(new IfBranch(null, elseBody));
                    }

                    if (stop == "endif" || stop == "endunless")
                    {
                        idx++;
                    }
                    else
                    {
                        warnings.Add($"وسم {keyword} بدون إغلاق.");
                    }

                    nodes.Add(new IfNode(branches));
                }
                else if (keyword.Equals("for", StringComparison.OrdinalIgnoreCase))
                {
                    string rest = content[keyword.Length..].Trim();
                    var m = Regex.Match(rest, @"^([a-zA-Z_][a-zA-Z0-9_]*)\s+in\s+(.+)$");
                    if (!m.Success)
                    {
                        warnings.Add($"صيغة for غير صالحة: {content}");
                        continue;
                    }

                    string itemVar = m.Groups[1].Value;
                    string colExpr = m.Groups[2].Value.Trim();

                    var body = ParseBlock(tokens, ref idx, new[] { "else", "endfor" }, out var stop, warnings, depth + 1);
                    var elseBody = new List<Node>();
                    if (stop == "else")
                    {
                        idx++;
                        elseBody = ParseBlock(tokens, ref idx, new[] { "endfor" }, out stop, warnings, depth + 1);
                    }
                    if (stop == "endfor") idx++;
                    else warnings.Add("وسم for بدون endfor.");

                    nodes.Add(new ForNode(itemVar, colExpr, body, elseBody));
                }
            }

            return nodes;
        }

        private static string ExtractFirstWord(string s)
        {
            int i = 0;
            while (i < s.Length && !char.IsWhiteSpace(s[i])) i++;
            return s[..i];
        }

        private static void RenderNodes(List<Node> nodes, RenderContext ctx, StringBuilder sb, int depth)
        {
            if (depth > MaxDepth) return;

            foreach (var node in nodes)
            {
                if (sb.Length >= MaxOutputLength)
                {
                    ctx.Warnings.Add("تم تجاوز الحد الأقصى لحجم مخرجات القالب.");
                    return;
                }

                switch (node)
                {
                    case TextNode t:
                        sb.Append(t.Text);
                        break;

                    case OutputNode o:
                    {
                        object? val = EvaluatePipeline(o.Expression, ctx);
                        if (val is SafeRawHtml raw)
                        {
                            sb.Append(raw.Html);
                        }
                        else
                        {
                            sb.Append(WebUtility.HtmlEncode(FormatScalar(val)));
                        }
                        break;
                    }

                    case AssignNode a:
                    {
                        object? val;
                        if (a.Expression.StartsWith("calc:", StringComparison.OrdinalIgnoreCase))
                        {
                            string formula = Unquote(a.Expression["calc:".Length..].Trim());
                            val = EvaluateCalcInLiquid(formula, ctx);
                        }
                        else
                        {
                            val = EvaluatePipeline(a.Expression, ctx);
                        }
                        ctx.SetVar(a.VarName, val);
                        break;
                    }

                    case IfNode ifn:
                    {
                        foreach (var branch in ifn.Branches)
                        {
                            if (branch.Condition == null || IsTruthy(EvaluateCondition(branch.Condition, ctx)))
                            {
                                RenderNodes(branch.Body, ctx, sb, depth + 1);
                                break;
                            }
                        }
                        break;
                    }

                    case ForNode fn:
                    {
                        var collection = ResolveCollection(fn.CollectionExpr, ctx);
                        if (collection == null || collection.Count == 0)
                        {
                            if (fn.ElseBody.Count > 0)
                                RenderNodes(fn.ElseBody, ctx, sb, depth + 1);
                            break;
                        }

                        int len = collection.Count;
                        for (int i = 0; i < len; i++)
                        {
                            if (++ctx.TotalIterations > MaxLoopIterations)
                            {
                                ctx.Warnings.Add($"تجاوزت حلقات التكرار الحد المسموح ({MaxLoopIterations}).");
                                return;
                            }

                            var loopScope = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                            {
                                [fn.ItemName] = collection[i],
                                ["forloop"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                                {
                                    ["index"] = i + 1,
                                    ["index0"] = i,
                                    ["first"] = i == 0,
                                    ["last"] = i == len - 1,
                                    ["length"] = len
                                }
                            };

                            ctx.Scopes.Push(loopScope);
                            try
                            {
                                RenderNodes(fn.Body, ctx, sb, depth + 1);
                            }
                            finally
                            {
                                ctx.Scopes.Pop();
                            }
                        }
                        break;
                    }
                }
            }
        }

        private static object? EvaluateCalcInLiquid(string formula, RenderContext ctx)
        {
            try
            {
                var rowMap = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                // Pull line/cells if in loop scope
                var lineObj = ctx.ResolveRoot("line") as IDictionary<string, object?>;
                if (lineObj != null)
                {
                    foreach (var kv in lineObj)
                    {
                        if (kv.Value is string s) rowMap[kv.Key] = s;
                        else if (kv.Value is decimal or int or long or double) rowMap[kv.Key] = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
                    }
                    if (lineObj.TryGetValue("cellsByName", out var cbn) && cbn is IDictionary<string, object?> namedCells)
                    {
                        foreach (var kv in namedCells)
                            rowMap[kv.Key] = kv.Value?.ToString();
                    }
                }

                var fv = SafeFormulaEvaluator.Evaluate(formula, rowMap, null, ctx.DefaultCurrency);
                return fv.Kind == FormulaValueKind.Number ? fv.Number : fv.AsString();
            }
            catch (Exception ex)
            {
                ctx.Warnings.Add($"خطأ في معادلة '{formula}': {ex.Message}");
                return string.Empty;
            }
        }

        private static List<object?>? ResolveCollection(string expr, RenderContext ctx)
        {
            object? obj = EvaluateValue(expr.Trim(), ctx);
            if (obj is List<object?> list) return list;
            if (obj is IEnumerable enumerable && obj is not string)
            {
                var res = new List<object?>();
                foreach (var item in enumerable) res.Add(item);
                return res;
            }
            return null;
        }

        private static object? EvaluatePipeline(string expr, RenderContext ctx)
        {
            var segments = SplitOutsideQuotes(expr, '|');
            if (segments.Count == 0) return null;

            object? current = EvaluateValue(segments[0].Trim(), ctx);
            for (int i = 1; i < segments.Count; i++)
            {
                string filterSpec = segments[i].Trim();
                if (string.IsNullOrEmpty(filterSpec)) continue;

                int colon = filterSpec.IndexOf(':');
                string filterName = (colon >= 0 ? filterSpec[..colon] : filterSpec).Trim().ToLowerInvariant();
                var args = new List<object?>();
                if (colon >= 0)
                {
                    var rawArgs = SplitOutsideQuotes(filterSpec[(colon + 1)..], ',');
                    foreach (var ra in rawArgs)
                        args.Add(EvaluateValue(ra.Trim(), ctx));
                }

                current = ApplyFilter(current, filterName, args, ctx);
            }
            return current;
        }

        private static object? ApplyFilter(object? input, string filter, List<object?> args, RenderContext ctx)
        {
            switch (filter)
            {
                case "default":
                {
                    bool empty = input == null || (input is string s && string.IsNullOrWhiteSpace(s));
                    return empty && args.Count > 0 ? args[0] : input;
                }
                case "upcase":
                    return FormatScalar(input).ToUpperInvariant();
                case "downcase":
                    return FormatScalar(input).ToLowerInvariant();
                case "strip":
                    return FormatScalar(input).Trim();
                case "truncate":
                {
                    string s = FormatScalar(input);
                    int len = args.Count > 0 ? Math.Max(1, (int)ToDecimal(args[0])) : 50;
                    return s.Length <= len ? s : s[..len] + "...";
                }
                case "replace":
                {
                    string s = FormatScalar(input);
                    if (args.Count >= 2)
                        return s.Replace(FormatScalar(args[0]), FormatScalar(args[1]), StringComparison.Ordinal);
                    return s;
                }
                case "plus":
                    return ToDecimal(input) + (args.Count > 0 ? ToDecimal(args[0]) : 0m);
                case "minus":
                    return ToDecimal(input) - (args.Count > 0 ? ToDecimal(args[0]) : 0m);
                case "times":
                    return ToDecimal(input) * (args.Count > 0 ? ToDecimal(args[0]) : 1m);
                case "divided_by":
                {
                    decimal d = args.Count > 0 ? ToDecimal(args[0]) : 1m;
                    return d == 0m ? 0m : ToDecimal(input) / d;
                }
                case "percent":
                {
                    decimal tot = args.Count > 0 ? ToDecimal(args[0]) : 100m;
                    return tot == 0m ? 0m : (ToDecimal(input) / tot) * 100m;
                }
                case "round":
                {
                    int dec = args.Count > 0 ? Math.Clamp((int)ToDecimal(args[0]), 0, 6) : 2;
                    return Math.Round(ToDecimal(input), dec, MidpointRounding.AwayFromZero);
                }
                case "abs":
                    return Math.Abs(ToDecimal(input));
                case "number":
                {
                    int dec = args.Count > 0 ? Math.Clamp((int)ToDecimal(args[0]), 0, 6) : ctx.DefaultDecimalPlaces;
                    return ToDecimal(input).ToString($"N{dec}", CultureInfo.InvariantCulture);
                }
                case "money":
                {
                    string cur = args.Count > 0 ? FormatScalar(args[0]) : ctx.DefaultCurrency;
                    string num = ToDecimal(input).ToString($"N{ctx.DefaultDecimalPlaces}", CultureInfo.InvariantCulture);
                    return string.IsNullOrWhiteSpace(cur) ? num : $"{num} {cur}";
                }
                case "tafqeet":
                {
                    string cur = args.Count > 0 && !string.IsNullOrWhiteSpace(FormatScalar(args[0]))
                        ? FormatScalar(args[0])
                        : ctx.DefaultCurrency;
                    return CurrencyTafqeetHelper.ConvertToWords(ToDecimal(input), cur, isArabic: true);
                }
                case "tafqeet_en":
                {
                    string cur = args.Count > 0 && !string.IsNullOrWhiteSpace(FormatScalar(args[0]))
                        ? FormatScalar(args[0])
                        : ctx.DefaultCurrency;
                    return CurrencyTafqeetHelper.ConvertToEnglishWords(ToDecimal(input), cur);
                }
                case "qrcode":
                {
                    string payload = FormatScalar(input);
                    int sizePx = args.Count > 0 ? Math.Clamp((int)ToDecimal(args[0]), 48, 200) : 84;
                    string dataUri = PrintBarcodeQrHelper.GenerateQrCodeDataUri(payload, 4);
                    if (string.IsNullOrEmpty(dataUri)) return string.Empty;
                    return new SafeRawHtml($"<img class=\"erp-qr-img\" src=\"{dataUri}\" alt=\"QR\" style=\"width:{sizePx}px;height:{sizePx}px;object-fit:contain;\" />");
                }
                case "barcode":
                {
                    string text = FormatScalar(input);
                    int heightPx = args.Count > 0 ? Math.Clamp((int)ToDecimal(args[0]), 24, 100) : 38;
                    string html = PrintBarcodeQrHelper.GenerateCode128Html(text, heightPx);
                    return string.IsNullOrEmpty(html) ? string.Empty : new SafeRawHtml(html);
                }
                case "raw_summary":
                {
                    string html = PrintHtmlSanitizer.SanitizeRenderedHtml(FormatScalar(input));
                    return new SafeRawHtml(html);
                }
                case "size":
                case "count":
                    if (input is ICollection c) return c.Count;
                    if (input is IEnumerable en && input is not string) return en.Cast<object?>().Count();
                    return FormatScalar(input).Length;
                case "join":
                {
                    string sep = args.Count > 0 ? FormatScalar(args[0]) : " ، ";
                    if (input is IEnumerable joinSeq && input is not string)
                        return string.Join(sep, joinSeq.Cast<object?>().Select(FormatScalar));
                    return FormatScalar(input);
                }
                case "date":
                {
                    string raw = FormatScalar(input);
                    string fmt = args.Count > 0 && !string.IsNullOrWhiteSpace(FormatScalar(args[0]))
                        ? FormatScalar(args[0])
                        : "yyyy-MM-dd";
                    if (DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                        || DateTime.TryParse(raw, out dt))
                        return dt.ToString(fmt, CultureInfo.InvariantCulture);
                    return raw;
                }
                case "sum":
                    return AggregateCollection(input, args.Count > 0 ? FormatScalar(args[0]) : null, "sum");
                case "avg":
                    return AggregateCollection(input, args.Count > 0 ? FormatScalar(args[0]) : null, "avg");
                default:
                    return input;
            }
        }

        private static decimal AggregateCollection(object? input, string? propName, string op)
        {
            if (input is not IEnumerable en || input is string) return ToDecimal(input);
            var nums = new List<decimal>();
            foreach (var item in en)
            {
                if (item is IDictionary<string, object?> dict && !string.IsNullOrWhiteSpace(propName))
                {
                    if (dict.TryGetValue(propName, out var pv))
                        nums.Add(ToDecimal(pv));
                    else if (dict.TryGetValue("cellsByName", out var cbn) && cbn is IDictionary<string, object?> named
                        && named.TryGetValue(propName, out var cv))
                        nums.Add(ToDecimal(cv));
                }
                else
                {
                    nums.Add(ToDecimal(item));
                }
            }
            if (nums.Count == 0) return 0m;
            return op == "avg" ? nums.Average() : nums.Sum();
        }

        private static bool EvaluateCondition(string cond, RenderContext ctx)
        {
            cond = cond.Trim();
            if (cond.StartsWith("not (", StringComparison.OrdinalIgnoreCase) && cond.EndsWith(")", StringComparison.Ordinal))
            {
                return !EvaluateCondition(cond[5..^1], ctx);
            }

            // Logical OR
            var orParts = SplitKeywordOutsideQuotes(cond, "or");
            if (orParts.Count > 1)
                return orParts.Any(p => EvaluateCondition(p, ctx));

            // Logical AND
            var andParts = SplitKeywordOutsideQuotes(cond, "and");
            if (andParts.Count > 1)
                return andParts.All(p => EvaluateCondition(p, ctx));

            // Comparison operators
            foreach (var op in new[] { "==", "!=", ">=", "<=", ">", "<", " contains " })
            {
                int idx = FindOperatorOutsideQuotes(cond, op);
                if (idx > 0)
                {
                    var left = EvaluateValue(cond[..idx].Trim(), ctx);
                    var right = EvaluateValue(cond[(idx + op.Length)..].Trim(), ctx);
                    if (op == " contains ")
                        return FormatScalar(left).Contains(FormatScalar(right), StringComparison.OrdinalIgnoreCase);

                    if (left is decimal || left is int || left is long || right is decimal || right is int || right is long)
                    {
                        decimal dl = ToDecimal(left);
                        decimal dr = ToDecimal(right);
                        return op switch
                        {
                            "==" => dl == dr,
                            "!=" => dl != dr,
                            ">=" => dl >= dr,
                            "<=" => dl <= dr,
                            ">" => dl > dr,
                            "<" => dl < dr,
                            _ => false
                        };
                    }

                    int cmp = string.Compare(FormatScalar(left), FormatScalar(right), StringComparison.OrdinalIgnoreCase);
                    return op switch
                    {
                        "==" => cmp == 0,
                        "!=" => cmp != 0,
                        ">=" => cmp >= 0,
                        "<=" => cmp <= 0,
                        ">" => cmp > 0,
                        "<" => cmp < 0,
                        _ => false
                    };
                }
            }

            return IsTruthy(EvaluateValue(cond, ctx));
        }

        private static object? EvaluateValue(string expr, RenderContext ctx)
        {
            if (string.IsNullOrEmpty(expr)) return null;

            // Quoted string literal
            if ((expr.StartsWith('"') && expr.EndsWith('"') && expr.Length >= 2)
                || (expr.StartsWith('\'') && expr.EndsWith('\'') && expr.Length >= 2))
            {
                return expr[1..^1];
            }

            if (expr.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
            if (expr.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
            if (expr.Equals("nil", StringComparison.OrdinalIgnoreCase) || expr.Equals("null", StringComparison.OrdinalIgnoreCase)) return null;

            if (decimal.TryParse(expr, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var num))
                return num;

            // Path resolution with dot and bracket segments (e.g. doc.docNumber, line["الكمية"], line.cells[0])
            var parts = SplitPathSegments(expr);
            if (parts.Count == 0) return null;

            object? current = ctx.ResolveRoot(parts[0]);
            for (int i = 1; i < parts.Count && current != null; i++)
            {
                string seg = parts[i];
                if (seg.StartsWith('[') && seg.EndsWith(']'))
                {
                    string key = seg[1..^1].Trim();
                    if ((key.StartsWith('"') && key.EndsWith('"')) || (key.StartsWith('\'') && key.EndsWith('\'')))
                    {
                        key = key[1..^1];
                        if (current is IDictionary<string, object?> dict)
                            current = dict.TryGetValue(key, out var dv) ? dv : null;
                        else
                            current = null;
                    }
                    else if (int.TryParse(key, out int arrIdx))
                    {
                        if (current is IList list && arrIdx >= 0 && arrIdx < list.Count)
                            current = list[arrIdx];
                        else
                            current = null;
                    }
                    else
                    {
                        current = null;
                    }
                }
                else
                {
                    if (current is IDictionary<string, object?> dict)
                        current = dict.TryGetValue(seg, out var dv) ? dv : null;
                    else
                        current = null;
                }
            }
            return current;
        }

        private static List<string> SplitPathSegments(string path)
        {
            var segments = new List<string>();
            int i = 0;
            int n = path.Length;
            while (i < n)
            {
                if (path[i] == '.')
                {
                    i++;
                    continue;
                }
                if (path[i] == '[')
                {
                    int close = path.IndexOf(']', i + 1);
                    if (close < 0) break;
                    segments.Add(path.Substring(i, close - i + 1));
                    i = close + 1;
                }
                else
                {
                    int start = i;
                    while (i < n && path[i] != '.' && path[i] != '[') i++;
                    segments.Add(path.Substring(start, i - start));
                }
            }
            return segments;
        }

        private static List<string> SplitOutsideQuotes(string s, char separator)
        {
            var res = new List<string>();
            var cur = new StringBuilder();
            char? quote = null;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (quote != null)
                {
                    if (c == quote && (i == 0 || s[i - 1] != '\\')) quote = null;
                    cur.Append(c);
                }
                else
                {
                    if (c == '"' || c == '\'') quote = c;
                    if (c == separator)
                    {
                        res.Add(cur.ToString());
                        cur.Clear();
                        continue;
                    }
                    cur.Append(c);
                }
            }
            res.Add(cur.ToString());
            return res;
        }

        private static List<string> SplitKeywordOutsideQuotes(string s, string kw)
        {
            var res = new List<string>();
            int last = 0;
            char? quote = null;
            string token = $" {kw} ";
            for (int i = 0; i <= s.Length - token.Length; i++)
            {
                char c = s[i];
                if (quote != null)
                {
                    if (c == quote) quote = null;
                    continue;
                }
                if (c == '"' || c == '\'') { quote = c; continue; }
                if (s.AsSpan(i, token.Length).Equals(token, StringComparison.OrdinalIgnoreCase))
                {
                    res.Add(s[last..i]);
                    last = i + token.Length;
                    i += token.Length - 1;
                }
            }
            res.Add(s[last..]);
            return res;
        }

        private static int FindOperatorOutsideQuotes(string s, string op)
        {
            char? quote = null;
            for (int i = 0; i <= s.Length - op.Length; i++)
            {
                char c = s[i];
                if (quote != null)
                {
                    if (c == quote) quote = null;
                    continue;
                }
                if (c == '"' || c == '\'') { quote = c; continue; }
                if (s.AsSpan(i, op.Length).Equals(op, StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return -1;
        }

        private static string Unquote(string s)
        {
            if (s.Length >= 2 && ((s.StartsWith('"') && s.EndsWith('"')) || (s.StartsWith('\'') && s.EndsWith('\''))))
                return s[1..^1];
            return s;
        }

        private static bool IsTruthy(object? val) => val switch
        {
            null => false,
            bool b => b,
            string s => !string.IsNullOrWhiteSpace(s) && !s.Equals("false", StringComparison.OrdinalIgnoreCase),
            decimal d => d != 0m,
            int i => i != 0,
            long l => l != 0L,
            ICollection c => c.Count > 0,
            _ => true
        };

        private static decimal ToDecimal(object? val) => val switch
        {
            null => 0m,
            decimal d => d,
            int i => i,
            long l => l,
            double db => (decimal)db,
            float f => (decimal)f,
            bool b => b ? 1m : 0m,
            string s => SafeFormulaEvaluator.ParseDecimal(s),
            _ => SafeFormulaEvaluator.ParseDecimal(val.ToString())
        };

        private static string FormatScalar(object? val) => val switch
        {
            null => string.Empty,
            SafeRawHtml r => r.Html,
            bool b => b ? "true" : "false",
            decimal d => d.ToString(CultureInfo.InvariantCulture),
            _ => val.ToString() ?? string.Empty
        };
    }
}
