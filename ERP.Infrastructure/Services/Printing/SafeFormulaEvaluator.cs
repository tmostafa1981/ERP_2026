using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ERP.Application.Helpers;

namespace ERP.Infrastructure.Services.Printing
{
    public enum FormulaValueKind
    {
        Number,
        Text,
        Boolean
    }

    public readonly struct FormulaValue
    {
        public FormulaValueKind Kind { get; }
        public decimal Number { get; }
        public string Text { get; }
        public bool Bool { get; }

        private FormulaValue(FormulaValueKind kind, decimal number, string text, bool flag)
        {
            Kind = kind;
            Number = number;
            Text = text;
            Bool = flag;
        }

        public static FormulaValue FromNumber(decimal n) => new(FormulaValueKind.Number, n, n.ToString(CultureInfo.InvariantCulture), n != 0m);
        public static FormulaValue FromText(string? t) => new(FormulaValueKind.Text, SafeFormulaEvaluator.ParseDecimal(t ?? string.Empty), t ?? string.Empty, !string.IsNullOrWhiteSpace(t));
        public static FormulaValue FromBool(bool b) => new(FormulaValueKind.Boolean, b ? 1m : 0m, b ? "true" : "false", b);

        public decimal AsDecimal() => Kind == FormulaValueKind.Number
            ? Number
            : (Kind == FormulaValueKind.Boolean ? (Bool ? 1m : 0m) : SafeFormulaEvaluator.ParseDecimal(Text));

        public string AsString() => Kind switch
        {
            FormulaValueKind.Text => Text,
            FormulaValueKind.Boolean => Bool ? "نعم" : "لا",
            _ => Number.ToString(CultureInfo.InvariantCulture)
        };

        public bool AsBool() => Kind switch
        {
            FormulaValueKind.Boolean => Bool,
            FormulaValueKind.Number => Number != 0m,
            FormulaValueKind.Text => !string.IsNullOrWhiteSpace(Text)
                && !Text.Equals("false", StringComparison.OrdinalIgnoreCase)
                && !Text.Equals("0", StringComparison.Ordinal),
            _ => false
        };
    }

    /// <summary>
    /// Sandboxed, zero-reflection, decimal-precision formula evaluator for ERP 2026 Print Designer calculated columns.
    /// Supports [FieldName] references, arithmetic/comparison/logical operators, and safe built-in ERP functions.
    /// </summary>
    public static class SafeFormulaEvaluator
    {
        public const int MaxFormulaLength = 300;
        public const int MaxTokens = 128;
        public const int MaxDepth = 20;

        private static readonly Regex HtmlTagRegex = new("<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex FieldRefRegex = new(@"\[([^\[\]\r\n]{1,100})\]", RegexOptions.Compiled);
        private static readonly Regex PureNumericCellRegex = new(
            @"^\s*(-?[\d\u0660-\u0669\u06F0-\u06F9]+(?:,[\d\u0660-\u0669\u06F0-\u06F9]{3})*(?:[\.\u066B][\d\u0660-\u0669\u06F0-\u06F9]+)?)\s*(%|EGP|USD|EUR|SAR|AED|KWD|GBP|ج\.م|ر\.س)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private enum TokenKind
        {
            Number,
            String,
            Field,
            Identifier,
            Operator,
            LParen,
            RParen,
            Comma,
            Eof
        }

        private readonly record struct Token(TokenKind Kind, string Value);

        /// <summary>
        /// Extracts every [FieldName] identifier referenced inside a formula (for RBAC field security validation).
        /// </summary>
        public static HashSet<string> ExtractReferencedFields(string? formula)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(formula)) return result;

            foreach (Match m in FieldRefRegex.Matches(formula))
            {
                var name = m.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(name))
                    result.Add(name);
            }
            return result;
        }

