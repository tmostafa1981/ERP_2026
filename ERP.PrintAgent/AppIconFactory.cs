using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ERP.PrintAgent
{
    internal static class AppIconFactory
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        public static Icon GetAppIcon()
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exePath))
                {
                    var extracted = Icon.ExtractAssociatedIcon(exePath);
                    if (extracted != null)
                        return extracted;
                }
            }
            catch
            {
                // Fall back to runtime GDI+ printer icon
            }

            return CreatePrinterIcon();
        }

        public static Icon CreatePrinterIcon()
        {
            using var bmp = new Bitmap(32, 32);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(13, 110, 253));
            using var path = new GraphicsPath();
            const int r = 6, w = 30, h = 30;
            path.AddArc(1, 1, r, r, 180, 90);
            path.AddArc(1 + w - r, 1, r, r, 270, 90);
            path.AddArc(1 + w - r, 1 + h - r, r, r, 0, 90);
            path.AddArc(1, 1 + h - r, r, r, 90, 90);
            path.CloseFigure();
            g.FillPath(bgBrush, path);

            // Top paper tray + printer body + bottom output sheet
            g.FillRectangle(Brushes.White, 9, 5, 14, 6);
            g.FillRectangle(Brushes.White, 5, 11, 22, 10);
            using var bluePen = new Pen(Color.FromArgb(13, 110, 253), 1.5f);
            g.FillRectangle(Brushes.White, 9, 17, 14, 10);
            g.DrawRectangle(bluePen, 9, 17, 14, 10);
            g.DrawLine(bluePen, 11, 20, 21, 20);
            g.DrawLine(bluePen, 11, 23, 19, 23);

            using var greenBrush = new SolidBrush(Color.FromArgb(34, 197, 94));
            g.FillEllipse(greenBrush, 22, 13, 4, 4);

            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(hIcon);
                return (Icon)temp.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }
    }
}
