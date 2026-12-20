using System;
using System.Threading;
using System.Windows.Forms;

namespace ERP.PrintAgent
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            using var mutex = new Mutex(true, @"Global\ERP2026_PrintAgent_SingleInstance", out bool createdNew);
            if (!createdNew)
            {
                MessageBox.Show("وكيل الطباعة المباشرة (ERP.PrintAgent) يعمل بالفعل بجوار الساعة في شريط المهام.",
                    "ERP 2026 Print Agent", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            ApplicationConfiguration.Initialize();
            Application.Run(new TrayApplicationContext());
        }
    }
}
