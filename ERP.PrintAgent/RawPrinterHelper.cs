using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Linq;
using System.Runtime.InteropServices;

namespace ERP.PrintAgent
{
    public sealed record InstalledPrinterInfo(
        string Name,
        bool IsDefault,
        bool IsValid,
        List<string> PaperSizes);

    /// <summary>
    /// Win32 winspool.drv helper for direct RAW ESC/POS / ZPL printing,
    /// Cash Drawer kick, and listing Windows installed printers.
    /// </summary>
    public static class RawPrinterHelper
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DOCINFOW
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string pDocName;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pOutputFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string pDataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool OpenPrinter(string szPrinter, out IntPtr hPrinter, IntPtr pd);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int StartDocPrinter(IntPtr hPrinter, int level, [In] ref DOCINFOW di);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", SetLastError = true, ExactSpelling = true)]
        private static extern bool WritePrinter(IntPtr hPrinter, IntPtr pBytes, int dwCount, out int dwWritten);

        private static readonly object _printerCacheLock = new();
        private static DateTime _printerCacheUtc = DateTime.MinValue;
        private static List<InstalledPrinterInfo> _cachedPrinters = new();
        private static string _cachedDefaultPrinter = string.Empty;

        public static List<InstalledPrinterInfo> GetInstalledPrinters(out string defaultPrinterName, bool forceRefresh = false)
        {
            lock (_printerCacheLock)
            {
                if (!forceRefresh && (DateTime.UtcNow - _printerCacheUtc).TotalSeconds < 3 && _cachedPrinters.Count > 0)
                {
                    defaultPrinterName = _cachedDefaultPrinter;
                    return _cachedPrinters.ToList();
                }

                var defSettings = new PrinterSettings();
                defaultPrinterName = defSettings.PrinterName ?? string.Empty;

                var list = new List<InstalledPrinterInfo>();
                foreach (string name in PrinterSettings.InstalledPrinters)
                {
                    list.Add(new InstalledPrinterInfo(
                        name,
                        string.Equals(name, defaultPrinterName, StringComparison.OrdinalIgnoreCase),
                        true,
                        new List<string>()));
                }

                _cachedPrinters = list;
                _cachedDefaultPrinter = defaultPrinterName;
                _printerCacheUtc = DateTime.UtcNow;
                return list.ToList();
            }
        }

        public static bool SendBytesToPrinter(string printerName, byte[] bytes, string documentName, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(printerName))
            {
                error = "اسم الطابعة غير محدد.";
                return false;
            }
            if (bytes == null || bytes.Length == 0)
            {
                error = "بيانات الطباعة فارغة.";
                return false;
            }

            if (!OpenPrinter(printerName.Normalize(), out var hPrinter, IntPtr.Zero))
            {
                error = $"تعذر فتح الطابعة '{printerName}' (Win32 Error {Marshal.GetLastWin32Error()}).";
                return false;
            }

            IntPtr unmanagedBytes = IntPtr.Zero;
            try
            {
                var di = new DOCINFOW
                {
                    pDocName = documentName,
                    pDataType = "RAW"
                };

                if (StartDocPrinter(hPrinter, 1, ref di) <= 0)
                {
                    error = $"فشل StartDocPrinter (Error {Marshal.GetLastWin32Error()}).";
                    return false;
                }

                try
                {
                    if (!StartPagePrinter(hPrinter))
                    {
                        error = $"فشل StartPagePrinter (Error {Marshal.GetLastWin32Error()}).";
                        return false;
                    }

                    try
                    {
                        unmanagedBytes = Marshal.AllocCoTaskMem(bytes.Length);
                        Marshal.Copy(bytes, 0, unmanagedBytes, bytes.Length);
                        bool ok = WritePrinter(hPrinter, unmanagedBytes, bytes.Length, out int written);
                        if (!ok || written != bytes.Length)
                        {
                            error = $"فشل WritePrinter (Error {Marshal.GetLastWin32Error()}).";
                            return false;
                        }
                        return true;
                    }
                    finally
                    {
                        EndPagePrinter(hPrinter);
                    }
                }
                finally
                {
                    EndDocPrinter(hPrinter);
                }
            }
            finally
            {
                if (unmanagedBytes != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(unmanagedBytes);
                ClosePrinter(hPrinter);
            }
        }

        /// <summary>
        /// Sends standard ESC/POS kick pulse (ESC p 0 25 250) to open connected POS cash drawer.
        /// </summary>
        public static bool OpenCashDrawer(string printerName, out string? error)
        {
            byte[] kickCommand = { 0x1B, 0x70, 0x00, 0x19, 0xFA };
            return SendBytesToPrinter(printerName, kickCommand, "ERP2026 Cash Drawer Kick", out error);
        }
    }
}