        /// <summary>
        /// Validates formula syntax without executing side effects.
        /// </summary>
        public static (bool IsValid, string? Error) ValidateSyntax(string? formula)
        {
            if (string.IsNullOrWhiteSpace(formula))
                return (false, "المعادلة مطلوبة للعمود المحسوب.");

            var trimmed = formula.Trim();
            if (trimmed.Length > MaxFormulaLength)
                return (false, $"طول المعادلة يتجاوز الحد المسموح ({MaxFormulaLength} حرف).");

            try
            {
                var tokens = Tokenize(trimmed);
                if (tokens.Count > MaxTokens)
                    return (false, $"عدد عناصر المعادلة يتجاوز الحد المسموح ({MaxTokens}).");

                var dummyRow = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                var parser = new Parser(tokens, dummyRow, null, "EGP", validateOnly: true);
                parser.Parse();
                return (true, null);
            }
            catch (FormatException ex)
            {
                return (false, ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Parses numbers cleanly from formatted HTML cells (handles Arabic-Indic digits, currency symbols, commas, percent signs).
        /// </summary>
        public static decimal ParseDecimal(string? raw)
        {
            return TryParseDecimal(raw, out var val) ? val : 0m;
        }

        public static bool TryParseDecimal(string? raw, out decimal result)
        {
            result = 0m;
            if (string.IsNullOrWhiteSpace(raw)) return false;

            var clean = HtmlTagRegex.Replace(raw, " ");
            clean = System.Net.WebUtility.HtmlDecode(clean).Trim();
            if (string.IsNullOrEmpty(clean) || clean == "-" || clean == "—") return false;

            var sb = new StringBuilder(clean.Length);
            bool seenMinus = false;
            bool seenDot = false;
            foreach (char ch in clean)
            {
                if (ch is >= '0' and <= '9')
                {
                    sb.Append(ch);
                }
                else if (ch is >= '\u0660' and <= '\u0669') // Arabic-Indic ٠-٩
                {
                    sb.Append((char)('0' + (ch - '\u0660')));
                }
                else if (ch is >= '\u06F0' and <= '\u06F9') // Extended Arabic-Indic ۰-۹
                {
                    sb.Append((char)('0' + (ch - '\u06F0')));
                }
                else if ((ch == '.' || ch == '\u066B') && !seenDot)
                {
                    seenDot = true;
                    sb.Append('.');
                }
                else if (ch == '-' && sb.Length == 0 && !seenMinus)
                {
                    seenMinus = true;
                    sb.Append('-');
                }
            }

            if (sb.Length == 0 || (sb.Length == 1 && (sb[0] == '-' || sb[0] == '.')))
                return false;

            return decimal.TryParse(sb.ToString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out result);
        }

        public static FormulaValue Evaluate(
            string formula,
            IReadOnlyDictionary<string, string?> rowValues,
            IReadOnlyDictionary<string, List<decimal>>? tableColumns = null,
            string defaultCurrency = "EGP")
        {
            if (string.IsNullOrWhiteSpace(formula))
                return FormulaValue.FromText(string.Empty);

            var trimmed = formula.Trim();
            if (trimmed.Length > MaxFormulaLength)
                throw new FormatException($"طول المعادلة يتجاوز الحد المسموح ({MaxFormulaLength}).");

            var tokens = Tokenize(trimmed);
            if (tokens.Count > MaxTokens)
                throw new FormatException($"عدد عناصر المعادلة يتجاوز الحد المسموح ({MaxTokens}).");

            var parser = new Parser(tokens, rowValues, tableColumns, defaultCurrency, validateOnly: false);
            return parser.Parse();
        }

        public static string FormatValue(FormulaValue value, string? format, string currency = "EGP", int decimalPlaces = 2)
        {
            var fmt = (format ?? "text").Trim().ToLowerInvariant();
            if (fmt == "text" && value.Kind == FormulaValueKind.Text)
                return value.Text;

            string numFmt = $"N{Math.Clamp(decimalPlaces, 0, 6)}";
            return fmt switch
            {
                "number" => value.AsDecimal().ToString(numFmt, CultureInfo.InvariantCulture),
                "currency" => string.IsNullOrWhiteSpace(currency)
                    ? value.AsDecimal().ToString(numFmt, CultureInfo.InvariantCulture)
                    : $"{value.AsDecimal().ToString(numFmt, CultureInfo.InvariantCulture)} {currency}",
                "percent" => $"{value.AsDecimal().ToString(numFmt, CultureInfo.InvariantCulture)}%",
                "integer" => Math.Round(value.AsDecimal(), 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.InvariantCulture),
                _ => value.Kind == FormulaValueKind.Number
                    ? value.Number.ToString(numFmt, CultureInfo.InvariantCulture)
                    : value.AsString()
            };
        }

        /// <summary>
        /// Reformats ONLY pure numeric cells (optional currency/% suffix) to the specified decimal places,
        /// leaving dates, document/item codes, phone numbers, and text completely untouched.
        /// </summary>
        public static bool TryFormatPureNumericCell(string? rawCell, int decimalPlaces, out string formatted)
        {
            formatted = rawCell ?? string.Empty;
            if (string.IsNullOrWhiteSpace(rawCell)) return false;

            var clean = System.Net.WebUtility.HtmlDecode(HtmlTagRegex.Replace(rawCell, " ")).Trim();
            if (string.IsNullOrEmpty(clean)) return false;

            var m = PureNumericCellRegex.Match(clean);
            if (!m.Success) return false;

            if (!TryParseDecimal(m.Groups[1].Value, out var dec)) return false;

            string numStr = dec.ToString($"N{Math.Clamp(decimalPlaces, 0, 6)}", CultureInfo.InvariantCulture);
            string suffix = m.Groups[2].Value;
            formatted = string.IsNullOrEmpty(suffix)
                ? numStr
                : (suffix == "%" ? $"{numStr}%" : $"{numStr} {suffix}");
            return true;
        }

        private static List<Token> Tokenize(string input)
        {
            var tokens = new List<Token>();
            int i = 0;
            int n = input.Length;

            while (i < n)
            {
                char c = input[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }

                // Bracketed field reference: [Field Name]
                if (c == '[')
                {
                    int close = input.IndexOf(']', i + 1);
                    if (close < 0)
                        throw new FormatException("قوس الحقل '[' غير مغلق في المعادلة.");
                    string field = input.Substring(i + 1, close - i - 1).Trim();
                    if (string.IsNullOrEmpty(field))
                        throw new FormatException("اسم الحقل داخل [] لا يمكن أن يكون فارغاً.");
                    tokens.Add(new Token(TokenKind.Field, field));
                    i = close + 1;
                    continue;
                }

                // String literal: "..." or '...'
                if (c == '"' || c == '\'')
                {
                    char quote = c;
                    i++;
                    var sb = new StringBuilder();
                    bool closed = false;
                    while (i < n)
                    {
                        if (input[i] == '\\' && i + 1 < n)
                        {
                            sb.Append(input[i + 1]);
                            i += 2;
                            continue;
                        }
                        if (input[i] == quote)
                        {
                            closed = true;
                            i++;
                            break;
                        }
                        sb.Append(input[i]);
                        i++;
                    }
                    if (!closed)
                        throw new FormatException("علامة التنصيص في المعادلة غير مغلقة.");
                    tokens.Add(new Token(TokenKind.String, sb.ToString()));
                    continue;
                }

                // Number literal
                if (char.IsDigit(c) || (c == '.' && i + 1 < n && char.IsDigit(input[i + 1])))
                {
                    int start = i;
                    bool seenDot = false;
                    while (i < n && (char.IsDigit(input[i]) || (input[i] == '.' && !seenDot)))
                    {
                        if (input[i] == '.') seenDot = true;
                        i++;
                    }
                    tokens.Add(new Token(TokenKind.Number, input.Substring(start, i - start)));
                    continue;
                }

                // Multi-char operators
                if (i + 1 < n)
                {
                    string two = input.Substring(i, 2);
                    if (two is "==" or "!=" or "<>" or ">=" or "<=" or "&&" or "||")
                    {
                        tokens.Add(new Token(TokenKind.Operator, two));
                        i += 2;
                        continue;
                    }
                }

                // Single-char punctuation & operators
                if (c == '(') { tokens.Add(new Token(TokenKind.LParen, "(")); i++; continue; }
                if (c == ')') { tokens.Add(new Token(TokenKind.RParen, ")")); i++; continue; }
                if (c == ',') { tokens.Add(new Token(TokenKind.Comma, ",")); i++; continue; }
                if (c is '+' or '-' or '*' or '/' or '%' or '=' or '>' or '<' or '!')
                {
                    tokens.Add(new Token(TokenKind.Operator, c.ToString()));
                    i++;
                    continue;
                }

                // Identifiers / Function names / Keywords (AND, OR, NOT, TRUE, FALSE)
                if (char.IsLetter(c) || c == '_')
                {
                    int start = i;
                    while (i < n && (char.IsLetterOrDigit(input[i]) || input[i] == '_'))
                    {
                        i++;
                    }
                    string word = input.Substring(start, i - start);
                    tokens.Add(new Token(TokenKind.Identifier, word));
                    continue;
                }

                throw new FormatException($"رمز غير مدعوم في المعادلة: '{c}'.");
            }

            tokens.Add(new Token(TokenKind.Eof, string.Empty));
            return tokens;
        }

        private sealed class Parser
        {
            private readonly List<Token> _tokens;
            private readonly IReadOnlyDictionary<string, string?> _rowValues;
            private readonly IReadOnlyDictionary<string, List<decimal>>? _tableColumns;
            private readonly string _defaultCurrency;
            private readonly bool _validateOnly;
            private int _pos;
            private int _depth;

            public Parser(
                List<Token> tokens,
                IReadOnlyDictionary<string, string?> rowValues,
                IReadOnlyDictionary<string, List<decimal>>? tableColumns,
                string defaultCurrency,
                bool validateOnly)
            {
                _tokens = tokens;
                _rowValues = rowValues;
                _tableColumns = tableColumns;
                _defaultCurrency = defaultCurrency;
                _validateOnly = validateOnly;
            }

            private Token Current => _tokens[_pos];

            private void EnterDepth()
            {
                if (++_depth > MaxDepth)
                    throw new FormatException($"عمق الأقواس والتعبيرات يتجاوز الحد المسموح ({MaxDepth}).");
            }

            private void ExitDepth() => _depth--;

            public FormulaValue Parse()
            {
                var val = ParseOr();
                if (Current.Kind != TokenKind.Eof)
                    throw new FormatException($"تعبير غير متوقع عند '{Current.Value}'.");
                return val;
            }

            private FormulaValue ParseOr()
            {
                var left = ParseAnd();
                while (IsOp("||") || IsWord("OR"))
                {
                    _pos++;
                    var right = ParseAnd();
                    left = FormulaValue.FromBool(left.AsBool() || right.AsBool());
                }
                return left;
            }

            private FormulaValue ParseAnd()
            {
                var left = ParseEquality();
                while (IsOp("&&") || IsWord("AND"))
                {
                    _pos++;
                    var right = ParseEquality();
                    left = FormulaValue.FromBool(left.AsBool() && right.AsBool());
                }
                return left;
            }

            private FormulaValue ParseEquality()
            {
                var left = ParseComparison();
                while (IsOp("=") || IsOp("==") || IsOp("!=") || IsOp("<>"))
                {
                    string op = Current.Value;
                    _pos++;
                    var right = ParseComparison();
                    bool eq = AreEqual(left, right);
                    left = FormulaValue.FromBool((op is "=" or "==") ? eq : !eq);
                }
                return left;
            }

            private FormulaValue ParseComparison()
            {
                var left = ParseAdditive();
                while (IsOp(">") || IsOp(">=") || IsOp("<") || IsOp("<="))
                {
                    string op = Current.Value;
                    _pos++;
                    var right = ParseAdditive();
                    decimal a = left.AsDecimal();
                    decimal b = right.AsDecimal();
                    bool res = op switch
                    {
                        ">" => a > b,
                        ">=" => a >= b,
                        "<" => a < b,
                        "<=" => a <= b,
                        _ => false
                    };
                    left = FormulaValue.FromBool(res);
                }
                return left;
            }

            private FormulaValue ParseAdditive()
            {
                var left = ParseMultiplicative();
                while (IsOp("+") || IsOp("-"))
                {
                    string op = Current.Value;
                    _pos++;
                    var right = ParseMultiplicative();
                    left = op == "+"
                        ? FormulaValue.FromNumber(left.AsDecimal() + right.AsDecimal())
                        : FormulaValue.FromNumber(left.AsDecimal() - right.AsDecimal());
                }
                return left;
            }

            private FormulaValue ParseMultiplicative()
            {
                var left = ParseUnary();
                while (IsOp("*") || IsOp("/") || IsOp("%"))
                {
                    string op = Current.Value;
                    _pos++;
                    var right = ParseUnary();
                    decimal a = left.AsDecimal();
                    decimal b = right.AsDecimal();
                    if (op == "*")
                        left = FormulaValue.FromNumber(a * b);
                    else if (op == "/")
                        left = FormulaValue.FromNumber(b == 0m ? 0m : a / b);
                    else
                        left = FormulaValue.FromNumber(b == 0m ? 0m : a % b);
                }
                return left;
            }

            private FormulaValue ParseUnary()
            {
                if (IsOp("-"))
                {
                    _pos++;
                    return FormulaValue.FromNumber(-ParseUnary().AsDecimal());
                }
                if (IsOp("+"))
                {
                    _pos++;
                    return ParseUnary();
                }
                if (IsOp("!") || IsWord("NOT"))
                {
                    _pos++;
                    return FormulaValue.FromBool(!ParseUnary().AsBool());
                }
                return ParsePrimary();
            }

            private FormulaValue ParsePrimary()
            {
                var tok = Current;
                switch (tok.Kind)
                {
                    case TokenKind.Number:
                        _pos++;
                        return FormulaValue.FromNumber(decimal.Parse(tok.Value, NumberStyles.Any, CultureInfo.InvariantCulture));

                    case TokenKind.String:
                        _pos++;
                        return FormulaValue.FromText(tok.Value);

                    case TokenKind.Field:
                        _pos++;
                        if (_validateOnly) return FormulaValue.FromNumber(1m);
                        return LookupField(tok.Value);

                    case TokenKind.LParen:
                        EnterDepth();
                        _pos++;
                        var inner = ParseOr();
                        if (Current.Kind != TokenKind.RParen)
                            throw new FormatException("القوس '(' غير مغلق في المعادلة.");
                        _pos++;
                        ExitDepth();
                        return inner;

                    case TokenKind.Identifier:
                        string ident = tok.Value;
                        _pos++;
                        if (Current.Kind == TokenKind.LParen)
                        {
                            return ParseFunctionCall(ident);
                        }
                        if (ident.Equals("true", StringComparison.OrdinalIgnoreCase))
                            return FormulaValue.FromBool(true);
                        if (ident.Equals("false", StringComparison.OrdinalIgnoreCase))
                            return FormulaValue.FromBool(false);
                        // Allow bare field name if valid
                        return _validateOnly ? FormulaValue.FromNumber(1m) : LookupField(ident);

                    default:
                        throw new FormatException($"رمز غير متوقع في المعادلة: '{tok.Value}'.");
                }
            }

            private FormulaValue ParseFunctionCall(string fnName)
            {
                EnterDepth();
                _pos++; // consume '('

                var rawArgFieldNames = new List<string?>();
                var args = new List<FormulaValue>();
                if (Current.Kind != TokenKind.RParen)
                {
                    while (true)
                    {
                        string? singleFieldName = Current.Kind == TokenKind.Field ? Current.Value : null;
                        var val = ParseOr();
                        args.Add(val);
                        rawArgFieldNames.Add(singleFieldName);

                        if (Current.Kind == TokenKind.Comma)
                        {
                            _pos++;
                            continue;
                        }
                        break;
                    }
                }

                if (Current.Kind != TokenKind.RParen)
                    throw new FormatException($"قوس الدالة '{fnName}' غير مغلق.");
                _pos++; // consume ')'
                ExitDepth();

                return InvokeFunction(fnName.ToUpperInvariant(), args, rawArgFieldNames);
            }

            private FormulaValue InvokeFunction(string fn, List<FormulaValue> args, List<string?> rawFieldNames)
            {
                switch (fn)
                {
                    case "ROUND":
                        EnsureArgCount(fn, args, 1, 2);
                        int dec = args.Count > 1 ? Math.Clamp((int)args[1].AsDecimal(), 0, 6) : 2;
                        return FormulaValue.FromNumber(Math.Round(args[0].AsDecimal(), dec, MidpointRounding.AwayFromZero));

                    case "ABS":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromNumber(Math.Abs(args[0].AsDecimal()));

                    case "FLOOR":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromNumber(Math.Floor(args[0].AsDecimal()));

                    case "CEIL":
                    case "CEILING":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromNumber(Math.Ceiling(args[0].AsDecimal()));

                    case "PERCENT":
                        EnsureArgCount(fn, args, 2, 2);
                        decimal total = args[1].AsDecimal();
                        return FormulaValue.FromNumber(total == 0m ? 0m : (args[0].AsDecimal() / total) * 100m);

                    case "IF":
                        EnsureArgCount(fn, args, 3, 3);
                        return args[0].AsBool() ? args[1] : args[2];

                    case "COALESCE":
                        EnsureArgCount(fn, args, 1, 10);
                        foreach (var a in args)
                        {
                            if (a.Kind == FormulaValueKind.Number && a.Number != 0m) return a;
                            if (a.Kind == FormulaValueKind.Text && !string.IsNullOrWhiteSpace(a.Text)) return a;
                            if (a.Kind == FormulaValueKind.Boolean) return a;
                        }
                        return args[^1];

                    case "CONCAT":
                        EnsureArgCount(fn, args, 1, 16);
                        return FormulaValue.FromText(string.Concat(args.Select(a => a.AsString())));

                    case "UPPER":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromText(args[0].AsString().ToUpperInvariant());

                    case "LOWER":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromText(args[0].AsString().ToLowerInvariant());

                    case "TRIM":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromText(args[0].AsString().Trim());

                    case "LEN":
                        EnsureArgCount(fn, args, 1, 1);
                        return FormulaValue.FromNumber(args[0].AsString().Length);

                    case "TAFQEET":
                    {
                        EnsureArgCount(fn, args, 1, 2);
                        string curr = args.Count > 1 && !string.IsNullOrWhiteSpace(args[1].AsString())
                            ? args[1].AsString().Trim()
                            : _defaultCurrency;
                        return FormulaValue.FromText(CurrencyTafqeetHelper.ConvertToWords(args[0].AsDecimal(), curr, isArabic: true));
                    }

                    case "TAFQEET_EN":
                    {
                        EnsureArgCount(fn, args, 1, 2);
                        string curr = args.Count > 1 && !string.IsNullOrWhiteSpace(args[1].AsString())
                            ? args[1].AsString().Trim()
                            : _defaultCurrency;
                        return FormulaValue.FromText(CurrencyTafqeetHelper.ConvertToEnglishWords(args[0].AsDecimal(), curr));
                    }

                    case "MIN":
                        EnsureArgCount(fn, args, 1, 20);
                        if (args.Count == 1 && !string.IsNullOrEmpty(rawFieldNames[0]) && TryGetTableCol(rawFieldNames[0]!, out var minCol))
                            return FormulaValue.FromNumber(minCol.Count > 0 ? minCol.Min() : 0m);
                        return FormulaValue.FromNumber(args.Min(a => a.AsDecimal()));

                    case "MAX":
                        EnsureArgCount(fn, args, 1, 20);
                        if (args.Count == 1 && !string.IsNullOrEmpty(rawFieldNames[0]) && TryGetTableCol(rawFieldNames[0]!, out var maxCol))
                            return FormulaValue.FromNumber(maxCol.Count > 0 ? maxCol.Max() : 0m);
                        return FormulaValue.FromNumber(args.Max(a => a.AsDecimal()));

                    case "SUM":
                        EnsureArgCount(fn, args, 1, 20);
                        if (args.Count == 1 && !string.IsNullOrEmpty(rawFieldNames[0]) && TryGetTableCol(rawFieldNames[0]!, out var sumCol))
                            return FormulaValue.FromNumber(sumCol.Sum());
                        return FormulaValue.FromNumber(args.Sum(a => a.AsDecimal()));

                    case "AVG":
                        EnsureArgCount(fn, args, 1, 20);
                        if (args.Count == 1 && !string.IsNullOrEmpty(rawFieldNames[0]) && TryGetTableCol(rawFieldNames[0]!, out var avgCol))
                            return FormulaValue.FromNumber(avgCol.Count > 0 ? avgCol.Average() : 0m);
                        return FormulaValue.FromNumber(args.Average(a => a.AsDecimal()));

                    case "COUNT":
                        EnsureArgCount(fn, args, 1, 1);
                        if (!string.IsNullOrEmpty(rawFieldNames[0]) && TryGetTableCol(rawFieldNames[0]!, out var cntCol))
                            return FormulaValue.FromNumber(cntCol.Count);
                        return FormulaValue.FromNumber(1m);

                    default:
                        throw new FormatException($"الدالة '{fn}' غير مدعومة.");
                }
            }

            private void EnsureArgCount(string fn, List<FormulaValue> args, int min, int max)
            {
                if (args.Count < min || args.Count > max)
                    throw new FormatException($"الدالة {fn} تتطلب من {min} إلى {max} معامل.");
            }

            private bool TryGetTableCol(string fieldName, out List<decimal> values)
            {
                if (_validateOnly)
                {
                    values = new List<decimal> { 1m };
                    return true;
                }
                if (_tableColumns != null && _tableColumns.TryGetValue(fieldName, out var found))
                {
                    values = found;
                    return true;
                }
                values = new List<decimal>();
                return false;
            }

            private FormulaValue LookupField(string name)
            {
                if (_rowValues.TryGetValue(name, out var val))
                {
                    if (TryParseDecimal(val, out var d))
                        return FormulaValue.FromNumber(d);
                    return FormulaValue.FromText(val ?? string.Empty);
                }
                return FormulaValue.FromText(string.Empty);
            }

            private bool IsOp(string op) => Current.Kind == TokenKind.Operator && Current.Value == op;
            private bool IsWord(string w) => Current.Kind == TokenKind.Identifier && Current.Value.Equals(w, StringComparison.OrdinalIgnoreCase);

            private static bool AreEqual(FormulaValue a, FormulaValue b)
            {
                if (a.Kind == FormulaValueKind.Number || b.Kind == FormulaValueKind.Number)
                {
                    if (a.Kind == FormulaValueKind.Number && b.Kind == FormulaValueKind.Number)
                        return a.Number == b.Number;
                    if (TryParseDecimal(a.AsString(), out var da) && TryParseDecimal(b.AsString(), out var db))
                        return da == db;
                }
                return string.Equals(a.AsString().Trim(), b.AsString().Trim(), StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
