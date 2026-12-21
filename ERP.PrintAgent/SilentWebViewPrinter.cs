using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ERP.PrintAgent
{
    public sealed class SilentPrintRequest
    {
        public string Html { get; set; } = string.Empty;
        public string? PrinterName { get; set; }
        public string PaperSize { get; set; } = "A4";
        public string Orientation { get; set; } = "portrait";
        public int Copies { get; set; } = 1;
        public double MarginTopMm { get; set; } = 10;
        public double MarginRightMm { get; set; } = 10;
        public double MarginBottomMm { get; set; } = 10;
        public double MarginLeftMm { get; set; } = 10;
        public bool OpenCashDrawer { get; set; } = false;
        public string? JobTitle { get; set; }
    }

    public sealed class SilentPrintResult
    {
        public bool Success { get; set; }
        public string PrinterUsed { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string? Message { get; set; }
    }

    /// <summary>
    /// Persistent hidden WebView2 printer host on the WinForms STA thread for rapid silent printing.
    /// </summary>
    public sealed class SilentWebViewPrinter : IDisposable
    {
        private readonly Form _hostForm;
        private readonly WebView2 _webView;
        private readonly SemaphoreSlim _jobLock = new(1, 1);
        private readonly TaskCompletionSource<bool> _initTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool _disposed;

        public SilentWebViewPrinter()
        {
            _hostForm = new Form
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                Size = new Size(800, 1000),
                Opacity = 0
            };

            _webView = new WebView2 { Dock = DockStyle.Fill };
            _hostForm.Controls.Add(_webView);
            // Force HWND creation while staying hidden off-screen
            _ = _hostForm.Handle;
            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            try
            {
                var userDataDir = Path.Combine(AgentConfig.AppDataDirectory, "WebView2Data");
                Directory.CreateDirectory(userDataDir);
                var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                await _webView.EnsureCoreWebView2Async(env);
                var wvSettings = _webView.CoreWebView2.Settings;
                wvSettings.IsScriptEnabled = false;
                wvSettings.AreDefaultScriptDialogsEnabled = false;
                wvSettings.IsWebMessageEnabled = false;
                wvSettings.AreDevToolsEnabled = false;
                _initTcs.TrySetResult(true);
            }
            catch (Exception ex)
            {
                _initTcs.TrySetException(ex);
            }
        }

        public async Task<SilentPrintResult> PrintHtmlAsync(SilentPrintRequest req, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(req.Html))
                return new SilentPrintResult { Success = false, Status = "InvalidHtml", Message = "محتوى HTML فارغ." };

            await _initTcs.Task.ConfigureAwait(false);
            await _jobLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var tcs = new TaskCompletionSource<SilentPrintResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                _hostForm.BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        var result = await ExecutePrintOnUiThreadAsync(req).ConfigureAwait(true);
                        tcs.TrySetResult(result);
                    }
                    catch (Exception ex)
                    {
                        tcs.TrySetResult(new SilentPrintResult
                        {
                            Success = false,
                            Status = "Exception",
                            Message = ex.Message
                        });
                    }
                }));

                return await tcs.Task.ConfigureAwait(false);
            }
            finally
            {
                _jobLock.Release();
            }
        }

        private async Task<SilentPrintResult> ExecutePrintOnUiThreadAsync(SilentPrintRequest req)
        {
            var printers = RawPrinterHelper.GetInstalledPrinters(out var defaultPrinter);
            string targetPrinter = string.IsNullOrWhiteSpace(req.PrinterName)
                ? defaultPrinter
                : req.PrinterName.Trim();

            var matched = printers.FirstOrDefault(p => p.Name.Equals(targetPrinter, StringComparison.OrdinalIgnoreCase));
            if (matched == null)
            {
                if (!string.IsNullOrWhiteSpace(req.PrinterName))
                {
                    return new SilentPrintResult
                    {
                        Success = false,
                        PrinterUsed = targetPrinter,
                        Status = "PrinterNotFound",
                        Message = $"الطابعة '{targetPrinter}' غير موجودة على هذا الجهاز."
                    };
                }
                targetPrinter = defaultPrinter;
            }

            if (string.IsNullOrWhiteSpace(targetPrinter))
            {
                return new SilentPrintResult
                {
                    Success = false,
                    Status = "NoDefaultPrinter",
                    Message = "لا توجد طابعة افتراضية معرفة في Windows."
                };
            }

            var core = _webView.CoreWebView2;
            var navTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnNavCompleted(object? s, CoreWebView2NavigationCompletedEventArgs e)
            {
                navTcs.TrySetResult(e.IsSuccess);
            }

            core.NavigationCompleted += OnNavCompleted;
            try
            {
                core.NavigateToString(req.Html);
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await navTcs.Task.WaitAsync(cts.Token).ConfigureAwait(true);
            }
            finally
            {
                core.NavigationCompleted -= OnNavCompleted;
            }

            // Brief yield to ensure fonts & inline layout settle cleanly
            await Task.Delay(50).ConfigureAwait(true);

            var settings = core.Environment.CreatePrintSettings();
            settings.PrinterName = targetPrinter;
            settings.Copies = Math.Clamp(req.Copies, 1, 20);
            settings.ShouldPrintBackgrounds = true;
            settings.ShouldPrintHeaderAndFooter = false;
            settings.ShouldPrintSelectionOnly = false;
            settings.Orientation = string.Equals(req.Orientation, "landscape", StringComparison.OrdinalIgnoreCase)
                ? CoreWebView2PrintOrientation.Landscape
                : CoreWebView2PrintOrientation.Portrait;

            var (pageW, pageH) = GetPaperInches(req.PaperSize);
            settings.PageWidth = pageW;
            settings.PageHeight = pageH;

            settings.MarginTop = Math.Clamp(req.MarginTopMm, 0, 60) / 25.4;
            settings.MarginRight = Math.Clamp(req.MarginRightMm, 0, 60) / 25.4;
            settings.MarginBottom = Math.Clamp(req.MarginBottomMm, 0, 60) / 25.4;
            settings.MarginLeft = Math.Clamp(req.MarginLeftMm, 0, 60) / 25.4;

            var printStatus = await core.PrintAsync(settings).ConfigureAwait(true);

            if (printStatus == CoreWebView2PrintStatus.Succeeded && req.OpenCashDrawer)
            {
                RawPrinterHelper.OpenCashDrawer(targetPrinter, out _);
            }

            return new SilentPrintResult
            {
                Success = printStatus == CoreWebView2PrintStatus.Succeeded,
                PrinterUsed = targetPrinter,
                Status = printStatus.ToString(),
                Message = printStatus == CoreWebView2PrintStatus.Succeeded
                    ? $"تمت الطباعة صامتاً على {targetPrinter}"
                    : $"فشلت الطباعة ({printStatus})"
            };
        }

        private static (double WidthInches, double HeightInches) GetPaperInches(string? paperSize)
        {
            return (paperSize ?? "A4").Trim().ToLowerInvariant() switch
            {
                "a5" => (5.83, 8.27),
                "letter" => (8.50, 11.00),
                "thermal80" => (3.15, 11.69),
                _ => (8.27, 11.69) // A4
            };
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_hostForm.IsHandleCreated)
                    _hostForm.BeginInvoke(new Action(() => { _webView.Dispose(); _hostForm.Dispose(); }));
            }
            catch { }
            _jobLock.Dispose();
        }
    }
}
