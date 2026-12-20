using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ERP.PrintAgent
{
    public sealed record PrintLogItem(
        DateTime Timestamp,
        string JobTitle,
        string PrinterName,
        string PaperSize,
        int Copies,
        bool Success,
        string Status);

    public sealed class RawPrintRequest
    {
        public string PrinterName { get; set; } = string.Empty;
        public string Base64Data { get; set; } = string.Empty;
        public string? DocumentName { get; set; }
    }

    public sealed class TestPrintRequest
    {
        public string? PrinterName { get; set; }
        public string PaperSize { get; set; } = "A4";
    }

    /// <summary>
    /// Loopback-only HTTP bridge (http://127.0.0.1:9199/) linking ERP 2026 browser sessions to local Windows printers.
    /// </summary>
    public sealed class LocalPrintHttpServer : IDisposable
    {
        private readonly AgentConfig _config;
        private readonly SilentWebViewPrinter _printer;
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentQueue<PrintLogItem> _recentLogs = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true
        };

        public event Action? LogsChanged;

        public LocalPrintHttpServer(AgentConfig config, SilentWebViewPrinter printer)
        {
            _config = config;
            _printer = printer;
            _listener.Prefixes.Add($"http://127.0.0.1:{_config.Port}/");
        }

        public List<PrintLogItem> GetRecentLogs() => _recentLogs.ToArray().Reverse().ToList();

        public void Start()
        {
            _listener.Start();
            _ = Task.Run(ListenLoopAsync);
        }

        private async Task ListenLoopAsync()
        {
            while (!_cts.IsCancellationRequested && _listener.IsListening)
            {
                HttpListenerContext ctx;
                try
                {
                    ctx = await _listener.GetContextAsync().ConfigureAwait(false);
                }
                catch
                {
                    break;
                }

                _ = Task.Run(() => HandleRequestAsync(ctx));
            }
        }

        private async Task HandleRequestAsync(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var res = ctx.Response;
            string origin = req.Headers["Origin"] ?? string.Empty;

            ApplyCorsHeaders(res, origin);

            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            // Enforce Origin allowlist when browser sends Origin header
            if (!string.IsNullOrEmpty(origin) && !IsOriginAllowed(origin))
            {
                await WriteJsonAsync(res, 403, new { ok = false, message = $"Origin '{origin}' is not allowed in ERP.PrintAgent settings." });
                return;
            }

            // Enforce optional shared API key when configured
            if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            {
                string sentKey = req.Headers["X-ERP-Print-Key"] ?? string.Empty;
                if (!string.Equals(sentKey, _config.ApiKey, StringComparison.Ordinal))
                {
                    await WriteJsonAsync(res, 401, new { ok = false, message = "Invalid X-ERP-Print-Key." });
                    return;
                }
            }

            string path = (req.Url?.AbsolutePath ?? "/").TrimEnd('/').ToLowerInvariant();
            if (string.IsNullOrEmpty(path)) path = "/";

            try
            {
                if (req.HttpMethod == "GET" && (path == "/" || path == "/health"))
                {
                    var printers = RawPrinterHelper.GetInstalledPrinters(out var defPrinter);
                    await WriteJsonAsync(res, 200, new
                    {
                        ok = true,
                        app = "ERP.PrintAgent",
                        version = "1.0.0",
                        machineName = Environment.MachineName,
                        defaultPrinter = defPrinter,
                        printerCount = printers.Count
                    });
                }
                else if (req.HttpMethod == "GET" && path == "/printers")
                {
                    bool refresh = string.Equals(req.QueryString["refresh"], "1", StringComparison.Ordinal);
                    var printers = RawPrinterHelper.GetInstalledPrinters(out var defPrinter, refresh);
                    await WriteJsonAsync(res, 200, new
                    {
                        ok = true,
                        defaultPrinter = defPrinter,
                        printers
                    });
                }
                else if (req.HttpMethod == "POST" && path == "/print")
                {
                    var body = await ReadBodyAsync(req).ConfigureAwait(false);
                    var job = JsonSerializer.Deserialize<SilentPrintRequest>(body, JsonOptions);
                    if (job == null)
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "Invalid print payload." });
                        return;
                    }

                    var result = await _printer.PrintHtmlAsync(job, _cts.Token).ConfigureAwait(false);
                    RecordLog(new PrintLogItem(
                        DateTime.Now,
                        string.IsNullOrWhiteSpace(job.JobTitle) ? "ERP Print" : job.JobTitle!,
                        result.PrinterUsed,
                        job.PaperSize,
                        Math.Clamp(job.Copies, 1, 20),
                        result.Success,
                        result.Status));

                    await WriteJsonAsync(res, result.Success ? 200 : 400, new
                    {
                        ok = result.Success,
                        printerUsed = result.PrinterUsed,
                        status = result.Status,
                        message = result.Message
                    });
                }
                else if (req.HttpMethod == "POST" && path == "/print-raw")
                {
                    var body = await ReadBodyAsync(req).ConfigureAwait(false);
                    var rawReq = JsonSerializer.Deserialize<RawPrintRequest>(body, JsonOptions);
                    if (rawReq == null || string.IsNullOrWhiteSpace(rawReq.PrinterName) || string.IsNullOrWhiteSpace(rawReq.Base64Data))
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "PrinterName and Base64Data are required." });
                        return;
                    }

                    byte[] bytes = Convert.FromBase64String(rawReq.Base64Data);
                    bool ok = RawPrinterHelper.SendBytesToPrinter(rawReq.PrinterName, bytes, rawReq.DocumentName ?? "ERP2026 Raw Print", out var err);
                    RecordLog(new PrintLogItem(DateTime.Now, rawReq.DocumentName ?? "RAW Print", rawReq.PrinterName, "RAW", 1, ok, ok ? "Succeeded" : (err ?? "Error")));
                    await WriteJsonAsync(res, ok ? 200 : 400, new { ok, message = ok ? "تمت الطباعة RAW بنجاح." : err });
                }
                else if (req.HttpMethod == "POST" && path == "/test-print")
                {
                    var body = await ReadBodyAsync(req).ConfigureAwait(false);
                    var testReq = string.IsNullOrWhiteSpace(body)
                        ? new TestPrintRequest()
                        : (JsonSerializer.Deserialize<TestPrintRequest>(body, JsonOptions) ?? new TestPrintRequest());

                    var result = await RunTestPrintAsync(testReq.PrinterName, testReq.PaperSize).ConfigureAwait(false);
                    await WriteJsonAsync(res, result.Success ? 200 : 400, new
                    {
                        ok = result.Success,
                        printerUsed = result.PrinterUsed,
                        status = result.Status,
                        message = result.Message
                    });
                }
                else
                {
                    await WriteJsonAsync(res, 404, new { ok = false, message = "Endpoint not found." });
                }
            }
            catch (Exception ex)
            {
                await WriteJsonAsync(res, 500, new { ok = false, message = ex.Message });
            }
        }

        public async Task<SilentPrintResult> RunTestPrintAsync(string? printerName, string paperSize = "A4")
        {
            string html = $@"<!DOCTYPE html>
<html lang=""ar"" dir=""rtl"">
<head><meta charset=""utf-8"" />
<style>
  body {{ font-family: Tahoma, Arial, sans-serif; padding: 12px; color: #0f172a; }}
  .box {{ border: 2px solid #0d6efd; border-radius: 8px; padding: 14px; text-align: center; }}
  h2 {{ color: #0d6efd; margin: 0 0 8px 0; }}
</style>
</head>
<body>
  <div class=""box"">
    <h2>ERP 2026 — صفحة اختبار الطباعة المباشرة</h2>
    <p><strong>وكيل الطباعة:</strong> ERP.PrintAgent يعمل بنجاح</p>
    <p><strong>الجهاز:</strong> {WebUtility.HtmlEncode(Environment.MachineName)} | <strong>مقاس الورق:</strong> {WebUtility.HtmlEncode(paperSize)}</p>
    <p><strong>التاريخ:</strong> {DateTime.Now:yyyy-MM-dd HH:mm:ss}</p>
  </div>
</body>
</html>";

            var job = new SilentPrintRequest
            {
                Html = html,
                PrinterName = printerName,
                PaperSize = paperSize,
                JobTitle = "اختبار طابعة ERP"
            };
            var res = await _printer.PrintHtmlAsync(job, _cts.Token).ConfigureAwait(false);
            RecordLog(new PrintLogItem(DateTime.Now, "اختبار طابعة ERP", res.PrinterUsed, paperSize, 1, res.Success, res.Status));
            return res;
        }

        private void RecordLog(PrintLogItem item)
        {
            _recentLogs.Enqueue(item);
            while (_recentLogs.Count > 30)
                _recentLogs.TryDequeue(out _);
            LogsChanged?.Invoke();
        }

        private bool IsOriginAllowed(string origin)
        {
            if (_config.AllowedOrigins == null || _config.AllowedOrigins.Count == 0)
                return true;

            var normalizedOrigin = origin.Trim().TrimEnd('/');

            foreach (var allowed in _config.AllowedOrigins)
            {
                if (string.IsNullOrWhiteSpace(allowed)) continue;
                var trimmed = allowed.Trim().TrimEnd('/');
                if (trimmed == "*") return true;
                if (normalizedOrigin.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                    return true;
                // Allow port suffix when config stores scheme+host without port (e.g. https://localhost -> https://localhost:7119)
                if (normalizedOrigin.StartsWith(trimmed + ":", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private void ApplyCorsHeaders(HttpListenerResponse res, string origin)
        {
            if (!string.IsNullOrEmpty(origin) && IsOriginAllowed(origin))
                res.Headers["Access-Control-Allow-Origin"] = origin;
            else
                res.Headers["Access-Control-Allow-Origin"] = "*";

            res.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
            res.Headers["Access-Control-Allow-Headers"] = "Content-Type, X-ERP-Print-Key";
            res.Headers["Access-Control-Allow-Private-Network"] = "true";
            res.Headers["Access-Control-Max-Age"] = "600";
        }

        private static async Task<string> ReadBodyAsync(HttpListenerRequest req)
        {
            using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
            return await reader.ReadToEndAsync().ConfigureAwait(false);
        }

        private static async Task WriteJsonAsync(HttpListenerResponse res, int statusCode, object payload)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
            res.StatusCode = statusCode;
            res.ContentType = "application/json; charset=utf-8";
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
            res.Close();
        }

        public void Dispose()
        {
            _cts.Cancel();
            try { _listener.Stop(); _listener.Close(); } catch { }
            _cts.Dispose();
        }
    }
}
