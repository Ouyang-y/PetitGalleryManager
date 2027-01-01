using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GalleryAssistant.Services
{
    /// <summary>
    /// Applies the app light/dark theme to the native title bar. WPF does not do this
    /// automatically, so without these DWM attributes the title bar and its top edge
    /// stay light even when the app is in dark mode.
    /// </summary>
    public static class WindowChromeService
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaUseImmersiveDarkModeLegacy = 19;
        private const int DwmwaBorderColor = 34;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaTextColor = 36;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void Apply(Window window, bool dark)
        {
            if (window == null) return;
            try
            {
                if (SystemParameters.HighContrast) return;
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return;

                int useDark = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref useDark, sizeof(int));
                }

                int caption = dark ? ColorRef(0x1E2128) : ColorRef(0xF8FAFC);
                int text = dark ? ColorRef(0xEEF0F5) : ColorRef(0x0F172A);
                int border = dark ? ColorRef(0x2E333F) : ColorRef(0xDCE3EE);

                // Supported on Windows 11 22H2+. Older systems ignore these and keep
                // the immersive dark title bar enabled by the attributes above.
                DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref caption, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref text, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref border, sizeof(int));
            }
            catch (Exception)
            {
            }
        }

        private static int ColorRef(int rgb)
        {
            return ((rgb & 0x000000FF) << 16) |
                   (rgb & 0x0000FF00) |
                   ((rgb & 0x00FF0000) >> 16);
        }
    }
}
