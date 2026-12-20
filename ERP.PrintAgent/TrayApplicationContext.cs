using System;
using System.Drawing;
using System.Windows.Forms;

namespace ERP.PrintAgent
{
    public sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly AgentConfig _config;
        private readonly SilentWebViewPrinter _printer;
        private readonly LocalPrintHttpServer _server;
        private readonly NotifyIcon _trayIcon;
        private SettingsForm? _settingsForm;

        public TrayApplicationContext()
        {
            _config = AgentConfig.Load();
            _printer = new SilentWebViewPrinter();
            _server = new LocalPrintHttpServer(_config, _printer);
            _server.Start();

            var autoStartItem = new ToolStripMenuItem("تشغيل تلقائي مع Windows")
            {
                Checked = _config.AutoStartWithWindows || AgentConfig.IsWindowsStartupEnabled(),
                CheckOnClick = true
            };
            autoStartItem.Click += (_, _) =>
            {
                _config.AutoStartWithWindows = autoStartItem.Checked;
                _config.Save();
            };

            var menu = new ContextMenuStrip { RightToLeft = RightToLeft.Yes };
            menu.Items.Add($"ERP 2026 Print Agent (:{_config.Port})").Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("الإعدادات والطابعات...", null, (_, _) => ShowSettings());
            menu.Items.Add("طباعة صفحة اختبارية (الطابعة الافتراضية)", null, async (_, _) =>
            {
                var res = await _server.RunTestPrintAsync(null, "A4");
                _trayIcon?.ShowBalloonTip(2500, "ERP 2026 Print Agent", res.Message ?? res.Status,
                    res.Success ? ToolTipIcon.Info : ToolTipIcon.Warning);
            });
            menu.Items.Add(autoStartItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("إغلاق الوكيل", null, (_, _) => ExitThread());

            _trayIcon = new NotifyIcon
            {
                Icon = AppIconFactory.GetAppIcon(),
                Text = $"ERP 2026 Print Agent (http://127.0.0.1:{_config.Port})",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => ShowSettings();
            _trayIcon.ShowBalloonTip(2000, "ERP 2026 Print Agent", $"يعمل الآن على المنفذ {_config.Port} للطباعة الصامتة المباشرة.", ToolTipIcon.Info);
        }

        private void ShowSettings()
        {
            if (_settingsForm == null || _settingsForm.IsDisposed)
                _settingsForm = new SettingsForm(_config, _server);
            _settingsForm.Show();
            _settingsForm.BringToFront();
        }

        protected override void ExitThreadCore()
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _server.Dispose();
            _printer.Dispose();
            base.ExitThreadCore();
        }
    }
}
