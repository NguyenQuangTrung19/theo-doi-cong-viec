using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Markup;

namespace DangUy;

public partial class App : Application
{
    private Mutex? instance;
    private EventWaitHandle? activation;
    private RegisteredWaitHandle? activationListener;
    private SharingSession? sharing;
    private ResourceDictionary? darkPalette;

    internal bool IsDarkMode => darkPalette is not null;

    internal void ApplyDarkMode(bool enabled)
    {
        if (enabled == IsDarkMode) return;
        if (enabled)
        {
            darkPalette = new ResourceDictionary { Source = new Uri("pack://application:,,,/DarkPalette.xaml") };
            Resources.MergedDictionaries.Add(darkPalette);
        }
        else
        {
            Resources.MergedDictionaries.Remove(darkPalette!);
            darkPalette = null;
        }

        // Fluent also themes window captions and controls that use WPF's built-in templates.
#pragma warning disable WPF0001
        ThemeMode = enabled ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.None;
#pragma warning restore WPF0001
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = vietnamese;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(vietnamese.IetfLanguageTag)));

        try
        {
            if (e.Args is ["--verify" or "--verify-cloud", var original, var folder, ..] && e.Args.Length <= 4)
            {
                try
                {
                    Verification.Run(original, folder, e.Args.Length == 4 ? e.Args[3] : null, verifyCloud: e.Args[0] == "--verify-cloud");
                    Shutdown();
                }
                catch (Exception error) { File.WriteAllText(Path.Combine(folder, "verification.log"), error.ToString()); Shutdown(1); }
                return;
            }

            if (e.Args is ["--after-update", var oldId] && int.TryParse(oldId, out var processId))
            {
                try
                {
                    using var previous = System.Diagnostics.Process.GetProcessById(processId);
                    previous.WaitForExit(30000);
                }
                catch (ArgumentException) { } // The previous instance already exited.
            }

            activation = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DangUy-WorkTracker-Open");
            instance = new Mutex(false, @"Local\DangUy-WorkTracker-Running");
            bool first;
            try { first = instance.WaitOne(0); }
            catch (AbandonedMutexException) { first = true; }
            if (!first)
            {
                activation.Set();
                Shutdown();
                return;
            }

            var folderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DangUy", "TheoDoiCongViec");
            sharing = new SharingSession(folderPath);
            await sharing.StartAsync();
            var window = new MainWindow(sharing.Local, sharing: sharing);
            MainWindow = window;
            window.Closed += (_, _) => Shutdown();
            activationListener = ThreadPool.RegisterWaitForSingleObject(activation, (_, _) =>
            {
                if (!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(new Action(() => window.Reveal()));
            }, null, Timeout.Infinite, false);
            window.Show();
        }
        catch (Exception error)
        {
            MessageBox.Show($"Không mở được ứng dụng.\n\n{error.Message}", "Theo dõi công việc", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        activationListener?.Unregister(null);
        activation?.Dispose();
        instance?.Dispose();
        if (sharing is not null) sharing.DisposeAsync().AsTask().GetAwaiter().GetResult();
        base.OnExit(e);
    }
}
