using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace GalleryAssistant.Services
{
    public static class ThemeService
    {
        public static bool IsDark { get; private set; }

        /// <summary>mode: System, Light, Dark.</summary>
        public static void Apply(string mode)
        {
            bool dark = string.Equals(mode, "Dark", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(mode, "System", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(mode))
                dark = IsSystemDark();
            ApplyDark(dark);
        }

        public static bool IsSystemDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return false;
                    object value = key.GetValue("AppsUseLightTheme");
                    if (value is int) return (int)value == 0;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        private static void ApplyDark(bool dark)
        {
            Application app = Application.Current;
            if (app == null) { IsDark = dark; return; }
            var merged = app.Resources.MergedDictionaries;
            ResourceDictionary target = merged.FirstOrDefault(d =>
                d.Source != null &&
                (d.Source.OriginalString.EndsWith("LightTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
                 d.Source.OriginalString.EndsWith("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase)));
            if (target != null)
            {
                int index = merged.IndexOf(target);
                var replacement = new ResourceDictionary
                {
                    Source = new Uri(dark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative)
                };
                merged[index] = replacement;
            }
            IsDark = dark;
            foreach (Window window in app.Windows)
            {
                WindowChromeService.Apply(window, dark);
            }
        }
    }
}
