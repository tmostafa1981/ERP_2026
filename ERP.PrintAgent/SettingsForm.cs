using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ERP.PrintAgent
{
    public sealed class SettingsForm : Form
    {
        private readonly AgentConfig _config;
        private readonly LocalPrintHttpServer _server;

        private readonly ListBox _lstPrinters = new();
        private readonly ListBox _lstLogs = new();
        private readonly TextBox _txtOrigins = new();
        private readonly TextBox _txtApiKey = new();
        private readonly CheckBox _chkAutoStart = new();

        public SettingsForm(AgentConfig config, LocalPrintHttpServer server)
        {
            _config = config;
            _server = server;

            Text = "ERP 2026 Print Agent — إعدادات الطابعات والاتصال";
            Icon = AppIconFactory.GetAppIcon();
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = true;
            Size = new Size(640, 560);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            Font = new Font("Segoe UI", 9.5f);

            BuildLayout();
            LoadValues();
            _server.LogsChanged += OnLogsChanged;
        }

        private void BuildLayout()
        {
            var lblHeader = new Label
            {
                Text = $"الوكيل يعمل على العنوان المحلي: http://127.0.0.1:{_config.Port}",
                Dock = DockStyle.Top,
                Height = 36,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                BackColor = Color.FromArgb(239, 246, 255),
                ForeColor = Color.FromArgb(13, 110, 253),
                Font = new Font("Segoe UI", 10f, FontStyle.Bold)
            };

            var tabs = new TabControl { Dock = DockStyle.Fill };

            // Tab 1: Printers
            var tabPrinters = new TabPage("الطابعات المتاحة");
            _lstPrinters.Dock = DockStyle.Fill;
            var pnlPrintersBtn = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(6) };
            var btnRefresh = new Button { Text = "تحديث القائمة", Width = 120, Height = 30 };
            btnRefresh.Click += (_, _) => LoadPrinters();
            var btnTest = new Button { Text = "طباعة اختبارية", Width = 130, Height = 30 };
            btnTest.Click += async (_, _) =>
            {
                var selected = _lstPrinters.SelectedItem?.ToString()?.Replace(" (الافتراضية)", "").Trim();
                var res = await _server.RunTestPrintAsync(selected, "A4");
                MessageBox.Show(res.Message ?? res.Status, "اختبار الطباعة", MessageBoxButtons.OK,
                    res.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            };
            pnlPrintersBtn.Controls.AddRange(new Control[] { btnRefresh, btnTest });
            tabPrinters.Controls.Add(_lstPrinters);
            tabPrinters.Controls.Add(pnlPrintersBtn);

            // Tab 2: Security & Startup
            var tabSecurity = new TabPage("الأمان والتشغيل");
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(12), RowCount = 7 };

            _chkAutoStart.Text = "تشغيل وكيل الطباعة تلقائياً عند فتح Windows";
            _chkAutoStart.AutoSize = true;

            var lblOrigins = new Label { Text = "روابط ERP المسموح لها بإرسال أوامر طباعة (كل رابط في سطر):", AutoSize = true, Margin = new Padding(0, 10, 0, 4) };
            _txtOrigins.Multiline = true;
            _txtOrigins.RightToLeft = RightToLeft.No;
            _txtOrigins.Height = 110;
            _txtOrigins.Dock = DockStyle.Top;
            _txtOrigins.ScrollBars = ScrollBars.Vertical;

            var lblKey = new Label { Text = "مفتاح الحماية API Key (اختياري — اتركه فارغاً بدون مفتاح):", AutoSize = true, Margin = new Padding(0, 10, 0, 4) };
            _txtApiKey.RightToLeft = RightToLeft.No;
            _txtApiKey.Dock = DockStyle.Top;

            var btnSave = new Button { Text = "حفظ الإعدادات", Width = 140, Height = 34, BackColor = Color.FromArgb(13, 110, 253), ForeColor = Color.White, FlatStyle = FlatStyle.Flat, Margin = new Padding(0, 14, 0, 0) };
            btnSave.Click += (_, _) => SaveValues();

            panel.Controls.Add(_chkAutoStart);
            panel.Controls.Add(lblOrigins);
            panel.Controls.Add(_txtOrigins);
            panel.Controls.Add(lblKey);
            panel.Controls.Add(_txtApiKey);
            panel.Controls.Add(btnSave);
            tabSecurity.Controls.Add(panel);

            // Tab 3: Logs
            var tabLogs = new TabPage("سجل الطباعة");
            _lstLogs.Dock = DockStyle.Fill;
            _lstLogs.RightToLeft = RightToLeft.No;
            tabLogs.Controls.Add(_lstLogs);

            tabs.TabPages.AddRange(new[] { tabPrinters, tabSecurity, tabLogs });
            Controls.Add(tabs);
            Controls.Add(lblHeader);
        }

        private void LoadValues()
        {
            LoadPrinters();
            _chkAutoStart.Checked = _config.AutoStartWithWindows || AgentConfig.IsWindowsStartupEnabled();
            _txtOrigins.Text = string.Join(Environment.NewLine, _config.AllowedOrigins);
            _txtApiKey.Text = _config.ApiKey;
            RefreshLogs();
        }

        private void LoadPrinters()
        {
            _lstPrinters.Items.Clear();
            var list = RawPrinterHelper.GetInstalledPrinters(out _);
            foreach (var p in list)
            {
                _lstPrinters.Items.Add(p.IsDefault ? $"{p.Name} (الافتراضية)" : p.Name);
            }
            if (_lstPrinters.Items.Count > 0)
                _lstPrinters.SelectedIndex = 0;
        }

        private void SaveValues()
        {
            _config.AutoStartWithWindows = _chkAutoStart.Checked;
            _config.AllowedOrigins = _txtOrigins.Text
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            _config.ApiKey = _txtApiKey.Text.Trim();
            _config.Save();
            MessageBox.Show("تم حفظ إعدادات الوكيل بنجاح.", "ERP.PrintAgent", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void OnLogsChanged()
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(new Action(RefreshLogs));
        }

        private void RefreshLogs()
        {
            _lstLogs.Items.Clear();
            foreach (var log in _server.GetRecentLogs())
            {
                _lstLogs.Items.Add($"[{log.Timestamp:HH:mm:ss}] {(log.Success ? "OK" : "ERR")} | {log.JobTitle} -> {log.PrinterName} ({log.PaperSize} x{log.Copies}) [{log.Status}]");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _server.LogsChanged -= OnLogsChanged;
            base.Dispose(disposing);
        }
    }
}
