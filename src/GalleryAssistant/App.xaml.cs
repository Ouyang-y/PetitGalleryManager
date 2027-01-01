using System;
using System.Windows;
using System.Windows.Threading;
using GalleryAssistant.Services;

namespace GalleryAssistant
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            EventManager.RegisterClassHandler(typeof(Window), Window.LoadedEvent,
                new RoutedEventHandler(AnyWindow_Loaded));

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        private void AnyWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var window = sender as Window;
            if (window != null)
            {
                WindowChromeService.Apply(window, ThemeService.IsDark);
            }
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("程序遇到一个问题：\n\n" + e.Exception.Message +
                            "\n\n可以尝试重新打开。", "星布谷地外置图库管理",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            var exception = e.ExceptionObject as Exception;
            if (exception == null) return;
            MessageBox.Show("程序遇到一个无法恢复的问题：\n\n" + exception.Message, "星布谷地外置图库管理",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
