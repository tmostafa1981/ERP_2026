using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace ERP.PrintAgent
{
    public sealed class AgentConfig
    {
        public int Port { get; set; } = 9199;
        public string ApiKey { get; set; } = string.Empty;
        public bool AutoStartWithWindows { get; set; } = false;
        public List<string> AllowedOrigins { get; set; } = new()
        {
            "https://localhost",
            "http://localhost",
            "https://127.0.0.1",
            "http://127.0.0.1",
            "https://tamermostafa-001-site1.ftempurl.com"
        };

        private const string StartupRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupAppName = "ERP2026PrintAgent";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };

        public static string AppDataDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ERP2026", "PrintAgent");

        public static string ConfigFilePath => Path.Combine(AppDataDirectory, "config.json");

        public static AgentConfig Load()
        {
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    var json = File.ReadAllText(ConfigFilePath);
                    var parsed = JsonSerializer.Deserialize<AgentConfig>(json, JsonOptions);
                    if (parsed != null)
                    {
                        parsed.Port = parsed.Port is < 1024 or > 65535 ? 9199 : parsed.Port;
                        parsed.AllowedOrigins ??= new List<string>();
                        if (MergeBundledOrigins(parsed))
                            parsed.Save();
                        return parsed;
                    }
                }
            }
            catch
            {
                // Fall back to safe defaults if config file is corrupt
            }

            var def = new AgentConfig();
            MergeBundledOrigins(def);
            def.Save();
            return def;
        }

        private static bool MergeBundledOrigins(AgentConfig cfg)
        {
            bool changed = false;
            try
            {
                var bundledPath = Path.Combine(AppContext.BaseDirectory, "default-origins.json");
                if (!File.Exists(bundledPath))
                    return false;

                var json = File.ReadAllText(bundledPath);
                var origins = JsonSerializer.Deserialize<List<string>>(json, JsonOptions);
                if (origins == null)
                    return false;

                foreach (var raw in origins)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var candidate = raw.Trim().TrimEnd('/');
                    if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) continue;
                    if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) continue;

                    var authority = uri.GetLeftPart(UriPartial.Authority);
                    bool exists = false;
                    foreach (var existing in cfg.AllowedOrigins)
                    {
                        if (string.Equals(existing?.Trim().TrimEnd('/'), authority, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }

                    if (!exists)
                    {
                        cfg.AllowedOrigins.Add(authority);
                        changed = true;
                    }
                }
            }
            catch
            {
                // Ignore malformed bundled default-origins.json
            }

            return changed;
        }

        public void Save()
        {
            Directory.CreateDirectory(AppDataDirectory);
            Port = Port is < 1024 or > 65535 ? 9199 : Port;
            File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(this, JsonOptions));
            SetWindowsStartup(AutoStartWithWindows);
        }

        public static bool IsWindowsStartupEnabled()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, false);
                return key?.GetValue(StartupAppName) != null;
            }
            catch
            {
                return false;
            }
        }

        public static void SetWindowsStartup(bool enable)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupRunKey, true);
                if (key == null) return;
                if (enable)
                {
                    var exePath = Environment.ProcessPath;
                    if (!string.IsNullOrWhiteSpace(exePath))
                        key.SetValue(StartupAppName, $"\"{exePath}\"");
                }
                else
                {
                    if (key.GetValue(StartupAppName) != null)
                        key.DeleteValue(StartupAppName, false);
                }
            }
            catch
            {
                // Non-fatal if registry access is restricted
            }
        }
    }
}
