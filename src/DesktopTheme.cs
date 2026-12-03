using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Runtime.InteropServices;

namespace Reminder
{
    internal static class DesktopTheme
    {
        public static void Apply(Window window, bool dark)
        {
            string[] names = { "Canvas", "Surface", "Subtle", "Line", "Ink", "Muted", "Accent", "AccentInk", "Danger", "Hero", "HeroDetail" };
            string[] palette = dark
                ? new[] { "#101A1F", "#192930", "#203C42", "#355057", "#F2F8FA", "#A6BEC4", "#117865", "#94E4D0", "#FF9BB1", "#19484D", "#B2E6DE" }
                : new[] { "#EDF4F4", "#FFFFFF", "#E5F1F0", "#CBDCDA", "#13282C", "#496367", "#087865", "#075E52", "#AA2447", "#153B40", "#A9DCD8" };
            for (int i = 0; i < names.Length; i++)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(palette[i]));
                brush.Freeze();
                window.Resources[names[i]] = brush;
            }
            var handle = new WindowInteropHelper(window).Handle;
            if (handle != System.IntPtr.Zero)
            {
                int enabled = dark ? 1 : 0;
                DwmSetWindowAttribute(handle, 20, ref enabled, sizeof(int));
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(System.IntPtr window, int attribute, ref int value, int size);
    }
}
