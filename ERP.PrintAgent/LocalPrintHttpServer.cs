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

            // Enforce Origin allowlist BEFORE handling OPTIONS preflight
            if (!string.IsNullOrEmpty(origin) && !IsOriginAllowed(origin))
            {
                await WriteJsonAsync(res, 403, new { ok = false, message = "Origin is not allowed in ERP.PrintAgent settings." });
                return;
            }

            ApplyCorsHeaders(res, origin);

            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            // Enforce optional shared API key using constant-time comparison when configured
            if (!string.IsNullOrWhiteSpace(_config.ApiKey))
            {
                string sentKey = req.Headers["X-ERP-Print-Key"] ?? string.Empty;
                var expectedBytes = Encoding.UTF8.GetBytes(_config.ApiKey);
                var sentBytes = Encoding.UTF8.GetBytes(sentKey);
                if (expectedBytes.Length != sentBytes.Length ||
                    !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expectedBytes, sentBytes))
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

                    var installedPrinters = RawPrinterHelper.GetInstalledPrinters(out _);
                    var matchedPrinter = installedPrinters.FirstOrDefault(p =>
                        p.Name.Equals(rawReq.PrinterName.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (matchedPrinter == null)
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "Requested printer is not installed on this machine." });
                        return;
                    }

                    byte[] bytes;
                    try
                    {
                        bytes = Convert.FromBase64String(rawReq.Base64Data);
                    }
                    catch (FormatException)
                    {
                        await WriteJsonAsync(res, 400, new { ok = false, message = "Invalid Base64Data payload." });
                        return;
                    }

                    bool ok = RawPrinterHelper.SendBytesToPrinter(matchedPrinter.Name, bytes, rawReq.DocumentName ?? "ERP2026 Raw Print", out var err);
                    RecordLog(new PrintLogItem(DateTime.Now, rawReq.DocumentName ?? "RAW Print", matchedPrinter.Name, "RAW", 1, ok, ok ? "Succeeded" : (err ?? "Error")));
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
            catch (PayloadTooLargeException)
            {
                await WriteJsonAsync(res, 413, new { ok = false, message = "Request body exceeds maximum allowed size." });
            }
            catch (Exception)
            {
                await WriteJsonAsync(res, 500, new { ok = false, message = "Internal print agent error." });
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
                return false;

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
            {
                res.Headers["Access-Control-Allow-Origin"] = origin;
                res.Headers["Access-Control-Allow-Private-Network"] = "true";
                res.Headers["Access-Control-Allow-Methods"] = "GET, POST, OPTIONS";
                res.Headers["Access-Control-Allow-Headers"] = "Content-Type, X-ERP-Print-Key";
                res.Headers["Access-Control-Max-Age"] = "600";
                res.Headers["Vary"] = "Origin";
            }
        }

        private const int MaxRequestBodyBytes = 5 * 1024 * 1024;

        private sealed class PayloadTooLargeException : Exception { }

        private static async Task<string> ReadBodyAsync(HttpListenerRequest req)
        {
            if (req.ContentLength64 > MaxRequestBodyBytes)
                throw new PayloadTooLargeException();

            using var ms = new MemoryStream();
            var buffer = new byte[8192];
            int total = 0;
            int read;
            while ((read = await req.InputStream.ReadAsync(buffer).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > MaxRequestBodyBytes)
                    throw new PayloadTooLargeException();
                ms.Write(buffer, 0, read);
            }
            var encoding = req.ContentEncoding ?? Encoding.UTF8;
            return encoding.GetString(ms.ToArray());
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
